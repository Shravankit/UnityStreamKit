using System;
using UnityEngine;
using Unity.WebRTC;
using System.Collections;
using WebRTCStreamSDK.Internal;
using WebRTCStreamSDK.Multiplayer;
using System.Collections.Generic;
using WebRTCStreamPackage.Runtime;
using WebRTCStreamPackage.Runtime.SO;
using WebRTCStreamPackage.Runtime.Internal;

namespace WebRTCStreamSDK
{
    /// <summary>
    /// Two independent things:
    ///   LOBBY     – EnterLobby(): connect to the dashboard's signaling server and be listed there
    ///               (waiting / ready / ...), without streaming. The instructor can launch a scene.
    ///   STREAMING – StartStreaming(camera): capture a camera and offer it to the dashboard.
    /// StartStreaming() on its own still works exactly like before (it connects by itself).
    /// </summary>
    [AddComponentMenu("WebRTC Stream SDK/Stream SDK")]
    public class StreamSDK : MonoBehaviour
    {
        public const string StateWaiting = "waiting";
        public const string StateReady = "ready";
        public const string StateLaunching = "launching";
        public const string StatePlaying = "playing";

        private static readonly List<StreamSDK> _all = new List<StreamSDK>();
        public static IReadOnlyList<StreamSDK> AllInstances => _all;
        public static StreamSDK Instance { get; private set; }

        private class UpdateRunner : MonoBehaviour { }
        private static UpdateRunner _updateRunner;
        private static int _updateUsers;

        private const float RegisterTimeoutSeconds = 8f;
        private const string CameraTarget = "camera"; // name of the camera view message, both ways

        [SerializeField] private StreamConfig config;

        [Tooltip("Keep this object (its root) alive when scenes change, so the lobby connection and stream survive a scene launch. Put the SDK, SceneLauncher and ResultReporter on one dedicated root object. A second persistent SDK created by reloading the lobby scene destroys itself.")]
        [SerializeField] private bool persistAcrossScenes = false;

        public event Action OnConnected;
        public event Action OnDisconnected;
        public event Action<string> OnError;
        public event Action<RTCPeerConnectionState> OnConnectionStateChanged;
        public event Action<ControlCommand> OnControlReceived;

        /// <summary>The instructor asked this player to load a scene (argument = scene name, may be empty).</summary>
        public event Action<string> OnLaunchRequested;

        /// <summary>The instructor stopped the scene: this player has to go back to the lobby. SceneLauncher does that.</summary>
        public event Action OnReturnToLobbyRequested;

        /// <summary>
        /// The server rejected this player (argument = its message), e.g. because the login expired. Streaming and the
        /// lobby have already been stopped and the token cleared; the player has to log in again.
        /// </summary>
        public event Action<string> OnServerError;

        /// <summary>A launch could not be carried out (argument = reason to show the player).</summary>
        public event Action<string> OnLaunchFailed;

        /// <summary>True when the signaling server accepted this player's registration, false when that is lost.</summary>
        public event Action<bool> OnServerConnectionChanged;

        /// <summary>True from StartStreaming() until StopStreaming(). Stays true while waiting for / reconnecting to the server.</summary>
        public bool IsStreaming { get; private set; }

        /// <summary>True between EnterLobby() and LeaveLobby().</summary>
        public bool IsInLobby => _lobbyRequested;

        /// <summary>True while the signaling WebSocket is open and this player is registered on the server.</summary>
        public bool IsServerConnected => _signaling != null && _signaling.IsOpen && _playerId != null;

        public string PlayerId => _playerId;
        /// <summary>Name shown on the dashboard. Available after EnterLobby()/StartStreaming().</summary>
        public string PlayerName { get; private set; }
        /// <summary>http(s) base URL of the dashboard server, for REST calls such as results.</summary>
        public string HttpBaseUrl { get; private set; }
        /// <summary>Message of the last OnServerError, until the next EnterLobby(). Lets a lobby scene that loads afterwards show it.</summary>
        public string LastServerError { get; private set; }
        public string State => _state;
        public string CurrentScene => _scene;
        /// <summary>The multiplayer session of the last launch, or null if it was for this player alone. MultiplayerManager joins it.</summary>
        public MultiplayerSession Session { get; private set; }
        public bool IsRemoteControlEnabled { get; private set; }

