using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using WebRTCStreamSDK.Multiplayer.Internal;

namespace WebRTCStreamSDK.Multiplayer
{
    /// <summary>
    /// Runs a scene that several players are in together. Put one in the scene, or make it a prefab and set it on the
    /// SceneLauncher, which then adds it only when the instructor starts a multiplayer session. It joins the session the server sent with the scene,
    /// creates the players' objects, and lets everyone play once the server says that all players are here.
    /// Without a session (the scene was started for one player) it starts at once.
    /// The player's own object is the Main Object, which is already in the scene: alone it stays where it is, in a session
    /// it is put on its spawn point. It is replaced if the server chooses another object, and created if there is none.
    /// </summary>
    [DefaultExecutionOrder(-1000)] // locks the main object before its scripts start
    [AddComponentMenu("WebRTC Stream SDK/Multiplayer/Multiplayer Manager")]
    public class MultiplayerManager : MonoBehaviour
    {
        [Serializable]
        public class PlayerObject
        {
            [Tooltip("The name the server uses to choose this object.")]
            public string name;
            public NetworkPlayer prefab;
        }

        private const float SendSeconds = 1f / 30f;
        private const float BeatSeconds = 1f;

        [Tooltip("Optional. This player's own object, already in the scene. Used unless the server chooses another one. Leave it empty in a prefab: the Network Player in the scene is found.")]
        [SerializeField] private NetworkPlayer mainObject;
        [Tooltip("Prefab for a player for whom the server chooses no object. With a Main Object: how the other players see it.")]
        [SerializeField] private NetworkPlayer defaultObject;
        [Tooltip("What the server can choose for a player.")]
        [SerializeField] private PlayerObject[] objects = { };
        [Tooltip("Where players start. The server chooses by number, the first one is 1, or takes a random free one. Have at least one for each player. Leave it empty in a prefab: the objects with a Spawn Point are found.")]
        [SerializeField] private Transform[] spawnPoints = { };
        [Tooltip("Optional. Points along the road or track, in order. With them the website shows everyone's progress.")]
        [SerializeField] private Transform[] route = { };

        public static MultiplayerManager Current { get; private set; }

        public MultiplayerState State { get; private set; } = MultiplayerState.Connecting;
        /// <summary>True once everyone is here. Stays true while the connection is lost.</summary>
        public bool HasStarted { get; private set; }
        public NetworkPlayer LocalPlayer { get; private set; }
        /// <summary>Everyone in the scene, this player included.</summary>
        public IReadOnlyCollection<NetworkPlayer> Players => _players.Values;
        /// <summary>Names of the players who are not in the scene yet.</summary>
        public IReadOnlyList<string> WaitingFor { get; private set; } = new string[0];
        /// <summary>To the server and back, in milliseconds.</summary>
        public float Ping { get; private set; }

        public event Action<MultiplayerState> StateChanged;
        /// <summary>Everyone is here: the game begins.</summary>
        public event Action GameStarted;
        public event Action<NetworkPlayer> PlayerJoined;
        /// <summary>Raised just before the object is destroyed. Not for a lost connection, see NetworkPlayer.ConnectionChanged.</summary>
        public event Action<NetworkPlayer> PlayerLeft;
        /// <summary>Two players touched: both, the point, and how fast they met in m/s. Everyone gets the same numbers.</summary>
        public event Action<NetworkPlayer, NetworkPlayer, Vector3, float> PlayersCollided;

        private readonly Dictionary<int, NetworkPlayer> _players = new Dictionary<int, NetworkPlayer>();
        private MultiplayerSession _session;
        private MultiplayerClient _client;
        private bool _inGame; // the server knows that our object is here
        private float _sendIn, _beatIn;
        private int _worldVersion;
        private string _weather, _timeOfDay, _wind, _obstacles; // last ones passed on

        private void Awake()
        {
            Current = this;
            if (gameObject.scene.isLoaded) FindInScene(); // added to the scene later: a prefab cannot refer to its objects
            if (mainObject != null) mainObject.AllowInput(false);
        }

        private void FindInScene()
        {
            var points = new List<Transform>();
            foreach (var root in gameObject.scene.GetRootGameObjects()) // in the order of the Hierarchy
            {
                if (mainObject == null) mainObject = root.GetComponentInChildren<NetworkPlayer>();
                foreach (var point in root.GetComponentsInChildren<SpawnPoint>()) points.Add(point.transform);
            }
            if (spawnPoints.Length == 0) spawnPoints = points.ToArray();
        }

