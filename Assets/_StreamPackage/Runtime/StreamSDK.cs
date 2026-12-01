using System;
using UnityEngine;
using Unity.WebRTC;
using System.Collections;
using WebRTCStreamSDK.Internal;
using System.Collections.Generic;
using WebRTCStreamPackage.Runtime;
using WebRTCStreamPackage.Runtime.SO;
using WebRTCStreamPackage.Runtime.Internal;

namespace WebRTCStreamSDK
{
    [AddComponentMenu("WebRTC Stream SDK/Stream SDK")]
    public class StreamSDK : MonoBehaviour
    {
        private static readonly List<StreamSDK> _all = new List<StreamSDK>();
        public static IReadOnlyList<StreamSDK> AllInstances => _all;
        public static StreamSDK Instance { get; private set; }

        private class UpdateRunner : MonoBehaviour { }
        private static UpdateRunner _updateRunner;
        private static int _updateUsers;

        private const float RegisterTimeoutSeconds = 8f;

        [SerializeField] private StreamConfig config;

        public event Action OnConnected;
        public event Action OnDisconnected;
        public event Action<string> OnError;
        public event Action<RTCPeerConnectionState> OnConnectionStateChanged;
        public event Action<ControlCommand> OnControlReceived;

        /// <summary>True from StartStreaming() until StopStreaming(). Stays true while waiting for / reconnecting to the server.</summary>
        public bool IsStreaming { get; private set; }

        /// <summary>True while the signaling WebSocket is open and this player is registered on the server.</summary>
        public bool IsServerConnected => _signaling != null && _signaling.IsOpen && _playerId != null;

        public string PlayerId => _playerId;
        public bool IsRemoteControlEnabled { get; private set; }

        private readonly List<IStreamTelemetryProvider> _telemetryProviders = new List<IStreamTelemetryProvider>();

        private SignalingClient _signaling;
        private WebRTCSession _session;
        private Camera _streamCamera;
        private RenderTexture _previousTarget;
        private RenderTexture _rt;
        private MediaStream _mediaStream;
        private VideoStreamTrack _videoTrack;
        private string _playerId;
        private string _resolvedPlayerName;
        private Coroutine _telemetryRoutine;
        private Coroutine _streamRoutine;
        private bool _usesUpdateLoop;
        private bool _needRetry;

        private void Awake()
        {
            if (Instance == null) Instance = this;
            _all.Add(this);
        }

        private void Update() => _signaling?.Tick();

        private void OnDestroy()
        {
            _all.Remove(this);
            if (Instance == this) Instance = _all.Count > 0 ? _all[0] : null;
            StopStreaming();
        }

        public void StartStreaming(Camera streamCamera, StreamConfig overrideConfig = null)
        {
            if (IsStreaming) { Debug.LogWarning("[WebRTCStreamSDK] Already streaming."); return; }
            if (streamCamera == null) { RaiseError("No camera assigned."); return; }

            var cfg = overrideConfig != null ? overrideConfig : config;
            if (cfg == null) { RaiseError("No StreamConfig assigned."); return; }

            IsStreaming = true;
            _streamRoutine = StartCoroutine(StreamRoutine(streamCamera, cfg));
        }

        public void StopStreaming()
        {
            if (!IsStreaming) return;
            IsStreaming = false;

            if (_streamRoutine != null) StopCoroutine(_streamRoutine);
            _streamRoutine = null;

            StopNetwork();

            _videoTrack?.Dispose(); _videoTrack = null;
            _mediaStream?.Dispose(); _mediaStream = null;
            ReleaseUpdateLoop();

            if (_streamCamera != null) _streamCamera.targetTexture = _previousTarget;
            _streamCamera = null;
            _previousTarget = null;

            if (_rt != null) { _rt.Release(); Destroy(_rt); _rt = null; }

            OnDisconnected?.Invoke();
        }

