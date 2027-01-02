using UnityEngine;
using WebRTCStreamSDK.Multiplayer;

namespace WebRTCStream
{
    /// <summary>Shows what a player sent, on every PC: the "steer" and "lights" values and the "horn" event.</summary>
    [RequireComponent(typeof(NetworkPlayer))]
    [AddComponentMenu("WebRTC Stream SDK/Samples/Demo Player Display")]
    public class DemoPlayerDisplay : MonoBehaviour
    {
        [Tooltip("Optional. Turned to the left and right, like front wheels or a head.")]
        [SerializeField] private Transform steered;
        [Tooltip("Optional.")]
        [SerializeField] private GameObject lights;

        private NetworkPlayer _player;

        private void Awake() => _player = GetComponent<NetworkPlayer>();

        private void OnEnable()
        {
            _player.Received += OnReceived;
            _player.Collided += OnCollided;
        }

        private void OnDisable()
        {
            _player.Received -= OnReceived;
            _player.Collided -= OnCollided;
        }

        private void Update()
        {
            if (steered != null) steered.localRotation = Quaternion.Euler(0f, _player.GetFloat("steer") * 30f, 0f);
            if (lights != null) lights.SetActive(_player.GetBool("lights"));
        }

        private void OnReceived(string name, string data)
        {
            if (name == "horn") Debug.Log($"{_player.PlayerName} sounds the horn");
        }

        private void OnCollided(NetworkPlayer other, Vector3 point, float speed)
        {
            if (_player.IsMine) Debug.Log($"You hit {other.PlayerName} at {speed:F1} m/s");
        }
    }
}
