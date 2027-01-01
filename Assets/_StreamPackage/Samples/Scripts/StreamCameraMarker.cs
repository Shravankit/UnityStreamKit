
using UnityEngine;
using WebRTCStreamSDK;

namespace WebRTCStream
{
    /// <summary>
    /// Automatically creates a dedicated streaming camera
    /// as a child of the Main Camera. It stays disabled until StreamSDK streams it,
    /// so it never draws to the player's screen.
    /// </summary>
    [AddComponentMenu("WebRTC Stream SDK/Samples/Stream Camera Marker")]
    public class StreamCameraMarker : MonoBehaviour
    {
        public static Camera NewCamera { get; private set; }

        private Camera _cam;
        private GameObject _cameraObject;

        private void OnEnable()
        {
            Camera mainCamera = Camera.main;

            if (mainCamera == null)
            {
                Debug.LogError("StreamCameraMarker: Main Camera not found.");
                return;
            }

            // Create streaming camera
            _cam = StreamCameraFollower.Create(mainCamera);
            _cameraObject = _cam.gameObject;

            // Assign streaming camera
            NewCamera = _cam;
        }

        private void OnDisable()
        {
            if (NewCamera == _cam)
                NewCamera = null;

            if (_cameraObject != null)
                Destroy(_cameraObject);
        }
    }
}
