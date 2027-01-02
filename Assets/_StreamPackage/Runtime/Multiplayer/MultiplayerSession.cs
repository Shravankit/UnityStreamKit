using System;

namespace WebRTCStreamSDK.Multiplayer
{
    /// <summary>What this player needs to join a multiplayer game. The server sends it with the scene to load.</summary>
    [Serializable]
    public class MultiplayerSession
    {
        public string id;
        public string name; // this player's name
        public int port;
        public string key;  // secret, one per player
    }

    public enum MultiplayerState
    {
        /// <summary>No multiplayer session: one player, without a server.</summary>
        Single,
        Connecting,
        /// <summary>In the scene, until the server says that everyone is here.</summary>
        Waiting,
        Playing,
        /// <summary>The connection was lost. It is tried again until it works.</summary>
        Reconnecting,
        /// <summary>The server ended the session, or does not know this player any more.</summary>
        Ended,
    }
}
