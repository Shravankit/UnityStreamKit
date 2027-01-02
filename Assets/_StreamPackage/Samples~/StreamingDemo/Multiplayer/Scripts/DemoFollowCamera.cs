using UnityEngine;
using WebRTCStreamSDK.Multiplayer;

namespace WebRTCStream
{
    /// <summary>Keeps the scene's camera behind this player's object.</summary>
    [AddComponentMenu("WebRTC Stream SDK/Samples/Demo Follow Camera")]
    public class DemoFollowCamera : MonoBehaviour
    {
        [SerializeField] private Vector3 offset = new Vector3(0f, 4f, -8f);

        private void LateUpdate()
        {
            var manager = MultiplayerManager.Current;
            if (manager == null || manager.LocalPlayer == null) return;
            var player = manager.LocalPlayer.transform;
            transform.position = Vector3.Lerp(transform.position, player.TransformPoint(offset), 1f - Mathf.Exp(-8f * Time.deltaTime));
            transform.LookAt(player.position + Vector3.up);
        }
    }
}
