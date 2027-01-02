using UnityEngine;

namespace WebRTCStreamSDK.Multiplayer
{
    /// <summary>
    /// A place where a player starts, with the blue (Z) arrow pointing forward. Used by a MultiplayerManager whose
    /// Spawn Points list is empty. The first one in the Hierarchy is position 1.
    /// </summary>
    [AddComponentMenu("WebRTC Stream SDK/Multiplayer/Spawn Point")]
    public class SpawnPoint : MonoBehaviour { }
}