        private void Start()
        {
            var sdk = StreamSDK.Instance;
            _session = sdk != null ? sdk.Session : null;
            if (_session == null)
            {
                string playerName = sdk != null ? sdk.PlayerName : "Player";
                int point = spawnPoints.Length > 0 ? UnityEngine.Random.Range(1, spawnPoints.Length + 1) : 0;
                LocalPlayer = mainObject != null
                    ? AddMain(0, playerName) // stays where it is
                    : Spawn(0, playerName, "", point, null, true);
                SetState(MultiplayerState.Single);
                Begin();
                return;
            }
            _client = new MultiplayerClient(new Uri(sdk.HttpBaseUrl).Host, _session.port);
        }

        private void OnDestroy()
        {
            if (Current == this) Current = null;
            if (_client == null) return;
            _client.SendReliable("{\"t\":\"bye\"}");
            _client.Dispose();
        }

        private void Update()
        {
            while (_client != null && _client.TryReceive(out string json))
            {
                // One broken message, or an error in a game script, must not stop the others.
                try { Handle(json); }
                catch (Exception e) { Debug.LogException(e, this); }
            }
        }

        // After the game's scripts have moved the object.
        private void LateUpdate()
        {
            if (_client == null) return;
            _beatIn -= Time.unscaledDeltaTime;
            if (_beatIn <= 0f)
            {
                _beatIn = BeatSeconds;
                _client.SendReliable("{\"t\":\"beat\"}");
            }

            _sendIn -= Time.unscaledDeltaTime;
            if (_sendIn > 0f || !_inGame || LocalPlayer == null) return;
            _sendIn = Mathf.Max(0f, _sendIn + SendSeconds);
            var move = new MoveMsg { k = _session.key, ts = Time.unscaledTimeAsDouble, w = _worldVersion, ping = Ping };
            LocalPlayer.Fill(move);
            _client.SendFast(JsonUtility.ToJson(move));
        }

        internal bool SendEvent(string name, string text) =>
            _inGame && _client.SendReliable(JsonUtility.ToJson(new EventMsg { n = name, v = text }));

        // ------------------------------------------------------------------ messages

        private void Handle(string json)
        {
            switch (JsonUtility.FromJson<AnyMsg>(json)?.t)
            {
                case MultiplayerClient.Connected:
                    _client.SendReliable(JsonUtility.ToJson(new JoinMsg { k = _session.key, spawns = spawnPoints.Length }));
                    break;
                case MultiplayerClient.Lost:
                    _inGame = false;
                    SetState(MultiplayerState.Reconnecting);
                    break;
                case "joined": OnJoined(JsonUtility.FromJson<JoinedMsg>(json)); break;
                case "game": OnGame(JsonUtility.FromJson<GameMsg>(json)); break;
                case "snap": OnSnap(JsonUtility.FromJson<SnapMsg>(json)); break;
                case "world": OnWorld(JsonUtility.FromJson<WorldMsg>(json)); break;
                case "event":
                    var e = JsonUtility.FromJson<EventMsg>(json);
                    if (_players.TryGetValue(e.id, out var sender)) sender.OnReceived(e.n, e.v);
                    break;
                case "hit": OnHit(JsonUtility.FromJson<HitMsg>(json)); break;
                case "denied":
                    Debug.LogWarning("[Multiplayer] The session has ended, or the server was restarted.");
                    _client.Dispose();
                    _client = null;
                    _inGame = false;
                    SetState(MultiplayerState.Ended);
                    break;
            }
        }

        private void OnJoined(JoinedMsg m)
        {
            if (LocalPlayer == null)
                LocalPlayer = Spawn(m.id, _session.name, m.@object, m.spawn, m.pose, true);
            if (LocalPlayer == null) return; // no prefab, already reported

            var points = new float[route.Length * 3];
            for (int i = 0; i < route.Length; i++) NetworkPlayer.Floats(route[i].position).CopyTo(points, i * 3);
            _client.SendReliable(JsonUtility.ToJson(new ReadyMsg { box = LocalPlayer.Box(), route = points }));
            _inGame = true;
            SetState(HasStarted ? MultiplayerState.Playing : MultiplayerState.Waiting);
        }

        private void OnGame(GameMsg m)
        {
            WaitingFor = m.waiting;
            foreach (var info in m.players)
            {
                if (!_players.TryGetValue(info.id, out var player))
                    player = Spawn(info.id, info.name, info.@object, info.spawn, null, false);
                if (player != null) player.SetConnected(info.connected);
            }
            foreach (var player in new List<NetworkPlayer>(_players.Values))
            {
                if (player.IsMine || Array.Exists(m.players, p => p.id == player.Id)) continue;
                _players.Remove(player.Id);
                PlayerLeft?.Invoke(player);
                Destroy(player.gameObject);
            }
            if (!m.started || !_inGame) return;
            SetState(MultiplayerState.Playing);
            Begin();
        }

