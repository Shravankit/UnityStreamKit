using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UIElements;
using WebRTCStreamPackage.Runtime.SO;
using WebRTCStreamSDK;

namespace WebRTCStream
{
    /// <summary>
    /// "Waiting for the instructor" screen. After login call BeginWaiting(username).
    /// The player stays here until the instructor starts a scene from the dashboard; the scene change
    /// itself is done by SceneLauncher. Nothing on this screen loads a scene.
    /// </summary>
    [AddComponentMenu("WebRTC Stream SDK/Samples/Waiting Room")]
    public class WaitingRoom : MonoBehaviour
    {
        [Header("UI Toolkit (optional)")]
        [SerializeField] private UIDocument document;
        [SerializeField] private string statusLabelName = "status-label";
        [SerializeField] private string readyButtonName = "ready-button";
        [Tooltip("Show a Ready button. Ready/Waiting is what the instructor sees on the Players page.")]
        [SerializeField] private bool showReadyButton = true;

        [Header("Optional")]
        [Tooltip("Leave empty to use the StreamSDK's own config.")]
        [SerializeField] private StreamConfig configOverride;

        [Header("Events (use these for uGUI or custom UI)")]
        public UnityEvent onWaitingStarted;
        public UnityEvent<string> onStatusChanged;   // the message to show
        public UnityEvent<bool> onReadyChanged;
        public UnityEvent<string> onLaunching;       // scene name

        public bool IsReady => _sdk != null && _sdk.State == StreamSDK.StateReady;
        public string Status { get; private set; } = "";

        private StreamSDK _sdk;
        private Label _statusLabel;
        private Button _readyButton;
        private bool _waiting;
        private bool _launching;
        private bool _wasConnected;
        private string _launchScene = "";
        private string _notice = ""; // why the last launch failed

        private void Awake()
        {
            _sdk = StreamSDK.Instance;
        }

        private void OnDestroy()
        {
            if (_sdk == null) return;
            _sdk.OnServerConnectionChanged -= HandleConnection;
            _sdk.OnLaunchRequested -= HandleLaunch;
            _sdk.OnLaunchFailed -= HandleLaunchFailed;
            if (_readyButton != null) _readyButton.clicked -= ToggleReady;
        }

        /// <summary>Call this when login succeeds.</summary>
        public void BeginWaiting(string playerName)
        {
            if (_sdk == null) _sdk = StreamSDK.Instance;
            if (_sdk == null) { SetStatus("No StreamSDK in the scene."); return; }
            if (_waiting) return;
            _waiting = true;
            _notice = "";

            if (!string.IsNullOrEmpty(playerName)) _sdk.SetPlayerName(playerName); // before EnterLobby

            _sdk.OnServerConnectionChanged += HandleConnection;
            _sdk.OnLaunchRequested += HandleLaunch;
            _sdk.OnLaunchFailed += HandleLaunchFailed;

            BindUi();
            _sdk.EnterLobby(configOverride);
            if (_sdk.IsStreaming) _sdk.StopStreaming(); // came back from an exercise; stays in the lobby
            _sdk.SetState(StreamSDK.StateWaiting, "");
            _wasConnected = _sdk.IsServerConnected;

            onWaitingStarted?.Invoke();
            Refresh();
        }

        /// <summary>Wire to a uGUI button, or use the UI Toolkit button named readyButtonName.</summary>
        public void ToggleReady() => SetReady(!IsReady);

        public void SetReady(bool ready)
        {
            if (_sdk == null || !_waiting || _launching || _sdk.IsStreaming) return;
            _notice = "";
            _sdk.SetState(ready ? StreamSDK.StateReady : StreamSDK.StateWaiting);
            onReadyChanged?.Invoke(ready);
            Refresh();
        }

        private void Update()
        {
            // A launch that failed (scene missing, no camera) restores the old state: unblock the screen.
            if (_launching && _sdk != null && _sdk.State != StreamSDK.StateLaunching)
            {
                _launching = false;
                Refresh();
            }
        }

        private void HandleConnection(bool connected)
        {
            if (connected) _wasConnected = true;
            Refresh();
        }

        private void HandleLaunchFailed(string reason)
        {
            _launching = false;
            _notice = reason;
            Refresh();
        }

        private void HandleLaunch(string scene)
        {
            // SceneLauncher may have handled this request before us and already given up.
            if (_sdk.State != StreamSDK.StateLaunching) return;
            _notice = "";
            _launching = true;
            _launchScene = string.IsNullOrWhiteSpace(scene) ? "the exercise" : scene;
            onLaunching?.Invoke(_launchScene);
            Refresh();
        }

        private void BindUi()
        {
            if (document == null) return;
            var root = document.rootVisualElement;
            _statusLabel = root.Q<Label>(statusLabelName);
            _readyButton = root.Q<Button>(readyButtonName);
            if (_readyButton != null)
            {
                _readyButton.style.display = showReadyButton ? DisplayStyle.Flex : DisplayStyle.None;
                _readyButton.clicked += ToggleReady;
            }
        }

        private void Refresh()
        {
            string text;
            if (_launching) text = $"The instructor is starting {_launchScene}…";
            else if (!_sdk.IsServerConnected)
                text = _wasConnected ? "Connection lost. Reconnecting…" : "Connecting to the instructor…";
            else if (_notice.Length > 0) text = _notice;
            else if (IsReady) text = "You are ready. Waiting for the instructor to start…";
            else text = "Waiting for the instructor to start…";

            SetStatus(text);

            if (_readyButton != null)
            {
                _readyButton.text = IsReady ? "Not ready" : "I'm ready";
                _readyButton.SetEnabled(_sdk.IsServerConnected && !_launching);
            }
        }

        private void SetStatus(string text)
        {
            if (text == Status) return;
            Status = text;
            if (_statusLabel != null) _statusLabel.text = text;
            onStatusChanged?.Invoke(text);
        }

        /// <summary>Leave the lobby (used by the logout button).</summary>
        public void StopWaiting()
        {
            if (!_waiting) return;
            _waiting = false;
            _launching = false;
            if (_sdk != null)
            {
                _sdk.OnServerConnectionChanged -= HandleConnection;
                _sdk.OnLaunchRequested -= HandleLaunch;
                _sdk.OnLaunchFailed -= HandleLaunchFailed;
                _sdk.LeaveLobby();
            }
            if (_readyButton != null) { _readyButton.clicked -= ToggleReady; _readyButton = null; }
        }
    }
}