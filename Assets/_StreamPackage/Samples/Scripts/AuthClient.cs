using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using WebRTCStreamSDK;

namespace WebRTCStream
{
    /// <summary>Register / log in / log out against the dashboard server. On success the token and name go to StreamSDK.</summary>
    [AddComponentMenu("WebRTC Stream SDK/Samples/Auth Client")]
    public class AuthClient : MonoBehaviour
    {
        [Serializable] private class Creds { public string username; public string password; }
        [Serializable] private class UserDto { public int id; public string username; }
        [Serializable] private class AuthReply { public string token; public UserDto user; public string error; }

        [SerializeField] private StreamSDK streamSDK;

        public string Username { get; private set; }

        private void Awake()
        {
            if (streamSDK == null) streamSDK = StreamSDK.Instance;
        }

        /// <param name="done">(success, username or error message)</param>
        public void Login(string username, string password, Action<bool, string> done) =>
            StartCoroutine(Call("login", username, password, done));

        public void Register(string username, string password, Action<bool, string> done) =>
            StartCoroutine(Call("register", username, password, done));

        public void Logout()
        {
            if (streamSDK != null && !string.IsNullOrEmpty(streamSDK.AuthToken))
                StartCoroutine(LogoutCall(streamSDK.HttpBaseUrl, streamSDK.AuthToken));
            if (streamSDK != null) streamSDK.SetAuthToken(null);
            Username = null;
        }

        private IEnumerator Call(string action, string username, string password, Action<bool, string> done)
        {
            if (streamSDK == null) streamSDK = StreamSDK.Instance;
            if (streamSDK == null || string.IsNullOrEmpty(streamSDK.HttpBaseUrl))
            {
                done?.Invoke(false, "StreamSDK or server address is missing.");
                yield break;
            }

            var body = JsonUtility.ToJson(new Creds { username = (username ?? "").Trim(), password = password });
            using (var req = new UnityWebRequest($"{streamSDK.HttpBaseUrl}/api/auth/{action}", "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.timeout = 10;
                yield return req.SendWebRequest();

                AuthReply reply = null;
                try { reply = JsonUtility.FromJson<AuthReply>(req.downloadHandler.text); } catch { /* not JSON */ }

                if (req.result == UnityWebRequest.Result.Success && reply != null &&
                    !string.IsNullOrEmpty(reply.token) && reply.user != null)
                {
                    Username = reply.user.username;
                    streamSDK.SetAuthToken(reply.token);
                    streamSDK.SetPlayerName(Username);
                    done?.Invoke(true, Username);
                }
                else
                {
                    string msg = reply != null && !string.IsNullOrEmpty(reply.error) ? reply.error
                        : req.result == UnityWebRequest.Result.ConnectionError ? "Cannot reach the server."
                        : $"Request failed ({req.responseCode}).";
                    done?.Invoke(false, msg);
                }
            }
        }

        private static IEnumerator LogoutCall(string baseUrl, string token)
        {
            using (var req = new UnityWebRequest($"{baseUrl}/api/auth/logout", "POST"))
            {
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Authorization", "Bearer " + token);
                req.timeout = 5;
                yield return req.SendWebRequest(); // best effort
            }
        }
    }
}