        private readonly List<IStreamTelemetryProvider> _telemetryProviders = new List<IStreamTelemetryProvider>();

        private SignalingClient _signaling;
        private WebRTCSession _session;
        private Camera _streamCamera;
        private RenderTexture _previousTarget;
        private bool _previousEnabled;
        private StreamCameraViews _views; // moves the streamed camera when the instructor chooses a view
        private Camera _ownedCamera; // created for this stream, destroyed when it stops
        private RenderTexture _rt;
        private MediaStream _mediaStream;
        private VideoStreamTrack _videoTrack;
        private string _playerId;
        private Coroutine _telemetryRoutine;
        private Coroutine _networkRoutine;
        private bool _usesUpdateLoop;
        private bool _needRetry;
        private bool _lobbyRequested;
        private bool _serverConnected;
        private bool _isDuplicate;
        private string _state = StateWaiting;
        private string _stateBeforeLaunch = StateWaiting;
        private string _scene = "";

        private string _serverAddress; // ws(s) base URL from SetServerAddress(); wins over every StreamConfig

        //player name
        /// <summary>Login token from the backend; sent when registering so the server knows who this player is.</summary>
        public string AuthToken { get; private set; }
        public void SetAuthToken(string token) => AuthToken = token;

        private string _customName;

        /// <summary>Call before EnterLobby(): the name the dashboard shows (the login username).</summary>
        public void SetPlayerName(string name)
        {
            _customName = name;
            PlayerName = name;
        }
        //.....

        /// <summary>
        /// Use this server for both REST and signaling instead of the address in the StreamConfig, e.g. "192.168.0.22",
        /// "192.168.0.22:8090", "http://192.168.0.22:8090". Null or empty goes back to the config.
        /// Returns false, changing nothing, when the text is not a valid address.
        /// </summary>
        public bool SetServerAddress(string address)
        {
            string parsed = null;
            if (!string.IsNullOrWhiteSpace(address) && !StreamConfig.TryParseServerAddress(address, out parsed)) return false;
            if (parsed == _serverAddress) return true;

            _serverAddress = parsed;
            if (parsed != null) HttpBaseUrl = StreamConfig.ToHttpUrl(parsed);
            else if (config != null) HttpBaseUrl = config.HttpUrl;
            _needRetry = true; // if already connected, reconnect to the new address
            return true;
        }

        private void Awake()
        {
            if (persistAcrossScenes)
            {
                for (int i = 0; i < _all.Count; i++)
                {
                    if (_all[i] != null && _all[i] != this && _all[i].persistAcrossScenes)
                    {
                        _isDuplicate = true;                   // the lobby scene was reloaded: keep the original
                        Destroy(transform.root.gameObject);
                        return;
                    }
                }
                DontDestroyOnLoad(transform.root.gameObject);
            }

            if (Instance == null) Instance = this;
            _all.Add(this);
            if (config != null && _serverAddress == null) HttpBaseUrl = config.HttpUrl;
        }

        private void Update() => _signaling?.Tick();

        private void OnDestroy()
        {
            if (_isDuplicate) return;
            _all.Remove(this);
            if (Instance == this) Instance = _all.Count > 0 ? _all[0] : null;
            _lobbyRequested = false;
            StopStreaming();
            EndNetwork();
        }

        // ------------------------------------------------------------------ lobby

        /// <summary>Connect to the dashboard and be listed there without streaming.</summary>
        public void EnterLobby(StreamConfig overrideConfig = null)
        {
            var cfg = ResolveConfig(overrideConfig);
            if (cfg == null) return;

            _lobbyRequested = true;
            LastServerError = null;
            IsRemoteControlEnabled = cfg.allowRemoteControl;
            if (_networkRoutine == null) _networkRoutine = StartCoroutine(NetworkRoutine(cfg));
        }

