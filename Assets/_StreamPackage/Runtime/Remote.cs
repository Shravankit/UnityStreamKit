using System;
using System.Collections.Generic;
using UnityEngine;

namespace WebRTCStreamSDK
{
    /// <summary>
    /// Exchange any data with the website while a scene is streaming. You choose the names and the data:
    ///   [Serializable] class WeatherData { public string type; public float intensity; }
    ///   void OnEnable()  => Remote.On&lt;WeatherData&gt;("weather", OnWeather);
    ///   void OnDisable() => Remote.Off&lt;WeatherData&gt;("weather", OnWeather);
    ///   Remote.Send("hit", new HitData { kind = "man", speed = 42 });
    /// The name and the field names must be spelled the same on the website.
    /// Use string as the type to get the text exactly as it was sent.
    /// </summary>
    public static class Remote
    {
        private class Listener
        {
            public Delegate Handler;
            public Action<string> Call;
        }

        private static readonly Dictionary<string, List<Listener>> _listeners = new Dictionary<string, List<Listener>>();

        /// <summary>Call this method whenever the website sends something with this name.</summary>
        public static void On<T>(string name, Action<T> handler) where T : class
        {
            if (!_listeners.TryGetValue(name, out var list)) _listeners[name] = list = new List<Listener>();
            list.Add(new Listener { Handler = handler, Call = text => Receive(name, text, handler) });
        }

        /// <summary>Stop calling this method. Use it in OnDisable().</summary>
        public static void Off<T>(string name, Action<T> handler) where T : class
        {
            if (!_listeners.TryGetValue(name, out var list)) return;
            list.RemoveAll(l => l.Handler.Equals(handler));
            if (list.Count == 0) _listeners.Remove(name);
        }

        /// <summary>Send data to the website. Returns false if no website is connected right now (nothing is sent).</summary>
        public static bool Send(string name, object data = null)
        {
            var sdk = StreamSDK.Instance;
            if (sdk == null || !sdk.CanSendData) return false;
            sdk.SendControl(name, data == null ? "" : data as string ?? JsonUtility.ToJson(data));
            return true;
        }

        internal static bool HasListener(string name) => _listeners.ContainsKey(name);

        /// <summary>Returns false if nobody listens to this name.</summary>
        internal static bool Dispatch(string name, string text)
        {
            if (string.IsNullOrEmpty(name) || !_listeners.TryGetValue(name, out var list)) return false;
            foreach (var listener in list.ToArray()) // a copy: handlers may call On/Off
            {
                // One broken handler must not stop the others.
                try { listener.Call(text); }
                catch (Exception e) { Debug.LogException(e); }
            }
            return true;
        }

        private static void Receive<T>(string name, string text, Action<T> handler) where T : class
        {
            T data = null;
            string problem = "the data is empty";
            if (typeof(T) == typeof(string)) data = (T)(object)(text ?? "");
            else
            {
                try { data = JsonUtility.FromJson<T>(text); }
                catch (ArgumentException e) { problem = e.Message; }
            }

            if (data != null) handler(data);
            else Debug.LogWarning($"[Remote] Ignored '{name}': {problem} (received: '{text}')");
        }

        // Needed when "Enter Play Mode" runs without a domain reload.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => _listeners.Clear();
    }
}
