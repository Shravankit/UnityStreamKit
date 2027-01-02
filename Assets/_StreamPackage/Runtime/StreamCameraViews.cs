using UnityEngine;
using WebRTCStreamSDK.Multiplayer;

namespace WebRTCStreamSDK
{
    /// <summary>
    /// The camera views the instructor can choose on the website. Only the streamed camera moves; the player's own view
    /// stays as it is. StreamSDK adds this by itself. The camera looks at the target of a CameraViewManager, otherwise
    /// at this player's multiplayer object, the Rigidbody the camera is on, otherwise at the object tagged "Player".
    /// </summary>
    [AddComponentMenu("")]
    [DefaultExecutionOrder(32001)] // after the vehicle, game scripts and StreamCameraFollower have moved
    public class StreamCameraViews : MonoBehaviour
    {
        public const string Driver = "driver";

        private const float OutsideFieldOfView = 60f;
        private const float DefaultTransitionSeconds = 0.8f;
        private const float DefaultViewsRadius = 4.5f; // size of the vehicle the default distances are made for
        private const float CameraRadius = 0.3f;       // kept free between the camera and a wall
        private const float WallReturnSpeed = 4f;      // how fast the camera moves back out after a wall

        private static readonly CameraViewManager.View[] Defaults = CameraViewManager.DefaultViews();
        private static readonly RaycastHit[] Hits = new RaycastHit[64];

        // A place around the target. Moving between two of these circles the target and keeps looking at it.
        private struct Pose
        {
            public float Yaw, Pitch, Distance; // the camera looks along Yaw/Pitch and is Distance behind the centre
            public Quaternion Look;            // extra rotation when it does not look at the centre (driver, hand-placed)
            public float FieldOfView;
        }

        public string Current { get; private set; } = Driver;

        private Camera _camera;
        private CameraViewManager _manager; // may be null
        private CameraViewManager.View _view;
        private Transform _vehicle;
        private Vector3 _center; // of the vehicle, in its own space
        private float _scale;    // for the default distances

        private bool _outside;   // false = the camera is left alone in the driver's place
        private Pose _from, _shown;
        private float _moved;    // 0..1, from _from to the chosen view
        private float _free = 1f; // part of the distance that is not behind a wall

        private Vector3 _driverPosition;
        private Quaternion _driverRotation;
        private float _driverFieldOfView;

        internal static StreamCameraViews Add(Camera camera)
        {
            var views = camera.gameObject.AddComponent<StreamCameraViews>();
            views._camera = camera;
            return views;
        }

        /// <summary>Returns false, and keeps the current view, if the name is unknown or no vehicle was found.</summary>
        public bool Show(string view)
        {
            view = (view ?? "").Trim().ToLowerInvariant();
            if (view == Current) return true;
            if (view == Driver)
            {
                Current = Driver; // LateUpdate moves the camera back
                StartMove();
                return true;
            }

            var place = CameraViewManager.Find(Defaults, view);
            if (place == null)
            {
                Debug.LogWarning($"[StreamCameraViews] Unknown view '{view}'.");
                return false;
            }

            var vehicle = FindVehicle(out var manager);
            if (vehicle == null)
            {
                Debug.LogWarning("[StreamCameraViews] No vehicle found. Add a CameraViewManager to the scene and assign its target.");
                return false;
            }

            if (!_outside)
            {
                _driverPosition = transform.localPosition;
                _driverRotation = transform.localRotation;
                _driverFieldOfView = _camera.fieldOfView;
            }

            bool newVehicle = vehicle != _vehicle;
            _vehicle = vehicle;
            _manager = manager;
            float radius = Measure();
            if (!_outside || newVehicle)
            {
                _shown = PoseAt(transform.position, transform.rotation, _camera.fieldOfView);
                _free = 1f;
            }

            var own = manager != null ? manager.Find(view) : null;
            _view = own ?? place;
            _scale = own != null ? 1f : radius / DefaultViewsRadius; // distances in the manager are real metres
            _outside = true;
            Current = view;
            StartMove();
            return true;
        }

        private void StartMove()
        {
            _from = _shown;
            _moved = 0f;
        }

        private Transform FindVehicle(out CameraViewManager manager)
        {
            manager = CameraViewManager.Current;
            if (manager != null && manager.Target != null) return manager.Target;

            var multiplayer = MultiplayerManager.Current;
            if (multiplayer != null && multiplayer.LocalPlayer != null) return multiplayer.LocalPlayer.transform;

            var bodies = GetComponentsInParent<Rigidbody>();
            if (bodies.Length > 0) return bodies[bodies.Length - 1].transform; // the outermost one

            var player = GameObject.FindWithTag("Player");
            return player != null ? player.transform : null;
        }

        // Finds the centre of the vehicle and returns its size.
        private float Measure()
        {
            bool any = false;
            var bounds = new Bounds(_vehicle.position, Vector3.zero);
            foreach (var r in _vehicle.GetComponentsInChildren<Renderer>())
            {
                if (!(r is MeshRenderer || r is SkinnedMeshRenderer)) continue; // not smoke, trails, ...
                if (any) bounds.Encapsulate(r.bounds);
                else bounds = r.bounds;
                any = true;
            }
            _center = _vehicle.InverseTransformPoint(bounds.center);
            return Mathf.Clamp(bounds.extents.magnitude, 1.5f, 12f);
        }

