using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using WebRTCStreamSDK;

namespace WebRTCStream
{
    /// <summary>
    /// Handles the instructor's "start this scene" button: loads the scene, finds its camera and streams it.
    /// Must sit on the SAME root object as StreamSDK (tick "Persist Across Scenes" on the SDK) so this
    /// component's coroutine survives the scene change.
    /// The scene must be in File > Build Profiles / Build Settings.
    /// </summary>
    [AddComponentMenu("WebRTC Stream SDK/Samples/Scene Launcher")]
    public class SceneLauncher : MonoBehaviour
    {
        [SerializeField] private StreamSDK streamSDK;
        [Tooltip("Used when the instructor's request carries no scene name.")]
        [SerializeField] private string defaultScene = "Streaming";
        [Tooltip("Start streaming the new scene's camera right after it loads.")]
        [SerializeField] private bool streamAfterLoad = true;
        [Tooltip("How long to wait for a camera to appear in the new scene.")]
        [SerializeField] private float cameraWaitSeconds = 3f;

        [Tooltip("Testing: if the requested scene is not in the build (or is the current scene), stream the CURRENT scene instead of failing.")]
        [SerializeField] private bool streamCurrentSceneIfMissing = true;

        /// <summary>Fires after the scene is loaded (and streaming started, if enabled).</summary>
        public event Action<string> OnSceneLoaded;

        private bool _loading;

        private void Awake()
        {
            if (streamSDK == null) streamSDK = GetComponent<StreamSDK>();
        }

        private void OnEnable()
        {
            if (streamSDK == null) streamSDK = StreamSDK.Instance;
            if (streamSDK == null) { Debug.LogError("[SceneLauncher] No StreamSDK found."); return; }

            if (transform.root != streamSDK.transform.root)
                Debug.LogWarning("[SceneLauncher] Put this on the same root object as StreamSDK, otherwise it is destroyed by the scene change it triggers.");

            streamSDK.OnLaunchRequested += Launch;
        }

        private void OnDisable()
        {
            if (streamSDK != null) streamSDK.OnLaunchRequested -= Launch;
        }

        public void Launch(string scene)
        {
            if (_loading)
            {
                Debug.LogWarning("[SceneLauncher] Another scene is already loading.");
                return;
            }

            string requestedScene = string.IsNullOrWhiteSpace(scene)
                ? defaultScene
                : scene.Trim();

            Debug.Log($"[SceneLauncher] Launch requested: {requestedScene}");

            StartCoroutine(LoadRoutine(requestedScene));
        }

        private IEnumerator LoadRoutine(string scene)
        {
            _loading = true;

            string activeScene = SceneManager.GetActiveScene().name;

            Debug.Log($"[SceneLauncher] Requested: {scene}");

            int buildIndex = FindSceneBuildIndex(scene);

            // Scene not found
            if (buildIndex < 0)
            {
                if (!streamCurrentSceneIfMissing)
                {
                    streamSDK.CancelLaunch();
                    _loading = false;
                    yield break;
                }

                Debug.LogWarning(
                    "[SceneLauncher] Scene not found. Using current scene."
                );

                scene = activeScene;
            }
            else
            {
                // Get actual registered scene name
                scene = System.IO.Path.GetFileNameWithoutExtension(
                    SceneUtility.GetScenePathByBuildIndex(buildIndex)
                );
            }

            // Stop existing stream
            if (streamSDK.IsStreaming)
            {
                streamSDK.StopStreaming();
                yield return null;
            }

            // Load by Build Index
            if (buildIndex >= 0 &&
                buildIndex != SceneManager.GetActiveScene().buildIndex)
            {
                Debug.Log(
                    $"[SceneLauncher] Loading Build Index: {buildIndex}"
                );

                AsyncOperation operation =
                    SceneManager.LoadSceneAsync(
                        buildIndex,
                        LoadSceneMode.Single
                    );

                if (operation == null)
                {
                    Debug.LogError("[SceneLauncher] LoadSceneAsync returned null.");

                    streamSDK.CancelLaunch();
                    _loading = false;
                    yield break;
                }

                while (!operation.isDone)
                    yield return null;

                yield return null;

                Debug.Log(
                    $"[SceneLauncher] Active Scene: " +
                    SceneManager.GetActiveScene().name
                );
            }

            // Find streaming camera
            if (streamAfterLoad)
            {
                Camera cam = null;
                float waited = 0f;

                while (cam == null && waited < cameraWaitSeconds)
                {
                    cam = FindStreamCamera();

                    if (cam == null)
                    {
                        waited += Time.unscaledDeltaTime;
                        yield return null;
                    }
                }

                if (cam == null)
                {
                    Debug.LogError(
                        $"[SceneLauncher] No camera found in {scene}"
                    );

                    streamSDK.SetState(StreamSDK.StateWaiting, scene);
                    _loading = false;
                    yield break;
                }

                streamSDK.StartStreaming(cam);
            }

            streamSDK.SetState(StreamSDK.StatePlaying, scene);

            _loading = false;

            OnSceneLoaded?.Invoke(scene);

            Debug.Log($"[SceneLauncher] Scene launched successfully: {scene}");
        }

        private static int FindSceneBuildIndex(string requestedScene)
        {
            if (string.IsNullOrWhiteSpace(requestedScene))
                return -1;

            requestedScene = requestedScene.Trim()
                .Replace("\\", "/");

            string requestedName =
                System.IO.Path.GetFileNameWithoutExtension(requestedScene);

            int sceneCount = SceneManager.sceneCountInBuildSettings;

            Debug.Log($"[SceneLauncher] Scenes registered: {sceneCount}");

            for (int i = 0; i < sceneCount; i++)
            {
                string scenePath = SceneUtility.GetScenePathByBuildIndex(i);

                string sceneName =
                    System.IO.Path.GetFileNameWithoutExtension(scenePath);

                Debug.Log($"[SceneLauncher] Build Index {i}: {scenePath}");

                if (string.Equals(
                    requestedScene,
                    scenePath,
                    StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(
                    requestedName,
                    sceneName,
                    StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            Debug.LogError(
                $"[SceneLauncher] Scene '{requestedScene}' was not found " +
                "in the active Build Profile scene list."
            );

            return -1;
        }


        // Camera tagged MainCamera, otherwise the first enabled camera.
        private static Camera FindStreamCamera()
        {
            var marked = StreamCameraMarker.NewCamera;
            if (marked != null && marked.enabled) return marked;
            var main = Camera.main;
            if (main != null && main.enabled) return main;
            var all = Camera.allCameras;
            return all.Length > 0 ? all[0] : null;
        }
    }
}