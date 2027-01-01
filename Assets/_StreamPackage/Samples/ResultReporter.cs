using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Networking;
using WebRTCStreamSDK;

namespace WebRTCStream
{
    /// <summary>
    /// Sends an exercise result to the dashboard server (POST /api/results).
    /// Usage:  reporter.Report("Parking", score: 82, durationSec: 143f, passed: true);
    /// The player name matches the stream's name, so results line up with the Players page.
    /// </summary>
    [AddComponentMenu("WebRTC Stream SDK/Samples/Result Reporter")]
    public class ResultReporter : MonoBehaviour
    {
        [Serializable]
        private class ResultDto
        {
            public string playerName;
            public string exercise;
            public float score;
            public float durationSec;
            public bool passed;
            public string details;
        }

        [SerializeField] private StreamSDK streamSDK;
        [SerializeField] private int maxAttempts = 3;
        [SerializeField] private float retryDelaySeconds = 2f;

        public UnityEvent onSent;
        public UnityEvent<string> onFailed;

        private void Awake()
        {
            if (streamSDK == null) streamSDK = StreamSDK.Instance;
        }

        public void Report(string exercise, float score, float durationSec, bool passed, string details = "")
        {
            if (streamSDK == null) streamSDK = StreamSDK.Instance;
            if (streamSDK == null) { Fail("No StreamSDK found."); return; }
            if (string.IsNullOrEmpty(streamSDK.HttpBaseUrl) || string.IsNullOrEmpty(streamSDK.PlayerName))
            {
                Fail("The SDK has no server address or player name yet. Call EnterLobby() or StartStreaming() first.");
                return;
            }

            var body = JsonUtility.ToJson(new ResultDto
            {
                playerName = streamSDK.PlayerName,
                exercise = exercise,
                score = score,
                durationSec = durationSec,
                passed = passed,
                details = details
            });
            StartCoroutine(Post($"{streamSDK.HttpBaseUrl}/api/results", body));
        }

        private IEnumerator Post(string url, string json)
        {
            string error = null;
            for (int attempt = 1; attempt <= Mathf.Max(1, maxAttempts); attempt++)
            {
                using (var req = new UnityWebRequest(url, "POST"))
                {
                    req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                    req.downloadHandler = new DownloadHandlerBuffer();
                    req.SetRequestHeader("Content-Type", "application/json");
                    if (!string.IsNullOrEmpty(streamSDK.AuthToken))
                        req.SetRequestHeader("Authorization", "Bearer " + streamSDK.AuthToken);
                    yield return req.SendWebRequest();

                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        onSent?.Invoke();
                        yield break;
                    }
                    if (req.responseCode == 401) // the login expired: retrying cannot help
                    {
                        Fail("Log in again to save results");
                        yield break;
                    }
                    error = $"{req.responseCode} {req.error}";
                }
                if (attempt < maxAttempts) yield return new WaitForSecondsRealtime(retryDelaySeconds);
            }
            Fail($"Could not send the result: {error}");
        }

        private void Fail(string message)
        {
            Debug.LogWarning($"[ResultReporter] {message}");
            onFailed?.Invoke(message);
        }
    }
}