        public void RegisterTelemetryProvider(IStreamTelemetryProvider provider)
        {
            if (provider != null && !_telemetryProviders.Contains(provider)) _telemetryProviders.Add(provider);
        }

        public void UnregisterTelemetryProvider(IStreamTelemetryProvider provider) => _telemetryProviders.Remove(provider);

        public void SendControl(string target, string value)
        {
            var packet = new ControlPacket { type = "control", target = target, value = value };
            _session?.SendData(JsonUtility.ToJson(packet));
        }

        public void SetRemoteControlEnabled(bool enabled) => IsRemoteControlEnabled = enabled;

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

        // Capture (camera -> RenderTexture -> video track) is created ONCE and keeps running whether or not the
        // server is reachable. Only the network part (signaling + peer connection) is retried in a loop.
        private IEnumerator StreamRoutine(Camera streamCamera, StreamConfig cfg)
        {
            IsRemoteControlEnabled = cfg.allowRemoteControl;

            var format = WebRTC.GetSupportedRenderTextureFormat(SystemInfo.graphicsDeviceType);
            _rt = new RenderTexture(cfg.captureWidth, cfg.captureHeight, 24, format) { antiAliasing = 1 };
            _rt.Create();

            _streamCamera = streamCamera;
            _previousTarget = streamCamera.targetTexture;
            streamCamera.targetTexture = _rt;

            _videoTrack = new VideoStreamTrack(_rt);
            _mediaStream = new MediaStream();
            _mediaStream.AddTrack(_videoTrack);

            AcquireUpdateLoop();

            while (IsStreaming)
            {
                _needRetry = false;
                _playerId = null;
                StartNetwork(cfg);

                float waited = 0f;
                while (IsStreaming && !_needRetry)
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
                if (!IsStreaming) yield break;

                OnDisconnected?.Invoke();
                yield return new WaitForSecondsRealtime(Mathf.Max(0.5f, cfg.reconnectDelaySeconds));
            }
        }

        private void StartNetwork(StreamConfig cfg)
        {
            var sig = new SignalingClient();
            _signaling = sig;

            sig.OnOpen += () => { if (_signaling == sig) sig.Register(ResolvePlayerName(cfg)); };
            sig.OnRegistered += id =>
            {
                if (_signaling != sig) return;
                _playerId = id;
                BuildSessionAndOffer(cfg);
            };
            sig.OnAnswer += sdp => { if (_signaling == sig) _session?.SetRemoteAnswer(sdp); };
            sig.OnIce += (c, mid, idx) => { if (_signaling == sig) _session?.AddRemoteIce(c, mid, idx); };
            // The dashboard viewer left (browser refresh/close/stop watching): its session is used up,
            // so build a brand-new peer connection + offer and the next viewer can pick the stream up.
            sig.OnViewerLeft += () => { if (_signaling == sig && _playerId != null) BuildSessionAndOffer(cfg); };
            sig.OnError += err =>
            {
                if (_signaling != sig) return;
                Debug.LogWarning($"[WebRTCStreamSDK] Signaling: {err}");
                if (!sig.IsOpen) _needRetry = true;
            };
            sig.OnClosed += () => { if (_signaling == sig) _needRetry = true; };

            StartCoroutine(sig.Connect(cfg));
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
            if (sig != null) _ = sig.Close();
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
                return;
            }

            OnControlReceived?.Invoke(new ControlCommand { target = packet.target, value = packet.value });
        }

        private string ResolvePlayerName(StreamConfig cfg)
        {
            if (!string.IsNullOrEmpty(cfg.playerName)) return cfg.playerName;
            if (string.IsNullOrEmpty(_resolvedPlayerName))
                _resolvedPlayerName = $"{gameObject.name}-{Guid.NewGuid().ToString("N").Substring(0, 6)}";
            return _resolvedPlayerName;
        }

        private void RaiseError(string message)
        {
            Debug.LogError($"[WebRTCStreamSDK] {message}");
            OnError?.Invoke(message);
        }
    }
}