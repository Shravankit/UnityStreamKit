using System;
using UnityEngine;
using WebRTCStreamSDK.Internal.NativeWebSocket;
using System.Collections;
using System.Threading.Tasks;
using System.Collections.Generic;
using WebRTCStreamPackage.Runtime.SO;
using WebRTCStreamSDK.Multiplayer;

namespace WebRTCStreamPackage.Runtime.Internal
{
    internal class SignalingClient
    {
        public event Action OnOpen;
        public event Action<string> OnRegistered;
        public event Action<string> OnAnswer;
        public event Action<string, string, int> OnIce;
        public event Action OnViewerLeft;      // the dashboard viewer went away: send a fresh offer
        public event Action<string, MultiplayerSession> OnLaunch; // load this scene; the session is null for one player alone
        public event Action OnReturnToLobby;   // the instructor stopped the scene, or ended the Co-op Drive session
        public event Action<string> OnServerError; // the server rejected us ("error" message): final, do not reconnect
        public event Action<string> OnError;
        public event Action OnClosed;

        WebSocket webSocket;
        bool _disposed; // after Close(), late socket events are ignored

        readonly Queue<string> _msgQueue = new Queue<string>();
        readonly object _queueLock = new object();

        public bool IsOpen => !_disposed && webSocket != null && webSocket.State == WebSocketState.Open;

        public IEnumerator Connect(StreamConfig cfg) => Connect(cfg.ResolvedUrl);

        public IEnumerator Connect(string baseUrl)
        {
            // http(s) addresses become ws(s)
            if (!StreamConfig.TryParseServerAddress(baseUrl, out string url))
            {
                OnError?.Invoke($"'{baseUrl}' is not a valid server address.");
                yield break;
            }

            webSocket = new WebSocket($"{url}/signaling");

            webSocket.OnOpen += () => { if (!_disposed) OnOpen?.Invoke(); };
            webSocket.OnMessage += bytes =>
            {
                if (_disposed) return;
                string json = System.Text.Encoding.UTF8.GetString(bytes);
                lock (_queueLock) { _msgQueue.Enqueue(json); }
            };
            webSocket.OnError += e => { if (!_disposed) OnError?.Invoke(e); };
            webSocket.OnClose += _ =>
            {
                // The close can be reported before the last messages are dispatched. Handle those first, otherwise an
                // "error" sent just before closing is lost and looks like a network drop.
                if (!_disposed) Tick();
                if (!_disposed) OnClosed?.Invoke();
            };

            var connectTask = webSocket.Connect(); // completes when the socket closes; failures surface via OnError/OnClose
            _ = connectTask.ContinueWith(t => { if (t.IsFaulted && !_disposed) lock (_queueLock) { _msgQueue.Enqueue("{\"type\":\"__connect_failed\"}"); } });
            yield return null;
        }

        public void Tick()
        {
            webSocket?.DispatchMessageQueue();

            lock (_queueLock)
            {
                while (_msgQueue.Count > 0)
                    Route(_msgQueue.Dequeue());
            }
        }

        public void Register(string playerName, string state, string scene, string[] scenes, string token) =>
        Send(JsonUtility.ToJson(new RegisterMsg
        {
            type = "register_player",
            name = playerName,
            state = state,
            scene = scene,
            scenes = scenes ?? new string[0],
            token = token ?? ""
        }));

        public void SendState(string state, string scene, bool streaming) =>
            Send(JsonUtility.ToJson(new StateMsg { state = state, scene = scene, streaming = streaming }));

        public void SendOffer(string playerId, string sdp) => Send(JsonUtility.ToJson(new SdpMsg { type = "offer", playerId = playerId, sdp = sdp }));

        public void SendIce(string playerId, string candidate, string sdpMid, int sdpMLineIndex) =>
            Send(JsonUtility.ToJson(new IceMsg
            {
                type = "ice_candidate",
                playerId = playerId,
                candidate = candidate,
                sdpMid = sdpMid,
                sdpMLineIndex = sdpMLineIndex
            }));

        public async Task Close()
        {
            _disposed = true;
            try { if (webSocket != null) await webSocket.Close(); }
            catch (Exception) { /* never connected / already closed */ }
        }

        private void Send(string json)
        {
            if (IsOpen) webSocket.SendText(json);
        }

        private void Route(string json)
        {
            if (_disposed) return;
            var msg = JsonUtility.FromJson<BaseMsg>(json);
            if (msg == null) return;

            switch (msg.type)
            {
                case "registered":
                    OnRegistered?.Invoke(JsonUtility.FromJson<RegisteredMsg>(json).playerId);
                    break;
                case "answer":
                    OnAnswer?.Invoke(JsonUtility.FromJson<SdpMsg>(json).sdp);
                    break;
                case "ice_candidate":
                    var ice = JsonUtility.FromJson<IceMsg>(json);
                    OnIce?.Invoke(ice.candidate, ice.sdpMid, ice.sdpMLineIndex);
                    break;
                case "viewer_left":
                    OnViewerLeft?.Invoke();
                    break;
                case "launch":
                    var launch = JsonUtility.FromJson<LaunchMsg>(json);
                    // Without a key the multiplayer server is not running, and the player plays alone.
                    OnLaunch?.Invoke(launch.scene, string.IsNullOrEmpty(launch.session?.key) ? null : launch.session);
                    break;
                case "return_to_lobby":
                case "session_ended":
                    OnReturnToLobby?.Invoke();
                    break;
                case "error":
                    OnServerError?.Invoke(JsonUtility.FromJson<ErrorMsg>(json).message);
                    break;
                case "__connect_failed":
                    OnError?.Invoke("Could not reach the signaling server.");
                    break;
            }
        }
    }
}