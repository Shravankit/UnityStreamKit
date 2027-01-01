using System;
using System.Collections.Generic;
using UnityEngine;
using WebRTCStreamPackage.Runtime;
using WebRTCStreamSDK;

namespace WebRTCStream
{
    /// <summary>
    /// Domain-agnostic telemetry source. Any script can push values to the dashboard:
    ///   1. Add this component to a GameObject.
    ///   2. Leave streamSDK empty to use StreamSDK.Instance (needed when the SDK lives in another scene),
    ///      or assign it in the inspector / call Bind(sdk).
    ///   3. GetComponent&lt;GenericTelemetryProvider&gt;().SetField(...) or SetFieldSource(...)
    /// </summary>
    [AddComponentMenu("WebRTC Stream SDK/Samples/Generic Telemetry Provider")]
    public class GenericTelemetryProvider : MonoBehaviour, IStreamTelemetryProvider
    {
        [SerializeField] private StreamSDK streamSDK;

        // Static values set via SetField().
        private readonly Dictionary<string, string> _fields = new Dictionary<string, string>();

        // Live values re-evaluated every telemetry tick.
        private readonly Dictionary<string, Func<string>> _fieldSources = new Dictionary<string, Func<string>>();

        private bool _registered;

        private void OnEnable() => TryBind();

        private void Start()
        {
            if (!_registered) TryBind(); // the SDK may have been created after our OnEnable
        }

        private void OnDisable()
        {
            if (streamSDK != null && _registered) streamSDK.UnregisterTelemetryProvider(this);
            _registered = false;
        }

        private void TryBind()
        {
            if (streamSDK == null) streamSDK = StreamSDK.Instance;
            if (streamSDK == null || _registered) return;
            streamSDK.RegisterTelemetryProvider(this);
            _registered = true;
        }

        /// <summary>Bind to a StreamSDK from code instead of the inspector.</summary>
        public void Bind(StreamSDK sdk)
        {
            if (streamSDK != null && _registered) streamSDK.UnregisterTelemetryProvider(this);
            _registered = false;
            streamSDK = sdk;
            if (enabled) TryBind();
        }

        /// <summary>Set/overwrite a static value. Call this whenever the value changes.</summary>
        public void SetField(string name, string value) => _fields[name] = value;

        /// <summary>Stop reporting a static field.</summary>
        public void RemoveField(string name) => _fields.Remove(name);

        /// <summary>
        /// Register a live getter for a field — called every telemetry tick so
        /// the reported value is always current.
        /// </summary>
        public void SetFieldSource(string name, Func<string> getter) => _fieldSources[name] = getter;

        /// <summary>Stop reporting a live field.</summary>
        public void RemoveFieldSource(string name) => _fieldSources.Remove(name);

        /// <summary>Clear everything (static and live) — e.g. on scene reset.</summary>
        public void ClearAll()
        {
            _fields.Clear();
            _fieldSources.Clear();
        }

        public IEnumerable<TelemetryField> GetTelemetryFields()
        {
            foreach (var kvp in _fields)
                yield return new TelemetryField(kvp.Key, kvp.Value);

            foreach (var kvp in _fieldSources)
            {
                string value;
                try { value = kvp.Value(); }
                catch (Exception e)
                {
                    Debug.LogWarning($"[GenericTelemetryProvider] Getter for '{kvp.Key}' threw: {e.Message}");
                    continue;
                }
                yield return new TelemetryField(kvp.Key, value);
            }
        }
    }
}