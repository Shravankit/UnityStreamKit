using UnityEngine;
using WebRTCStreamSDK;

namespace WebRTCStream
{
    public class Rotate : MonoBehaviour
    {
        [SerializeField] private Transform target;

        [Tooltip("The name the website sends, with the degrees as plain text, e.g. 45.")]
        [SerializeField] private string controlTarget = "rotate";

        private void Awake()
        {
            if (target == null) target = transform;
        }

        private void OnEnable() => Remote.On<string>(controlTarget, HandleRotateCommand);
        private void OnDisable() => Remote.Off<string>(controlTarget, HandleRotateCommand);

        /// <summary>Rotate by val degrees around Y. Safe to call directly from code too.</summary>
        public void RotateObject(int val)
        {
            target.Rotate(0, val, 0);
        }

        private void HandleRotateCommand(string value)
        {
            if (int.TryParse(value, out int val))
                RotateObject(val);
            else
                Debug.LogWarning($"[Rotate] Received non-integer rotate value: '{value}'");
        }
    }
}
