using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using WebRTCStreamPackage.Runtime;
using WebRTCStreamSDK;

namespace WebRTCStream
{
    [Serializable]
    public class ControlEvent : UnityEvent<string> { } // invoked with command.value

    /// <summary>
    /// Domain-agnostic receiver for StreamSDK.OnControlReceived. Other scripts register interest in a
    /// target string and get called back with that command's value:
    ///   receiver.RegisterHandler("throttleOverride", value => { ... });
    /// or wire a target name to a UnityEvent under "Inspector Bound Targets".
    /// Leave streamSDK empty to use StreamSDK.Instance (works across scene loads).
    /// Unhandled targets are logged so typos are noticed.
    /// </summary>
    [AddComponentMenu("WebRTC Stream SDK/Samples/Generic Control Receiver")]
    public class GenericControlReceiver : MonoBehaviour
    {
        [Serializable]
        private class InspectorBinding
        {
            public string target;
            public ControlEvent onReceived;
        }

        [SerializeField] private StreamSDK streamSDK;

        [Tooltip("Optional: wire specific target names to UnityEvents here, the same way you'd wire a Button.onClick. Fires alongside any code-registered handlers for the same target.")]
        [SerializeField] private List<InspectorBinding> inspectorBoundTargets = new List<InspectorBinding>();

        /// <summary>Fires for every command received, regardless of target — useful for logging/debugging.</summary>
        public event Action<ControlCommand> OnAnyCommand;

        private readonly Dictionary<string, Action<string>> _handlers = new Dictionary<string, Action<string>>();
        private bool _bound;

        private void OnEnable() => TryBind();

        private void Start()
        {
            if (!_bound) TryBind(); // the SDK may have been created after our OnEnable
        }

        private void OnDisable()
        {
            if (streamSDK != null && _bound) streamSDK.OnControlReceived -= HandleCommand;
            _bound = false;
        }

        private void TryBind()
        {
            if (streamSDK == null) streamSDK = StreamSDK.Instance;
            if (streamSDK == null || _bound) return;
            streamSDK.OnControlReceived += HandleCommand;
            _bound = true;
        }

        /// <summary>Bind to a StreamSDK from code instead of the inspector.</summary>
        public void Bind(StreamSDK sdk)
        {
            if (streamSDK != null && _bound) streamSDK.OnControlReceived -= HandleCommand;
            _bound = false;
            streamSDK = sdk;
            if (enabled) TryBind();
        }

        /// <summary>Register a callback for a specific command target. Several handlers per target are allowed.</summary>
        public void RegisterHandler(string target, Action<string> handler)
        {
            if (_handlers.TryGetValue(target, out var existing))
                _handlers[target] = existing + handler;
            else
                _handlers[target] = handler;
        }

        /// <summary>Remove a previously registered callback for a target.</summary>
        public void UnregisterHandler(string target, Action<string> handler)
        {
            if (!_handlers.TryGetValue(target, out var existing)) return;
            existing -= handler;
            if (existing == null) _handlers.Remove(target);
            else _handlers[target] = existing;
        }

        private void HandleCommand(ControlCommand command)
        {
            OnAnyCommand?.Invoke(command);

            bool handled = false;

            if (_handlers.TryGetValue(command.target, out var handler))
            {
                handler.Invoke(command.value);
                handled = true;
            }

            for (int i = 0; i < inspectorBoundTargets.Count; i++)
            {
                var binding = inspectorBoundTargets[i];
                if (binding.target == command.target)
                {
                    binding.onReceived?.Invoke(command.value);
                    handled = true;
                }
            }

            if (!handled)
                Debug.LogWarning($"[GenericControlReceiver] No handler registered for target '{command.target}' (value: '{command.value}').");
        }
    }
}