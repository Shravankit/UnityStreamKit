using System;
using System.Collections.Generic;
using UnityEngine;
using WebRTCStreamSDK;

namespace WebRTCStream
{
    /// <summary>
    /// Website sends: name "obstacle", data { "kind": "man", "distance": 20 }
    /// Unity answers: name "obstacleAdded", data { "kind": "man", "added": true }
    /// To support a new obstacle, add a row to the list in the Inspector.
    /// </summary>
    [AddComponentMenu("WebRTC Stream SDK/Samples/Obstacle Example")]
    public class ObstacleExample : MonoBehaviour
    {
        [Serializable]
        public class ObstacleData
        {
            public string kind;
            public float distance;
        }

        [Serializable]
        public class ObstacleAdded
        {
            public string kind;
            public bool added;
        }

        [Serializable]
        public class Entry
        {
            public string kind;
            public GameObject prefab;
        }

        [SerializeField] private List<Entry> obstacles = new List<Entry>();
        [Tooltip("Obstacles appear in front of this, e.g. the car. Empty = this object.")]
        [SerializeField] private Transform car;

        private void OnEnable() => Remote.On<ObstacleData>("obstacle", OnObstacle);
        private void OnDisable() => Remote.Off<ObstacleData>("obstacle", OnObstacle);

        private void OnObstacle(ObstacleData data)
        {
            bool added = Spawn(data.kind, data.distance);
            Remote.Send("obstacleAdded", new ObstacleAdded { kind = data.kind, added = added });
        }

        public bool Spawn(string kind, float distance)
        {
            var entry = obstacles.Find(o => o.kind == kind);
            if (entry == null || entry.prefab == null)
            {
                Debug.LogWarning($"[ObstacleExample] No prefab for '{kind}'. Add it to the Obstacles list.");
                return false;
            }

            var from = car != null ? car : transform;
            Instantiate(entry.prefab, from.position + from.forward * distance, from.rotation);
            return true;
        }
    }
}
