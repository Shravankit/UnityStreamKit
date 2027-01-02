using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using WebRTCStreamSDK.Multiplayer.Internal;

namespace WebRTCStreamSDK.Multiplayer
{
    /// <summary>
    /// Put this on the root of every prefab a player can be: a car, a person, a plane, ... Position and rotation are sent
    /// by themselves. For anything else, from any script on the prefab:
    ///   player.Set("steer", 0.5f);                  the newest value, sent 30 times a second. Only on your own object
    ///   float steer = player.GetFloat("steer");     the same value, on every player's PC
    ///   player.Send("horn");                        something that happens once, and always arrives
    ///   player.Received += (name, data) => ...;     raised on the other PCs, on this player's object
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("WebRTC Stream SDK/Multiplayer/Network Player")]
    public class NetworkPlayer : MonoBehaviour
    {
        private const int MaxValues = 32;  // limits of the server
        private const int MaxText = 200;
        private const int MaxEvent = 4000;

        [Tooltip("Scripts that read the keyboard, steering wheel, ... They run only on the PC of the player this object belongs to, and only once the game has started.")]
        [SerializeField] private Behaviour[] onlyForOwner = { };

        /// <summary>True on the PC of the player this object belongs to. Also in a scene without a MultiplayerManager.</summary>
        public bool IsMine => !_inGame || _mine;
        public int Id { get; private set; }
        public string PlayerName { get; private set; }
        /// <summary>False while this player has lost the connection. The object stays, and may come back.</summary>
        public bool IsConnected { get; private set; }
        public int Score { get; private set; }
        public int Collisions { get; private set; }

        /// <summary>This player used Send(): name and data (JSON if an object was sent).</summary>
        public event Action<string, string> Received;
        /// <summary>This player and another one touched: the other one, the point, and how fast they met in m/s.</summary>
        public event Action<NetworkPlayer, Vector3, float> Collided;
        public event Action<bool> ConnectionChanged;

        private readonly Dictionary<string, string> _values = new Dictionary<string, string>();
        private MultiplayerManager _manager;
        private bool _inGame, _mine;
        private RemoteMotion _motion; // null on the own object
        private Rigidbody _body;
        private Vector3 _lastPosition;
        private float _lastTime;

        // ------------------------------------------------------------------ your own data

        public void Set(string name, float value) => Set(name, value.ToString("G6", CultureInfo.InvariantCulture));
        public void Set(string name, bool value) => Set(name, value ? "1" : "0");

        public void Set(string name, string value)
        {
            if (!IsMine) { Debug.LogWarning($"[Multiplayer] '{name}' was not set: this object belongs to {PlayerName}.", this); return; }
            value = value ?? "";
            if (string.IsNullOrEmpty(name) || name.Length > MaxText || value.Length > MaxText)
            {
                Debug.LogError($"[Multiplayer] '{name}' was not set: the name and the value can have {MaxText} characters. Use Send() for more.", this);
                return;
            }
            if (_values.Count >= MaxValues && !_values.ContainsKey(name))
            {
                Debug.LogError($"[Multiplayer] '{name}' was not set: an object can have {MaxValues} values.", this);
                return;
            }
            _values[name] = value;
        }

        public string GetString(string name, string otherwise = "") => _values.TryGetValue(name, out var v) ? v : otherwise;
        public bool GetBool(string name) => GetString(name) == "1";
        public float GetFloat(string name, float otherwise = 0f) =>
            float.TryParse(GetString(name), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : otherwise;

        /// <summary>
        /// Tell the other players about something that happens once. `data` is text or a [Serializable] object.
        /// Returns false if nothing was sent, because there is no connection.
        /// </summary>
        public bool Send(string name, object data = null)
        {
            if (!IsMine) { Debug.LogWarning($"[Multiplayer] '{name}' was not sent: this object belongs to {PlayerName}.", this); return false; }
            string text = data == null ? "" : data as string ?? JsonUtility.ToJson(data);
            if (string.IsNullOrEmpty(name) || name.Length > MaxText || text.Length > MaxEvent)
            {
                Debug.LogError($"[Multiplayer] '{name}' was not sent: the data can have {MaxEvent} characters.", this);
                return false;
            }
            return _manager != null && _manager.SendEvent(name, text);
        }

        // ------------------------------------------------------------------ used by MultiplayerManager

        // Called before Awake() of the object's scripts.
        internal void Init(MultiplayerManager manager, int id, string playerName, bool mine)
        {
            _manager = manager;
            Id = id;
            PlayerName = playerName;
            _inGame = true;
            _mine = mine;
            IsConnected = true;
            _body = GetComponent<Rigidbody>();
            AllowInput(false);
            if (mine) return;

            _motion = new RemoteMotion();
            foreach (var body in GetComponentsInChildren<Rigidbody>(true)) body.isKinematic = true; // moved by what arrives
            if (_body != null) _body.interpolation = RigidbodyInterpolation.Interpolate;
            foreach (var cam in GetComponentsInChildren<Camera>(true)) cam.enabled = false;
            foreach (var ears in GetComponentsInChildren<AudioListener>(true)) ears.enabled = false;
        }

        internal void AllowInput(bool allowed)
        {
            foreach (var script in onlyForOwner)
                if (script != null) script.enabled = allowed && IsMine;
        }

        // Puts the object somewhere else, with everything that hangs on it.
        internal void Place(Vector3 position, Quaternion rotation)
        {
            transform.SetPositionAndRotation(position, rotation);
            foreach (var body in GetComponentsInChildren<Rigidbody>())
            {
                if (body.isKinematic) continue;
#if UNITY_6000_0_OR_NEWER
                body.linearVelocity = Vector3.zero;
#else
                body.velocity = Vector3.zero;
#endif
                body.angularVelocity = Vector3.zero;
            }
            Physics.SyncTransforms();
        }

        internal void SetConnected(bool connected)
        {
            if (IsConnected == connected) return;
            IsConnected = connected;
            ConnectionChanged?.Invoke(connected);
        }

        internal void OnReceived(string name, string data) => Received?.Invoke(name, data);
        internal void OnCollided(NetworkPlayer other, Vector3 point, float speed) => Collided?.Invoke(other, point, speed);

        internal void Fill(MoveMsg move)
        {
            var position = transform.position;
            float now = Time.time;
            Vector3 velocity = Vector3.zero;
            if (_body != null && !_body.isKinematic)
#if UNITY_6000_0_OR_NEWER
                velocity = _body.linearVelocity;
#else
                velocity = _body.velocity;
#endif
            else if (now > _lastTime) velocity = (position - _lastPosition) / (now - _lastTime);
            _lastPosition = position;
            _lastTime = now;

            var r = transform.rotation;
            move.p = Floats(position);
            move.r = new[] { r.x, r.y, r.z, r.w };
            move.v = Floats(velocity);
            move.s = new string[_values.Count * 2];
            int i = 0;
            foreach (var value in _values)
            {
                move.s[i++] = value.Key;
                move.s[i++] = value.Value;
            }
        }

        internal void Apply(SnapPlayer snap)
        {
            Score = snap.score;
            Collisions = snap.collisions;
            if (IsMine) return;

            _motion.Add(Time.timeAsDouble, snap.ts, Vector(snap.p, 0), Rotation(snap.r, 0), Vector(snap.v, 0));
            if (snap.s == null) return;
            for (int i = 0; i + 1 < snap.s.Length; i += 2) _values[snap.s[i]] = snap.s[i + 1];
        }

        // A Rigidbody is moved by physics, so it pushes what it hits.
        private void FixedUpdate()
        {
            if (_body == null || _motion == null || !_motion.HasData) return;
            _motion.Evaluate(Time.timeAsDouble, out var position, out var rotation);
            if ((position - _body.position).sqrMagnitude > 100f) // it was put somewhere else
            {
                _body.position = position;
                _body.rotation = rotation;
                return;
            }
            _body.MovePosition(position);
            _body.MoveRotation(rotation);
        }

        private void Update()
        {
            if (_body != null || _motion == null || !_motion.HasData) return;
            _motion.Evaluate(Time.timeAsDouble, out var position, out var rotation);
            transform.SetPositionAndRotation(position, rotation);
        }

        /// <summary>Centre and half size of everything visible, along the object's own axes.</summary>
        internal float[] Box()
        {
            bool any = false;
            var box = new Bounds();
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (!(r is MeshRenderer || r is SkinnedMeshRenderer)) continue; // not smoke, trails, ...
                var local = r.localBounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = local.center + Vector3.Scale(local.extents,
                        new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    // In metres, whatever the scale of the root is.
                    corner = Quaternion.Inverse(transform.rotation) * (r.transform.TransformPoint(corner) - transform.position);
                    if (any) box.Encapsulate(corner);
                    else box = new Bounds(corner, Vector3.zero);
                    any = true;
                }
            }
            if (!any) box = new Bounds(Vector3.up, new Vector3(1f, 2f, 1f));
            return new[] { box.center.x, box.center.y, box.center.z, box.extents.x, box.extents.y, box.extents.z };
        }

        internal static Vector3 Vector(float[] a, int from) => new Vector3(a[from], a[from + 1], a[from + 2]);
        internal static Quaternion Rotation(float[] a, int from) =>
            new Quaternion(a[from], a[from + 1], a[from + 2], a[from + 3]).normalized;
        internal static float[] Floats(Vector3 v) => new[] { v.x, v.y, v.z };
    }
}
