using System;
using UnityEngine;

namespace WebRTCStreamSDK
{
    /// <summary>
    /// Settings for the camera views the instructor chooses on the website: what the camera looks at, and where it is
    /// put for each view. Put one in the scene. Without it the SDK finds the vehicle and the distances by itself.
    /// "driver" is not listed: it is always the student's own view.
    /// </summary>
    [AddComponentMenu("WebRTC Stream SDK/Camera View Manager")]
    public class CameraViewManager : MonoBehaviour
    {
        [Serializable]
        public class View
        {
            [Tooltip("front, rear, left, right, top or perspective")]
            public string name;
            [Tooltip("Where around the target the camera is, in degrees: 0 = front, 90 = right, 180 = behind, 270 = left.")]
            public float angle;
            [Tooltip("Metres from the centre of the target, along the ground.")]
            [Min(0f)] public float distance;
            [Tooltip("Metres above the centre of the target.")]
            public float height;
            [Tooltip("Optional. Put the camera exactly here instead, looking along the blue (Z) axis. Walls are ignored.")]
            public Transform position;
        }

        [Tooltip("The object the camera looks at and follows. Its blue (Z) arrow must point forward. Empty = the vehicle is searched for.")]
        [SerializeField] private GameObject target;
        [SerializeField] private View[] views = DefaultViews();

        [Tooltip("Seconds the camera takes to move to another view. 0 = jump there.")]
        [Min(0f)] public float transitionSeconds = 0.8f;
        [Tooltip("Layers the camera does not go behind. Objects with a Rigidbody, such as other cars, never block it.")]
        public LayerMask walls = Physics.DefaultRaycastLayers;

        public static CameraViewManager Current { get; private set; }

        /// <summary>Null if nothing is assigned.</summary>
        public Transform Target => target != null ? target.transform : null;

        // Metres, for a truck about 8 m long.
        internal static View[] DefaultViews() => new[]
        {
            new View { name = "front", angle = 0f, distance = 9.5f, height = 3.5f },
            new View { name = "rear", angle = 180f, distance = 9.5f, height = 3.5f },
            new View { name = "left", angle = 270f, distance = 9.5f, height = 3.5f },
            new View { name = "right", angle = 90f, distance = 9.5f, height = 3.5f },
            new View { name = "top", angle = 180f, distance = 0f, height = 16f },
            new View { name = "perspective", angle = 140f, distance = 8.5f, height = 5f },
        };

        private void OnEnable() => Current = this;
        private void OnDisable() { if (Current == this) Current = null; }

        // Keeps every view in the list, so its distance can be edited.
        private void OnValidate()
        {
            foreach (var standard in DefaultViews())
            {
                var view = Find(standard.name);
                if (view == null)
                {
                    Array.Resize(ref views, views.Length + 1);
                    views[views.Length - 1] = standard;
                }
                else if (view.distance == 0f && view.height == 0f) // would be inside the target
                {
                    view.angle = standard.angle;
                    view.distance = standard.distance;
                    view.height = standard.height;
                }
            }
        }

        internal View Find(string view) => Find(views, view);

        internal static View Find(View[] list, string view) =>
            Array.Find(list, v => v != null && string.Equals(v.name?.Trim(), view, StringComparison.OrdinalIgnoreCase));
    }
}