        private void OnSnap(SnapMsg m)
        {
            Ping = Mathf.Max(0f, (float)((Time.unscaledTimeAsDouble - m.e) * 1000 - m.h));
            foreach (var p in m.d)
                if (_players.TryGetValue(p.id, out var player)) player.Apply(p);
        }

        private void OnHit(HitMsg m)
        {
            if (!_players.TryGetValue(m.a, out var a) || !_players.TryGetValue(m.b, out var b)) return;
            var point = NetworkPlayer.Vector(m.p, 0);
            a.OnCollided(b, point, m.speed);
            b.OnCollided(a, point, m.speed);
            PlayersCollided?.Invoke(a, b, point, m.speed);
        }

        // The instructor's controls arrive under the same names as in a scene for one player, so the same scripts work.
        private void OnWorld(WorldMsg m)
        {
            _worldVersion = m.v;
            PassOn("weather", JsonUtility.ToJson(m.weather), ref _weather);
            PassOn("timeOfDay", m.timeOfDay.ToString(CultureInfo.InvariantCulture), ref _timeOfDay);
            PassOn("wind", m.wind.ToString(CultureInfo.InvariantCulture), ref _wind);
            PassOn("obstacles", JsonUtility.ToJson(new ObstacleList { visible = m.visible, obstacles = m.obstacles }), ref _obstacles);
        }

        private static void PassOn(string name, string text, ref string last)
        {
            if (text == last) return;
            last = text;
            Remote.Dispatch(name, text);
        }

        // ------------------------------------------------------------------ players

        private NetworkPlayer Spawn(int id, string playerName, string objectName, int spawn, float[] pose, bool mine)
        {
            var prefab = FindPrefab(objectName);
            bool useMain = mine && mainObject != null && (string.IsNullOrEmpty(objectName) || prefab == null || prefab == defaultObject);
            if (prefab == null && !useMain)
            {
                Debug.LogError("[Multiplayer] The MultiplayerManager has no Default Object.", this);
                return null;
            }

            Vector3 position = transform.position;
            Quaternion rotation = transform.rotation;
            if (pose != null && pose.Length == 7) // where this player left off
            {
                position = NetworkPlayer.Vector(pose, 0);
                rotation = NetworkPlayer.Rotation(pose, 3);
            }
            else if (spawnPoints.Length > 0)
            {
                var point = spawnPoints[spawn > 0 ? (spawn - 1) % spawnPoints.Length : id % spawnPoints.Length];
                position = point.position;
                rotation = point.rotation;
                if (spawn == 0) Debug.LogWarning($"[Multiplayer] No free spawn point for {playerName}. Add more to the MultiplayerManager.", this);
            }
            else if (mine) Debug.LogWarning("[Multiplayer] The MultiplayerManager has no spawn points.", this);

            if (useMain)
            {
                mainObject.Place(position, rotation);
                return AddMain(id, playerName);
            }
            // At once, so nothing finds its camera any more this frame.
            if (mine && mainObject != null) DestroyImmediate(mainObject.gameObject);

            // Created inside an inactive object, so it is set up before its scripts awake.
            var nursery = new GameObject("New Player");
            nursery.SetActive(false);
            var player = Instantiate(prefab, position, rotation, nursery.transform);
            player.name = $"{playerName} ({prefab.name})";
            player.Init(this, id, playerName, mine);
            player.transform.SetParent(null, true);
            Destroy(nursery);
            return Register(player);
        }

        private NetworkPlayer AddMain(int id, string playerName)
        {
            mainObject.Init(this, id, playerName, true);
            return Register(mainObject);
        }

        private NetworkPlayer Register(NetworkPlayer player)
        {
            player.AllowInput(HasStarted);
            _players[player.Id] = player;
            PlayerJoined?.Invoke(player);
            return player;
        }

        private NetworkPlayer FindPrefab(string objectName)
        {
            if (!string.IsNullOrEmpty(objectName))
            {
                var found = Array.Find(objects, o => string.Equals(o.name?.Trim(), objectName.Trim(), StringComparison.OrdinalIgnoreCase));
                if (found != null && found.prefab != null) return found.prefab;
                Debug.LogWarning($"[Multiplayer] The server chose '{objectName}', which is not in the Objects list. Using the default.", this);
            }
            return defaultObject;
        }

        private void Begin()
        {
            if (HasStarted) return;
            HasStarted = true;
            if (LocalPlayer != null) LocalPlayer.AllowInput(true);
            GameStarted?.Invoke();
        }

        private void SetState(MultiplayerState state)
        {
            if (State == state) return;
            State = state;
            StateChanged?.Invoke(state);
        }
    }
}
