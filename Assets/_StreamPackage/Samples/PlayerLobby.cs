using UnityEngine;
using UnityEngine.Events;
using WebRTCStreamPackage.Runtime.SO;
using WebRTCStreamSDK;

namespace WebRTCStream
{
    /// <summary>
    /// Lobby-scene helper: connects this player to the dashboard (listed as Waiting) and lets the player
    /// press Ready. Wire SetReady/ToggleReady to a button; use the events to update your UI.
    /// </summary>
    [AddComponentMenu("WebRTC Stream SDK/Samples/Player Lobby")]
    public class PlayerLobby : MonoBehaviour
    {
        [Tooltip("Optional. Leave empty to use the StreamSDK's own config.")]
        [SerializeField] private StreamConfig configOverride;
        [SerializeField] private bool autoEnterLobby = true;

        public UnityEvent onServerConnected;
        public UnityEvent onServerDisconnected;
        public UnityEvent<bool> onReadyChanged;
        public UnityEvent<string> onLaunching; // scene name

        public bool IsReady { get; private set; }
        public bool IsServerConnected => _sdk != null && _sdk.IsServerConnected;

        private StreamSDK _sdk;

        private void Start()
        {
            _sdk = StreamSDK.Instance;
            if (_sdk == null) { Debug.LogError("[PlayerLobby] No StreamSDK in the scene."); return; }

            _sdk.OnServerConnectionChanged += HandleConnection;
            _sdk.OnLaunchRequested += HandleLaunch;

            if (autoEnterLobby) _sdk.EnterLobby(configOverride);
            if (!_sdk.IsStreaming) _sdk.SetState(StreamSDK.StateWaiting);
            if (_sdk.IsServerConnected) onServerConnected?.Invoke();
        }

        private void OnDestroy()
        {
            if (_sdk == null) return;
            _sdk.OnServerConnectionChanged -= HandleConnection;
            _sdk.OnLaunchRequested -= HandleLaunch;
        }

        /// <summary>Ready = shows as "Ready" on the dashboard. Not ready = "Waiting".</summary>
        public void SetReady(bool ready)
        {
            if (_sdk == null || _sdk.IsStreaming) return;
            IsReady = ready;
            _sdk.SetState(ready ? StreamSDK.StateReady : StreamSDK.StateWaiting);
            onReadyChanged?.Invoke(ready);
        }

        public void ToggleReady() => SetReady(!IsReady);

        private void HandleConnection(bool connected)
        {
            if (connected) onServerConnected?.Invoke();
            else onServerDisconnected?.Invoke();
        }

        private void HandleLaunch(string scene) => onLaunching?.Invoke(scene);
    }
}