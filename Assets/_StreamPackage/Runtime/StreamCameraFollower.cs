using UnityEngine;

namespace WebRTCStreamSDK
{
    /// <summary>
    /// A streaming copy of the camera the player looks through. It is a child of that camera, has no AudioListener or
    /// MainCamera tag, keeps the same field of view, and is disabled (draws nothing) until StreamSDK streams it.
    /// </summary>
    [AddComponentMenu("")]
    [DefaultExecutionOrder(32000)] // copy the field of view after game scripts have changed it
    [RequireComponent(typeof(Camera))]
    public class StreamCameraFollower : MonoBehaviour
    {
        // Render pipeline settings live in a separate component that Camera.CopyFrom() does not copy.
        // Looked up by name so the SDK does not depend on a render pipeline package.
        private static readonly string[] PipelineDataComponents = { "UniversalAdditionalCameraData", "HDAdditionalCameraData" };

        private Camera _source;
        private Camera _camera;

        public static Camera Create(Camera source)
        {
            var go = new GameObject("WebRTC_StreamCamera");
            go.transform.SetParent(source.transform, false);

            var cam = go.AddComponent<Camera>();
            cam.enabled = false;
            cam.CopyFrom(source);
            cam.enabled = false;
            cam.targetTexture = null;
            cam.rect = new Rect(0f, 0f, 1f, 1f); // fill the video even if the player's view is a split screen
            cam.ResetAspect();

            // CopyFrom also moves the camera
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            foreach (string typeName in PipelineDataComponents)
            {
                var data = source.GetComponent(typeName);
                if (data != null) JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(data), go.AddComponent(data.GetType()));
            }

            var follower = go.AddComponent<StreamCameraFollower>();
            follower._source = source;
            follower._camera = cam;
            return cam;
        }

        private void LateUpdate()
        {
            if (_source != null) _camera.fieldOfView = _source.fieldOfView;
        }
    }
}
