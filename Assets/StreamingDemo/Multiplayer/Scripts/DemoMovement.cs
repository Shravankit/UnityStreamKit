using UnityEngine;
using WebRTCStreamSDK.Multiplayer;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif

namespace WebRTCStream
{
    /// <summary>
    /// Moves the player's own object with the arrow keys or WASD. L switches a value the others see, H sends an event.
    /// It is in "Only For Owner" of the prefab's NetworkPlayer, so it never runs on other players' objects.
    /// Replace it with your own vehicle or character script: nothing in it is needed for multiplayer.
    /// </summary>
    [RequireComponent(typeof(Rigidbody), typeof(NetworkPlayer))]
    [AddComponentMenu("WebRTC Stream SDK/Samples/Demo Movement")]
    public class DemoMovement : MonoBehaviour
    {
        [SerializeField] private float speed = 8f;
        [SerializeField] private float turnSpeed = 90f;

        private Rigidbody _body;
        private NetworkPlayer _player;
        private float _forward, _turn;

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _player = GetComponent<NetworkPlayer>();
        }

        private void Update()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            _forward = Input.GetAxis("Vertical");
            _turn = Input.GetAxis("Horizontal");
            bool light = Input.GetKeyDown(KeyCode.L), horn = Input.GetKeyDown(KeyCode.H);
#elif ENABLE_INPUT_SYSTEM
            var keys = Keyboard.current;
            if (keys == null) return;
            _forward = (keys.wKey.isPressed || keys.upArrowKey.isPressed ? 1 : 0) - (keys.sKey.isPressed || keys.downArrowKey.isPressed ? 1 : 0);
            _turn = (keys.dKey.isPressed || keys.rightArrowKey.isPressed ? 1 : 0) - (keys.aKey.isPressed || keys.leftArrowKey.isPressed ? 1 : 0);
            bool light = keys.lKey.wasPressedThisFrame, horn = keys.hKey.wasPressedThisFrame;
#else
            bool light = false, horn = false;
#endif
            _player.Set("steer", _turn);
            if (light) _player.Set("lights", !_player.GetBool("lights"));
            if (horn) _player.Send("horn");
        }

        private void FixedUpdate()
        {
            _body.MoveRotation(_body.rotation * Quaternion.Euler(0f, _turn * turnSpeed * Time.fixedDeltaTime, 0f));
            var velocity = transform.forward * (_forward * speed);
#if UNITY_6000_0_OR_NEWER
            velocity.y = _body.linearVelocity.y;
            _body.linearVelocity = velocity;
#else
            velocity.y = _body.velocity.y;
            _body.velocity = velocity;
#endif
        }
    }
}