        /// <summary>Disconnect from the dashboard (also stops streaming).</summary>
        public void LeaveLobby()
        {
            _lobbyRequested = false;
            Session = null;
            if (IsStreaming) StopStreaming(); // ends the network because the lobby is no longer requested
            else EndNetwork();
        }

        /// <summary>Tell the dashboard what this player is doing (waiting / ready / launching / playing).</summary>
        public void SetState(string state, string scene = null)
        {
            _state = state;
            if (scene != null) _scene = scene;
            PushState();
        }

        /// <summary>Call when a launch request cannot be carried out; restores the state from before it.</summary>
        public void CancelLaunch() => CancelLaunch(null);

        /// <summary>Like CancelLaunch(), and raises OnLaunchFailed with a reason to show the player.</summary>
        public void CancelLaunch(string reason)
        {
            if (_state != StateLaunching) return;
            _state = _stateBeforeLaunch;
            PushState();
            if (!string.IsNullOrEmpty(reason)) OnLaunchFailed?.Invoke(reason);
        }

        private void PushState()
        {
            if (IsServerConnected) _signaling.SendState(_state, _scene, IsStreaming);
        }

        // ------------------------------------------------------------------ streaming

        /// <summary>
        /// Stream a camera. It renders into a texture while streaming, so a camera the player is looking through
        /// (the main camera, or the only one on screen) is not used itself: a copy of it is streamed instead.
        /// </summary>
        public void StartStreaming(Camera streamCamera, StreamConfig overrideConfig = null)
        {
            if (IsStreaming) { Debug.LogWarning("[WebRTCStreamSDK] Already streaming."); return; }
            if (streamCamera == null) { RaiseError("No camera assigned."); return; }

            var cfg = ResolveConfig(overrideConfig);
            if (cfg == null) return;

            IsStreaming = true;
            IsRemoteControlEnabled = cfg.allowRemoteControl;
            SetupCapture(streamCamera, cfg);
            AcquireUpdateLoop();

            _state = StatePlaying; // the register message (if we connect now) carries this
            if (_networkRoutine == null)
            {
                _networkRoutine = StartCoroutine(NetworkRoutine(cfg));
            }
            else
            {
                PushState();
                if (_playerId != null) BuildSessionAndOffer(cfg); // already registered from the lobby
            }
        }

        public void StopStreaming()
        {
            if (!IsStreaming) return;
            IsStreaming = false;

            if (_telemetryRoutine != null) StopCoroutine(_telemetryRoutine);
            _telemetryRoutine = null;
            _session?.Dispose();
            _session = null;

            _videoTrack?.Dispose(); _videoTrack = null;
            _mediaStream?.Dispose(); _mediaStream = null;
            ReleaseUpdateLoop();

            if (_views != null) _views.Remove();
            _views = null;
            if (_streamCamera != null)
            {
                _streamCamera.enabled = _previousEnabled; // before the texture goes, so it never draws to the screen
                _streamCamera.targetTexture = _previousTarget;
            }
            if (_ownedCamera != null) Destroy(_ownedCamera.gameObject);
            _ownedCamera = null;
            _streamCamera = null;
            _previousTarget = null;

            if (_rt != null) { _rt.Release(); Destroy(_rt); _rt = null; }

            if (_lobbyRequested)
            {
                // Stay listed on the dashboard; streaming=false makes the server drop our stale offer.
                if (_state != StateLaunching) _state = StateWaiting;
                PushState();
            }
            else
            {
                EndNetwork();
            }

            OnDisconnected?.Invoke();
        }

        public void RegisterTelemetryProvider(IStreamTelemetryProvider provider)
        {
            if (provider != null && !_telemetryProviders.Contains(provider)) _telemetryProviders.Add(provider);
        }

        public void UnregisterTelemetryProvider(IStreamTelemetryProvider provider) => _telemetryProviders.Remove(provider);

        /// <summary>True while a website is connected and can receive data. Remote.Send() is the easy way to send some.</summary>
        public bool CanSendData => _session != null && _session.IsDataChannelOpen;

