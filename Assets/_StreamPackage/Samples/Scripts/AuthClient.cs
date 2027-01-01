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

        public string Username => Sdk != null && !string.IsNullOrEmpty(Sdk.AuthToken) ? Sdk.PlayerName : null;

        // When the lobby scene is loaded again, streamSDK points at a duplicate that destroys itself,
        // so the live instance always wins over the inspector reference.
        private StreamSDK Sdk => StreamSDK.Instance != null ? StreamSDK.Instance : streamSDK;

        /// <param name="done">(success, username or error message)</param>
        public void Login(string username, string password, Action<bool, string> done) =>
            StartCoroutine(Call("login", username, password, done));

        public void Register(string username, string password, Action<bool, string> done) =>
            StartCoroutine(Call("register", username, password, done));

        public void Logout()
        {
            var sdk = Sdk;
            if (sdk == null || string.IsNullOrEmpty(sdk.AuthToken)) return;
            StartCoroutine(LogoutCall(sdk.HttpBaseUrl, sdk.AuthToken));
            sdk.SetAuthToken(null);
        }

        private IEnumerator Call(string action, string username, string password, Action<bool, string> done)
        {
            var sdk = Sdk;
            if (sdk == null || string.IsNullOrEmpty(sdk.HttpBaseUrl))
            {
                done?.Invoke(false, "StreamSDK or server address is missing.");
                yield break;
            }

            var body = JsonUtility.ToJson(new Creds { username = (username ?? "").Trim(), password = password });
            using (var req = new UnityWebRequest($"{sdk.HttpBaseUrl}/api/auth/{action}", "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.timeout = 10;

                // Sending can throw (e.g. when Player Settings block plain HTTP); the caller must still get an answer.
                UnityWebRequestAsyncOperation sending = null;
                string sendError = null;
                try { sending = req.SendWebRequest(); }
                catch (Exception e) { sendError = e.Message; }
                if (sendError != null)
                {
                    Debug.LogWarning($"[AuthClient] {sendError}");
                    done?.Invoke(false, $"Could not contact the server: {sendError}");
                    yield break;
                }
                yield return sending;

                AuthReply reply = null;
                try { reply = JsonUtility.FromJson<AuthReply>(req.downloadHandler.text); } catch { /* not JSON */ }

                if (req.result == UnityWebRequest.Result.Success && reply != null &&
                    !string.IsNullOrEmpty(reply.token) && reply.user != null)
                {
                    sdk.SetAuthToken(reply.token);
                    sdk.SetPlayerName(reply.user.username);
                    done?.Invoke(true, reply.user.username);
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