using System;

namespace WebRTCStreamSDK.Multiplayer.Internal
{
    // See PROTOCOL.md. The field names are those on the wire.
    [Serializable] internal class AnyMsg { public string t; }

    // To the server
    [Serializable] internal class JoinMsg { public string t = "join"; public string k; public int spawns; }
    [Serializable] internal class ReadyMsg { public string t = "ready"; public float[] box; public float[] route; public float start; }

    [Serializable]
    internal class MoveMsg
    {
        public string t = "move";
        public string k;
        public double ts;
        public float[] p, r, v;
        public int w;
        public float ping;
        public string[] s;
    }

    // From the server
    [Serializable] internal class JoinedMsg { public int id; public string @object; public int spawn; public float[] pose; }
    [Serializable] internal class PlayerInfo { public int id; public string name; public string @object; public int spawn; public bool connected; }
    [Serializable] internal class GameMsg { public bool started; public string[] waiting; public PlayerInfo[] players; }
    [Serializable] internal class HitMsg { public int a, b; public float[] p; public float speed; }

    // Both ways
    [Serializable] internal class EventMsg { public string t = "event"; public int id; public string n; public string v; }

    [Serializable]
    internal class SnapPlayer
    {
        public int id;
        public double ts;
        public float[] p, r, v;
        public int score, collisions;
        public float progress;
        public string[] s;
    }

    [Serializable] internal class SnapMsg { public SnapPlayer[] d; public double e; public double h; }

    [Serializable] internal class Weather { public string type; public float intensity; }
    [Serializable] internal class Obstacle { public int id; public string kind; public float[] p; public float yaw; }

    [Serializable]
    internal class WorldMsg
    {
        public int v;
        public Weather weather;
        public float timeOfDay;
        public float wind;
        public bool visible;
        public Obstacle[] obstacles;
    }

    [Serializable] internal class ObstacleList { public bool visible; public Obstacle[] obstacles; }
}