        public void SendControl(string target, string value)
        {
            var packet = new ControlPacket { type = "control", target = target, value = value };
            _session?.SendData(JsonUtility.ToJson(packet));
        }

        public void SetRemoteControlEnabled(bool enabled) => IsRemoteControlEnabled = enabled;

        // ------------------------------------------------------------------ internals

        private StreamConfig ResolveConfig(StreamConfig overrideConfig)
        {
            var cfg = overrideConfig != null ? overrideConfig : config;
            if (cfg == null) { RaiseError("No StreamConfig assigned."); return null; }
            HttpBaseUrl = _serverAddress != null ? StreamConfig.ToHttpUrl(_serverAddress) : cfg.HttpUrl;
            ResolvePlayerName(cfg);
            return cfg;
        }

        private void AcquireUpdateLoop()
        {
            if (_usesUpdateLoop) return;
            _usesUpdateLoop = true;
            _updateUsers++;

            if (_updateRunner != null) return;
            var go = new GameObject("WebRTC Update Loop");
            DontDestroyOnLoad(go);
            _updateRunner = go.AddComponent<UpdateRunner>();
            _updateRunner.StartCoroutine(WebRTC.Update());
        }

        private void ReleaseUpdateLoop()
        {
            if (!_usesUpdateLoop) return;
            _usesUpdateLoop = false;
            _updateUsers--;

            if (_updateUsers > 0 || _updateRunner == null) return;
            _updateRunner.StopAllCoroutines();
            Destroy(_updateRunner.gameObject);
            _updateRunner = null;
        }

        // Capture (camera -> RenderTexture -> video track) is created once per StartStreaming() and keeps
        // running whether or not the server is reachable.
        private void SetupCapture(Camera streamCamera, StreamConfig cfg)
        {
            var format = WebRTC.GetSupportedRenderTextureFormat(SystemInfo.graphicsDeviceType);
            _rt = new RenderTexture(cfg.captureWidth, cfg.captureHeight, 24, format) { antiAliasing = 1 };
            _rt.Create();

            if (IsPlayersView(streamCamera)) streamCamera = _ownedCamera = StreamCameraFollower.Create(streamCamera);

            _views = StreamCameraViews.Add(streamCamera);
            _streamCamera = streamCamera;
            _previousTarget = streamCamera.targetTexture;
            _previousEnabled = streamCamera.enabled;
            streamCamera.targetTexture = _rt;
            streamCamera.enabled = true;

            _videoTrack = new VideoStreamTrack(_rt);
            _mediaStream = new MediaStream();
            _mediaStream.AddTrack(_videoTrack);
        }

        // True if taking this camera away would leave the player with a black screen.
        private static bool IsPlayersView(Camera cam)
        {
            if (cam.CompareTag("MainCamera")) return true;
            if (!cam.isActiveAndEnabled || cam.targetTexture != null) return false;
            foreach (var other in Camera.allCameras)
                if (other != cam && other.targetTexture == null) return false;
            return true;
        }

        // Network part (signaling + peer connection) runs while the lobby is requested OR we are streaming,
        // and is retried in a loop.
        private IEnumerator NetworkRoutine(StreamConfig cfg)
        {
            while (_lobbyRequested || IsStreaming)
            {
                _needRetry = false;
                _playerId = null;
                StartNetwork(cfg);

                float waited = 0f;
                while ((_lobbyRequested || IsStreaming) && !_needRetry)
                {
                    waited += Time.unscaledDeltaTime;
                    if (_playerId == null && waited > RegisterTimeoutSeconds)
                    {
                        Debug.LogWarning("[WebRTCStreamSDK] No answer from the signaling server; will retry.");
                        _needRetry = true;
                    }
                    yield return null;
                }

                StopNetwork();
                if (!(_lobbyRequested || IsStreaming)) break;

                if (IsStreaming) OnDisconnected?.Invoke();
                yield return new WaitForSecondsRealtime(Mathf.Max(0.5f, cfg.reconnectDelaySeconds));
            }
            _networkRoutine = null;
        }

        private void EndNetwork()
        {
            if (_networkRoutine != null) StopCoroutine(_networkRoutine);
            _networkRoutine = null;
            StopNetwork();
        }

