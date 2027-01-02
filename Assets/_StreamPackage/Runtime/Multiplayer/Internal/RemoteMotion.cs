using System.Collections.Generic;
using UnityEngine;

namespace WebRTCStreamSDK.Multiplayer.Internal
{
    /// <summary>
    /// Where another player's object is now, from the positions that arrived. It is shown slightly in the past, so there is
    /// normally a next position to move towards. When none arrives, the last speed and turn are continued for a moment and
    /// then slow down to a stop. When the signal is back the object glides to its real place.
    /// </summary>
    internal sealed class RemoteMotion
    {
        private const double Delay = 0.1;
        private const float FullSpeedSeconds = 0.25f; // then the predicted movement slows down
        private const float SlowDownSeconds = 0.75f;
        private const float CorrectionSeconds = 0.15f;
        private const float TeleportMetres = 10f;
        private const double RestartSeconds = 2;      // the sender's clock jumped: its game was restarted

        private struct Sample
        {
            public double Time;
            public Vector3 Position, Velocity;
            public Quaternion Rotation;
        }

        private readonly List<Sample> _samples = new List<Sample>(); // in the sender's time, oldest first
        private double _clock; // our time minus the sender's, for the fastest packets
        private double _clockAt;
        private Vector3 _turn; // degrees per second around each axis, at the newest sample
        private Vector3 _offPosition; // what is still to be corrected
        private Quaternion _offRotation = Quaternion.identity;
        private double _offAt;

        public bool HasData => _samples.Count > 0;

        public void Add(double now, double time, Vector3 position, Quaternion rotation, Vector3 velocity)
        {
            // The server repeats the last position of a player it hears nothing from.
            if (HasData && time == _samples[_samples.Count - 1].Time) return;
            double clock = now - time;
            if (HasData && System.Math.Abs(clock - _clock) > RestartSeconds) _samples.Clear();
            if (HasData && time <= _samples[_samples.Count - 1].Time) return; // late

            bool shown = HasData;
            Vector3 oldPosition = default;
            Quaternion oldRotation = Quaternion.identity;
            if (shown) Evaluate(now, out oldPosition, out oldRotation);

            // The fastest packet tells the real difference. It may creep up, because two PCs' clocks are never equally fast.
            _clock = shown ? System.Math.Min(clock, _clock + (now - _clockAt) * 0.001) : clock;
            _clockAt = now;

            if (shown)
            {
                var last = _samples[_samples.Count - 1];
                (rotation * Quaternion.Inverse(last.Rotation)).ToAngleAxis(out float angle, out Vector3 axis);
                if (angle > 180f) angle -= 360f;
                float seconds = (float)(time - last.Time);
                _turn = Mathf.Abs(angle) < 0.01f || seconds > 0.5f ? Vector3.zero : axis * (angle / seconds);
            }
            _samples.Add(new Sample { Time = time, Position = position, Rotation = rotation, Velocity = velocity });

            _offPosition = Vector3.zero;
            _offRotation = Quaternion.identity;
            if (!shown) return;
            Evaluate(now, out var newPosition, out var newRotation);
            if ((oldPosition - newPosition).sqrMagnitude > TeleportMetres * TeleportMetres) return;
            _offPosition = oldPosition - newPosition;
            _offRotation = oldRotation * Quaternion.Inverse(newRotation);
            _offAt = now;
        }

        public void Evaluate(double now, out Vector3 position, out Quaternion rotation)
        {
            double time = now - _clock - Delay;
            while (_samples.Count > 2 && _samples[1].Time <= time) _samples.RemoveAt(0);

            int next = 0;
            while (next < _samples.Count && _samples[next].Time <= time) next++;
            if (next == 0)
            {
                position = _samples[0].Position;
                rotation = _samples[0].Rotation;
            }
            else if (next < _samples.Count) Between(_samples[next - 1], _samples[next], time, out position, out rotation);
            else Predict(_samples[next - 1], (float)(time - _samples[next - 1].Time), out position, out rotation);

            float left = Mathf.Exp(-(float)(now - _offAt) / CorrectionSeconds);
            position += _offPosition * left;
            rotation = Quaternion.Slerp(Quaternion.identity, _offRotation, left) * rotation;
        }

        private static void Between(Sample a, Sample b, double time, out Vector3 position, out Quaternion rotation)
        {
            float h = (float)(b.Time - a.Time), t = (float)(time - a.Time) / h;
            if ((b.Position - a.Position).magnitude > TeleportMetres + a.Velocity.magnitude * h * 2f)
            {
                position = a.Position; // it was put somewhere else: do not fly there
                rotation = a.Rotation;
                return;
            }
            float t2 = t * t, t3 = t2 * t;
            position = (2 * t3 - 3 * t2 + 1) * a.Position + (t3 - 2 * t2 + t) * h * a.Velocity +
                       (3 * t2 - 2 * t3) * b.Position + (t3 - t2) * h * b.Velocity;
            rotation = Quaternion.Slerp(a.Rotation, b.Rotation, t);
        }

        private void Predict(Sample last, float missing, out Vector3 position, out Quaternion rotation)
        {
            float seconds = missing <= FullSpeedSeconds
                ? missing
                : FullSpeedSeconds + SlowDownSeconds * (1f - Mathf.Exp((FullSpeedSeconds - missing) / SlowDownSeconds));
            float angle = _turn.magnitude * seconds;
            position = last.Position + Quaternion.AngleAxis(angle * 0.5f, _turn) * last.Velocity * seconds; // along the bend
            rotation = Quaternion.AngleAxis(angle, _turn) * last.Rotation;
        }
    }
}
