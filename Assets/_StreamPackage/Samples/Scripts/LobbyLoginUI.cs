using UnityEngine;
using UnityEngine.UIElements;
using WebRTCStreamSDK;

namespace WebRTCStream
{
    /// <summary>Login/register form that hands over to the WaitingRoom. Element names must match the UXML.</summary>
    [AddComponentMenu("WebRTC Stream SDK/Samples/Lobby Login UI")]
    public class LobbyLoginUI : MonoBehaviour
    {
        [SerializeField] private UIDocument document;
        [SerializeField] private AuthClient auth;
        [SerializeField] private WaitingRoom waitingRoom;

        private VisualElement _loginPanel, _waitingPanel;
        private TextField _user, _pass;
        private Label _error, _userLabel;
        private Button _loginBtn, _registerBtn, _logoutBtn;
        private bool _busy;

        private void Start() // not OnEnable: the UIDocument builds its tree in its own OnEnable
        {
            var root = document.rootVisualElement;
            _loginPanel = root.Q("login-panel");
            _waitingPanel = root.Q("waiting-panel");
            _user = root.Q<TextField>("username-field");
            _pass = root.Q<TextField>("password-field");
            _error = root.Q<Label>("error-label");
            _userLabel = root.Q<Label>("user-label");
            _loginBtn = root.Q<Button>("login-button");
            _registerBtn = root.Q<Button>("register-button");
            _logoutBtn = root.Q<Button>("logout-button");

            _pass.isPasswordField = true;
            _user.value = PlayerPrefs.GetString("lastUser", "");

            _loginBtn.clicked += () => Submit(false);
            _registerBtn.clicked += () => Submit(true);
            if (_logoutBtn != null) _logoutBtn.clicked += Logout;

            Show(false);
        }

        private void Submit(bool register)
        {
            if (_busy) return;
            string u = _user.value.Trim();
            string p = _pass.value;
            if (u.Length < 3 || p.Length < 6) { ShowError("Username: 3+ characters. Password: 6+ characters."); return; }

            _busy = true;
            SetButtons(false);
            ShowError("");

            void Done(bool ok, string message)
            {
                _busy = false;
                SetButtons(true);
                if (!ok) { ShowError(message); return; }

                PlayerPrefs.SetString("lastUser", message);
                _pass.value = "";
                if (_userLabel != null) _userLabel.text = $"Signed in as {message}";
                Show(true);
                waitingRoom.BeginWaiting(message);
            }

            if (register) auth.Register(u, p, Done);
            else auth.Login(u, p, Done);
        }

        private void Logout()
        {
            waitingRoom.StopWaiting();
            auth.Logout();
            Show(false);
        }

        private void Show(bool waiting)
        {
            _loginPanel.style.display = waiting ? DisplayStyle.None : DisplayStyle.Flex;
            _waitingPanel.style.display = waiting ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void ShowError(string text) => _error.text = text;

        private void SetButtons(bool enabled)
        {
            _loginBtn.SetEnabled(enabled);
            _registerBtn.SetEnabled(enabled);
        }
    }
}