        private void StartNetwork(StreamConfig cfg)
        {
            var sig = new SignalingClient();
            _signaling = sig;

            sig.OnOpen += () =>
                            {
                                if (_signaling == sig) sig.Register(ResolvePlayerName(cfg), _state, _scene, cfg.advertisedScenes, AuthToken);
                            };
            sig.OnRegistered += id =>
            {
                if (_signaling != sig) return;
                _playerId = id;
                SetServerConnected(true);
                if (IsStreaming && _mediaStream != null) BuildSessionAndOffer(cfg);
            };
            sig.OnAnswer += sdp => { if (_signaling == sig) _session?.SetRemoteAnswer(sdp); };
            sig.OnIce += (c, mid, idx) => { if (_signaling == sig) _session?.AddRemoteIce(c, mid, idx); };
            // The dashboard viewer left (browser refresh/close/stop watching): its session is used up,
            // so build a brand-new peer connection + offer and the next viewer can pick the stream up.
            sig.OnViewerLeft += () =>
            {
                if (_signaling == sig && _playerId != null && IsStreaming && _mediaStream != null) BuildSessionAndOffer(cfg);
            };
            sig.OnLaunch += (scene, multiplayer) =>
            {
                if (_signaling != sig) return;
                if (OnLaunchRequested == null)
                {
                    Debug.LogWarning("[WebRTCStreamSDK] Launch requested but nothing handles OnLaunchRequested (add a SceneLauncher).");
                    PushState(); // the server already marked us 'launching'; correct that
                    return;
                }
                Session = multiplayer;
                if (_state != StateLaunching) _stateBeforeLaunch = _state;
                _state = StateLaunching;
                OnLaunchRequested.Invoke(scene);
            };
            sig.OnReturnToLobby += () =>
            {
                if (_signaling != sig) return;
                Session = null;
                if (OnReturnToLobbyRequested != null) { OnReturnToLobbyRequested.Invoke(); return; }
                Debug.LogWarning("[WebRTCStreamSDK] Asked to return to the lobby but nothing handles OnReturnToLobbyRequested (update the SceneLauncher).");
                PushState(); // the server already marked us 'returning'; correct that
            };
            sig.OnServerError += message => { if (_signaling == sig) HandleServerError(message); };
            sig.OnError += err =>
            {
                if (_signaling != sig) return;
                Debug.LogWarning($"[WebRTCStreamSDK] Signaling: {err}");
                if (!sig.IsOpen) _needRetry = true;
            };
            sig.OnClosed += () => { if (_signaling == sig) _needRetry = true; };

            StartCoroutine(sig.Connect(_serverAddress ?? cfg.ResolvedUrl));
        }

        // Any "error" from the server is final: retrying with the same token would be rejected forever.
        private void HandleServerError(string message)
        {
            if (string.IsNullOrWhiteSpace(message)) message = "The server refused the connection.";
            Debug.LogWarning($"[WebRTCStreamSDK] Server error: {message}");

            SetAuthToken(null);
            LeaveLobby(); // also stops streaming
            _state = StateWaiting;
            LastServerError = message;
            OnServerError?.Invoke(message);
        }

        private void StopNetwork()
        {
            if (_telemetryRoutine != null) StopCoroutine(_telemetryRoutine);
            _telemetryRoutine = null;

            _session?.Dispose();
            _session = null;

            var sig = _signaling;
            _signaling = null;
            _playerId = null;
            SetServerConnected(false);
            if (sig != null) _ = sig.Close();
        }

        private void SetServerConnected(bool connected)
        {
            if (_serverConnected == connected) return;
            _serverConnected = connected;
            OnServerConnectionChanged?.Invoke(connected);
        }

