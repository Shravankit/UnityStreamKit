using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using WebRTCStreamSDK;
using WebRTCStreamSDK.Multiplayer;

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
        [Tooltip("Multiplayer: if the build has a scene with the requested name plus this, it is loaded instead. For example Streaming_Multiplayer for Streaming. Otherwise the requested scene itself is used.")]
        [SerializeField] private string multiplayerSuffix = "_Multiplayer";
        [Tooltip("Multiplayer: this prefab is added to the scene when the instructor starts a session, if the scene has no MultiplayerManager of its own. Nothing is added for one player.")]
        [SerializeField] private MultiplayerManager multiplayerManager;
        [Tooltip("Start streaming the new scene's camera right after it loads.")]
        [SerializeField] private bool streamAfterLoad = true;
        [Tooltip("How long to wait for a camera to appear in the new scene.")]
        [SerializeField] private float cameraWaitSeconds = 3f;

        [Tooltip("Testing: if the requested scene is not in the build, stream the CURRENT scene instead of failing. Leave off for normal use.")]
        [SerializeField] private bool streamCurrentSceneIfMissing = false;

        /// <summary>Fires after the scene is loaded (and streaming started, if enabled).</summary>
        public event Action<string> OnSceneLoaded;

        private const string SceneMissingMessage = "This scene is not installed";

        private bool _loading;
        private bool _returnAfterLoad; // the instructor stopped the scene while it was still loading
        private bool _wasMultiplayer; // the scene that is open now
        private int _lobbyBuildIndex = -1; // the scene the first launch was made from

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
            streamSDK.OnServerError += HandleServerError;
            streamSDK.OnReturnToLobbyRequested += StopScene;
            SceneManager.sceneLoaded += AddMultiplayerManager;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= AddMultiplayerManager;
            if (streamSDK == null) return;
            streamSDK.OnLaunchRequested -= Launch;
            streamSDK.OnServerError -= HandleServerError;
            streamSDK.OnReturnToLobbyRequested -= StopScene;
        }

        // Called before the Start() of the scene's scripts, so the vehicle is locked in time.
        private void AddMultiplayerManager(Scene scene, LoadSceneMode mode)
        {
            if (!_loading || _returnAfterLoad || mode != LoadSceneMode.Single || streamSDK.Session == null) return;
            if (multiplayerManager != null && MultiplayerManager.Current == null) Instantiate(multiplayerManager);
        }

        // The server rejected this player during an exercise: only the lobby scene has the login panel.
        private void HandleServerError(string message)
        {
            if (!_loading) ReturnToLobby(); // otherwise LoadRoutine notices once the scene has loaded
        }

        /// <summary>Leave the scene and wait in the lobby for the next one. Called when the instructor stops the scene.</summary>
        public void StopScene()
        {
            if (_loading) { _returnAfterLoad = true; return; } // LoadRoutine does it once the scene has loaded

            streamSDK.StopStreaming();
            streamSDK.SetState(StreamSDK.StateWaiting, "");

            // The scene may have paused the game or hidden the mouse, which the lobby needs.
            Time.timeScale = 1f;
            AudioListener.pause = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            ReturnToLobby();
        }

        private void ReturnToLobby()
        {
            if (_lobbyBuildIndex >= 0 && SceneManager.GetActiveScene().buildIndex != _lobbyBuildIndex)
                SceneManager.LoadScene(_lobbyBuildIndex);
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
            _returnAfterLoad = false;

            string activeScene = SceneManager.GetActiveScene().name;
            bool launchedFromLobby = streamSDK.IsInLobby;

            Debug.Log($"[SceneLauncher] Requested: {scene}");

            bool multiplayer = streamSDK.Session != null;
            int buildIndex = -1;
            if (multiplayer) buildIndex = FindSceneBuildIndex(WithoutExtension(scene) + multiplayerSuffix, false);
            if (buildIndex < 0) buildIndex = FindSceneBuildIndex(scene);

            // Scene not found
            if (buildIndex < 0)
            {
                if (!streamCurrentSceneIfMissing)
                {
                    _loading = false;
                    streamSDK.CancelLaunch(SceneMissingMessage);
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
            // A multiplayer scene is loaded again for a new session, and when its player continues alone.
            if (buildIndex >= 0 &&
                (buildIndex != SceneManager.GetActiveScene().buildIndex || multiplayer || _wasMultiplayer))
            {
                Debug.Log(
                    $"[SceneLauncher] Loading Build Index: {buildIndex}"
                );

                if (_lobbyBuildIndex < 0)
                    _lobbyBuildIndex = SceneManager.GetActiveScene().buildIndex;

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

            _wasMultiplayer = multiplayer;

            // Logged out or rejected by the server while loading: do not start a stream without a login.
            if (launchedFromLobby && !streamSDK.IsInLobby)
            {
                _loading = false;
                ReturnToLobby();
                yield break;
            }

            if (_returnAfterLoad)
            {
                _loading = false;
                StopScene();
                yield break;
            }

            // Find streaming camera
            if (streamAfterLoad)
            {
                Camera cam = null;
                float waited = 0f;

                while (waited < cameraWaitSeconds && !_returnAfterLoad)
                {
                    cam = FindStreamCamera();

                    // The player's object may bring its own camera, and the server chooses the object.
                    var players = MultiplayerManager.Current;
                    bool ready = players == null || players.LocalPlayer != null;
                    if (multiplayer && players == null)
                    {
                        Debug.LogError($"[SceneLauncher] '{scene}' has no MultiplayerManager, and none is set on the SceneLauncher, so this player is alone in it.");
                        multiplayer = false; // say it once
                    }

                    if (cam != null && ready) break;
                    waited += Time.unscaledDeltaTime;
                    yield return null;
                }

                if (_returnAfterLoad) // stopped while waiting for the camera
                {
                    _loading = false;
                    StopScene();
                    yield break;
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

        private static string WithoutExtension(string scene) =>
            scene.EndsWith(".unity", StringComparison.OrdinalIgnoreCase) ? scene.Substring(0, scene.Length - 6) : scene;

        private static int FindSceneBuildIndex(string requestedScene, bool required = true)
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

            if (required) Debug.LogError(
                $"[SceneLauncher] Scene '{requestedScene}' was not found " +
                "in the active Build Profile scene list."
            );

            return -1;
        }


        // The StreamCameraMarker camera, otherwise the main camera, otherwise the first enabled camera.
        // StreamSDK streams a copy of the player's own camera, so the last two do not black out the screen.
        private static Camera FindStreamCamera()
        {
            var marked = StreamCameraMarker.NewCamera;
            if (marked != null) return marked; // disabled until it streams
            var main = Camera.main;
            if (main != null && main.enabled) return main;
            var all = Camera.allCameras;
            return all.Length > 0 ? all[0] : null;
        }
    }
}