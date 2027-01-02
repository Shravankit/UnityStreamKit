using UnityEngine;
using WebRTCStreamSDK.Multiplayer;

namespace WebRTCStream
{
    /// <summary>Plain on-screen text: who the game is waiting for, a lost connection, and the players.</summary>
    [AddComponentMenu("WebRTC Stream SDK/Samples/Multiplayer Status")]
    public class MultiplayerStatus : MonoBehaviour
    {
        private GUIStyle _style;

        private void OnGUI()
        {
            var manager = MultiplayerManager.Current;
            if (manager == null) return;
            if (_style == null) _style = new GUIStyle(GUI.skin.label) { fontSize = 22, alignment = TextAnchor.UpperCenter };

            GUI.Label(new Rect(0f, 20f, Screen.width, 40f), Describe(manager), _style);

            string list = "";
            foreach (var player in manager.Players)
                list += player.PlayerName + (player.IsMine ? " (you)" : player.IsConnected ? "" : " (connection lost)") + "\n";
            GUI.Label(new Rect(20f, 20f, 400f, 400f), list);
        }

        private static string Describe(MultiplayerManager manager)
        {
            switch (manager.State)
            {
                case MultiplayerState.Connecting: return "Connecting...";
                case MultiplayerState.Waiting: return "Waiting for " + string.Join(", ", manager.WaitingFor);
                case MultiplayerState.Reconnecting: return "Connection lost. Reconnecting...";
                case MultiplayerState.Ended: return "The session has ended";
                default: return "";
            }
        }
    }
}