        private void BuildSessionAndOffer(StreamConfig cfg)
        {
            if (_telemetryRoutine != null) StopCoroutine(_telemetryRoutine);
            _telemetryRoutine = null;
            _session?.Dispose();

            var session = new WebRTCSession(this) { UdpOnly = cfg.udpOnly };
            _session = session;

            session.OnIceCandidate += c =>
            {
                if (_session == session) _signaling?.SendIce(_playerId, c.Candidate, c.SdpMid, c.SdpMLineIndex ?? 0);
            };
            session.OnConnectionStateChange += state =>
            {
                if (_session != session) return;
                OnConnectionStateChanged?.Invoke(state);
                if (state == RTCPeerConnectionState.Connected) OnConnected?.Invoke();
                if (state == RTCPeerConnectionState.Disconnected || state == RTCPeerConnectionState.Failed) OnDisconnected?.Invoke();
            };
            session.OnDataChannelOpen += () =>
            {
                if (_session != session) return;
                if (_telemetryRoutine != null) StopCoroutine(_telemetryRoutine);
                _telemetryRoutine = StartCoroutine(TelemetryRoutine(cfg));
                SendCurrentView();
            };
            session.OnDataChannelClose += () =>
            {
                if (_session != session) return;
                if (_telemetryRoutine != null) StopCoroutine(_telemetryRoutine);
                _telemetryRoutine = null;
            };
            session.OnDataChannelMessage += json => { if (_session == session) HandleDataChannelMessage(json); };

            session.CreateAndSendOffer(_mediaStream, cfg.stunServers, cfg.bitrateKbps, cfg.targetFPS,
                sdp => { if (_session == session) _signaling?.SendOffer(_playerId, sdp); });
        }

        private IEnumerator TelemetryRoutine(StreamConfig cfg)
        {
            var wait = new WaitForSeconds(1f / Mathf.Max(0.1f, cfg.telemetryRateHz));
            var packet = new TelemetryPacket { playerId = _playerId };

            while (true)
            {
                if (_telemetryProviders.Count > 0)
                {
                    packet.fields.Clear();
                    foreach (var provider in _telemetryProviders)
                        foreach (var field in provider.GetTelemetryFields())
                            packet.fields.Add(field);
                    _session?.SendData(JsonUtility.ToJson(packet));
                }
                yield return wait;
            }
        }

        private void HandleDataChannelMessage(string json)
        {
            ControlPacket packet;
            try { packet = JsonUtility.FromJson<ControlPacket>(json); }
            catch (Exception e) { Debug.LogWarning($"[WebRTCStreamSDK] Malformed data channel message: {e.Message}"); return; }

            if (packet == null || packet.type != "control") return;

            if (!IsRemoteControlEnabled)
            {
                Debug.Log($"[WebRTCStreamSDK] Ignored control command '{packet.target}' — remote control is disabled for this player.");
                if (packet.target == CameraTarget) SendCurrentView();
                return;
            }

            bool handled = Remote.Dispatch(packet.target, packet.value);
            // The camera views are built in. A project that listens to "camera" itself replaces them.
            if (!handled && packet.target == CameraTarget && _views != null)
            {
                handled = true;
                _views.Show(packet.value);
                SendCurrentView();
            }
            if (!handled && OnControlReceived == null)
                Debug.LogWarning($"[WebRTCStreamSDK] Received '{packet.target}' but nothing listens to it. Use Remote.On(\"{packet.target}\", ...).");
            OnControlReceived?.Invoke(new ControlCommand { target = packet.target, value = packet.value });
        }

        // The website shows the view we are really on. A project that listens to "camera" itself reports its own.
        private void SendCurrentView()
        {
            if (_views != null && !Remote.HasListener(CameraTarget)) SendControl(CameraTarget, _views.Current);
        }

        private string ResolvePlayerName(StreamConfig cfg)
        {
            if (!string.IsNullOrEmpty(_customName)) PlayerName = _customName;
            else if (!string.IsNullOrEmpty(cfg.playerName)) PlayerName = cfg.playerName;
            else if (string.IsNullOrEmpty(PlayerName))
                PlayerName = $"{gameObject.name}-{Guid.NewGuid().ToString("N").Substring(0, 6)}";
            return PlayerName;
        }

        private void RaiseError(string message)
        {
            Debug.LogError($"[WebRTCStreamSDK] {message}");
            OnError?.Invoke(message);
        }
    }
}