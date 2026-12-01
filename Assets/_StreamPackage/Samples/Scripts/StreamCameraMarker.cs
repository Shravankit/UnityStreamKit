
using UnityEngine;

namespace WebRTCStream
{
    /// <summary>
    /// Automatically creates a dedicated streaming camera
    /// as a child of the Main Camera.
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
            _cameraObject = new GameObject("WebRTC_StreamCamera");

            // Make it a child of Main Camera
            _cameraObject.transform.SetParent(mainCamera.transform, false);

            // Match local transform
            _cameraObject.transform.localPosition = Vector3.zero;
            _cameraObject.transform.localRotation = Quaternion.identity;
            _cameraObject.transform.localScale = Vector3.one;

            // Add Camera component
            _cam = _cameraObject.AddComponent<Camera>();

            // Copy Main Camera settings
            _cam.CopyFrom(mainCamera);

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
