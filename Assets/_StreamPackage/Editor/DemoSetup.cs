using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace WebRTCStreamSDK.Editor
{
    /// <summary>Prepares a project to run the imported "Lobby and Streaming Demo" sample.</summary>
    internal static class DemoSetup
    {
        private const string Menu = "Tools/WebRTC Stream SDK/Set Up Demo";

        // Importing a sample keeps the scenes' GUIDs, so they are found wherever the folder is moved.
        private static readonly string[] SceneGuids =
        {
            "fd66cc26b6690724188bafc1789139dc", // Lobby
            "8b88eec570c73ad42840127f58f0f9a9", // Streaming
            "b46e8952868d1834cbf689f1836563f2", // Streaming_Multiplayer
        };

        [MenuItem(Menu)]
        private static void SetUp()
        {
            if (!Apply(out string lobby))
            {
                EditorUtility.DisplayDialog("WebRTC Stream SDK",
                    "Import the demo first, or again if it is from before version 1.5.0: Window > Package Manager > WebRTC Stream SDK > Samples > Import.", "OK");
                return;
            }

            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(lobby);
        }

        /// <summary>Returns false, and changes nothing, if the demo is not in the project.</summary>
        internal static bool Apply(out string lobby)
        {
            var paths = SceneGuids.Select(AssetDatabase.GUIDToAssetPath).ToArray();
            lobby = paths[0];
            if (paths.Any(p => AssetDatabase.LoadAssetAtPath<SceneAsset>(p) == null)) return false;

            // The launcher can only load scenes from this list. Existing entries stay as they are.
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            foreach (string path in paths)
            {
                var existing = scenes.Find(s => s.path == path);
                if (existing != null) existing.enabled = true;
                else scenes.Add(new EditorBuildSettingsScene(path, true));
            }
            EditorBuildSettings.scenes = scenes.ToArray();

            PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed; // the server uses plain http
            PlayerSettings.runInBackground = true; // keep streaming while the browser has focus
            AssetDatabase.SaveAssets();

            Debug.Log("[WebRTCStreamSDK] Demo ready: added the Lobby, Streaming and Streaming_Multiplayer scenes to the build list, " +
                      "allowed plain HTTP and turned on Run In Background. Press Play in the Lobby scene.");
            return true;
        }
    }
}