        private void LateUpdate()
        {
            if (!_outside) return;
            if (_vehicle == null) { BackToDriver(); return; }

            float seconds = _manager != null ? _manager.transitionSeconds : DefaultTransitionSeconds;
            _moved = seconds > 0f ? Mathf.MoveTowards(_moved, 1f, Time.unscaledDeltaTime / seconds) : 1f;
            if (Current == Driver && _moved >= 1f) { BackToDriver(); return; }

            _shown = Blend(_from, Goal(out bool avoidWalls), Mathf.SmoothStep(0f, 1f, _moved));

            Vector3 center = _vehicle.TransformPoint(_center);
            Quaternion orbit = Heading() * Quaternion.Euler(_shown.Pitch, _shown.Yaw, 0f);
            Vector3 back = orbit * Vector3.back;

            float free = avoidWalls ? FreePart(center, back, _shown.Distance) : 1f;
            // In at once, so a wall is never in the picture. Out slowly, so it does not jump.
            _free = free < _free ? free : Mathf.Lerp(_free, free, 1f - Mathf.Exp(-WallReturnSpeed * Time.unscaledDeltaTime));

            transform.SetPositionAndRotation(center + back * (_shown.Distance * _free), orbit * _shown.Look);
            _camera.fieldOfView = _shown.FieldOfView;
        }

        // Where the camera has to be now for the chosen view.
        private Pose Goal(out bool avoidWalls)
        {
            avoidWalls = false;
            if (Current == Driver)
            {
                var parent = transform.parent;
                return parent == null
                    ? PoseAt(_driverPosition, _driverRotation, _driverFieldOfView)
                    : PoseAt(parent.TransformPoint(_driverPosition), parent.rotation * _driverRotation, _driverFieldOfView);
            }

            if (_view.position != null) return PoseAt(_view.position.position, _view.position.rotation, OutsideFieldOfView);

            avoidWalls = true;
            return new Pose
            {
                Yaw = _view.angle + 180f,
                Pitch = Mathf.Atan2(_view.height, _view.distance) * Mathf.Rad2Deg,
                Distance = new Vector2(_view.distance, _view.height).magnitude * _scale,
                Look = Quaternion.identity,
                FieldOfView = OutsideFieldOfView
            };
        }

        private Pose PoseAt(Vector3 position, Quaternion rotation, float fieldOfView)
        {
            Quaternion heading = Heading();
            Vector3 toCenter = Quaternion.Inverse(heading) * (_vehicle.TransformPoint(_center) - position);
            float yaw = Mathf.Atan2(toCenter.x, toCenter.z) * Mathf.Rad2Deg;
            float pitch = Mathf.Atan2(-toCenter.y, new Vector2(toCenter.x, toCenter.z).magnitude) * Mathf.Rad2Deg;
            return new Pose
            {
                Yaw = yaw,
                Pitch = pitch,
                Distance = toCenter.magnitude,
                Look = Quaternion.Inverse(heading * Quaternion.Euler(pitch, yaw, 0f)) * rotation,
                FieldOfView = fieldOfView
            };
        }

        private static Pose Blend(Pose a, Pose b, float t) => new Pose
        {
            Yaw = Mathf.LerpAngle(a.Yaw, b.Yaw, t),
            Pitch = Mathf.Lerp(a.Pitch, b.Pitch, t),
            Distance = Mathf.Lerp(a.Distance, b.Distance, t),
            Look = Quaternion.Slerp(a.Look, b.Look, t),
            FieldOfView = Mathf.Lerp(a.FieldOfView, b.FieldOfView, t)
        };

        // Turns with the vehicle but stays level on slopes.
        private Quaternion Heading()
        {
            Vector3 ahead = Vector3.ProjectOnPlane(_vehicle.forward, Vector3.up);
            return Quaternion.LookRotation(ahead.sqrMagnitude < 0.001f ? Vector3.forward : ahead, Vector3.up);
        }

        private float FreePart(Vector3 center, Vector3 direction, float distance)
        {
            if (distance <= 0f) return 1f;
            int mask = _manager != null ? _manager.walls.value : Physics.DefaultRaycastLayers;
            // shortcut: the nearest wall can be missed with more than 64 colliders in the way, enlarge Hits then
            int count = Physics.SphereCastNonAlloc(center, CameraRadius, direction, Hits, distance, mask, QueryTriggerInteraction.Ignore);
            float nearest = distance;
            for (int i = 0; i < count; i++)
            {
                var hit = Hits[i];
                if (hit.rigidbody != null || hit.transform.IsChildOf(_vehicle)) continue; // the vehicle, its trailer, traffic
                if (hit.distance > 0f) nearest = Mathf.Min(nearest, hit.distance);        // 0 = the centre is already inside it
            }
            return nearest / distance;
        }

        private void BackToDriver()
        {
            if (!_outside) return;
            _outside = false;
            Current = Driver;
            _vehicle = null;
            transform.localPosition = _driverPosition;
            transform.localRotation = _driverRotation;
            _camera.fieldOfView = _driverFieldOfView;
        }

        internal void Remove()
        {
            BackToDriver();
            Destroy(this);
        }
    }
}
