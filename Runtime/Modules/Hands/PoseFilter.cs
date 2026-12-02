using UnityEngine;

namespace Evaveo.MRKit.Hands
{
    /// <summary>
    /// One Euro filter on a pose (Casiez et al. 2012): strong smoothing when the joint is nearly still (the tracking
    /// jitter, a millimetre or two and a few degrees each frame), almost none when it moves fast. Without it the finger
    /// drives and the contacts get every jitter: a squeezed object shakes and slips out.
    /// <para>
    /// A low-pass always trails a moving input by its time constant (tau = 1 / 2 pi cutoff). With
    /// <see cref="CompensateLag"/> the output is pushed ahead by that exact lag along the TRUE velocity of the filtered
    /// pose, plus <see cref="Predict"/> seconds: smooth like the filter, on time like the raw input.
    /// </para>
    /// </summary>
    public sealed class PoseFilter
    {
        Pose m_Pose;
        // Canonical One Euro derivative: (raw - previous filtered) / dt. It contains the filter's own lag, which is what
        // opens the filter when the hand moves; it is NOT a velocity and must not be used to predict.
        Vector3 m_Opening;
        Vector3 m_AngularOpening;
        // True velocity of the filtered pose (low-passed): what the lag compensation and the prediction use.
        Vector3 m_Velocity;
        Vector3 m_AngularVelocity;
        bool m_Has;

        /// <summary>Cutoff (Hz) when still: lower = smoother, more lag on slow moves.</summary>
        public float MinCutoff { get; set; } = 1.5f;
        /// <summary>Cutoff added per m/s of speed: higher = less lag on fast moves.</summary>
        public float Beta { get; set; } = 20f;
        /// <summary>Cutoff added per rad/s of turning speed.</summary>
        public float AngularBeta { get; set; } = 1f;
        /// <summary>Cutoff (Hz) of the speed estimates. Low = the filter opens late at the start of a gesture
        /// (1 Hz: 160 ms before it believes the hand moves).</summary>
        public float SpeedCutoff { get; set; } = 1f;
        /// <summary>Cutoff (Hz) of the velocity of the FILTERED pose, used to push it on time. The filtered pose is
        /// already smooth, so this can be fast: at 1 Hz the push came late in a gesture and kept going after it.</summary>
        public float MotionCutoff { get; set; } = 5f;
        /// <summary>Push the output ahead by the filter's own lag (tau), so it is on time with the raw input.</summary>
        public bool CompensateLag { get; set; }
        /// <summary>Extra seconds pushed ahead (the frame the hand data is always behind). 0 = none.</summary>
        public float Predict { get; set; }

        /// <summary>The smoothed pose, without lag compensation nor prediction (lengths, sizes).</summary>
        public Pose Filtered => m_Pose;

        /// <summary>Forget the past: the next sample is taken as is (hand reappearing, teleport).</summary>
        public void Reset() => m_Has = false;

        public Pose Step(Pose raw, float dt)
        {
            if (!m_Has || dt <= 0f)
            {
                m_Has = true;
                m_Pose = raw;
                m_Opening = m_AngularOpening = m_Velocity = m_AngularVelocity = Vector3.zero;
                m_Lead = m_AngularLead = 0f;
                return raw;
            }
            var a = Alpha(SpeedCutoff, dt);
            // Opening of the filter. Velocity VECTORS are low-passed, then measured: jitter goes back and forth and
            // averages out, a real move does not.
            m_Opening = Vector3.Lerp(m_Opening, (raw.position - m_Pose.position) / dt, a);
            m_AngularOpening = Vector3.Lerp(m_AngularOpening, AngularVelocity(m_Pose.rotation, raw.rotation, dt), a);
            var positionCutoff = MinCutoff + Beta * m_Opening.magnitude;
            var rotationCutoff = MinCutoff + AngularBeta * m_AngularOpening.magnitude;

            var previous = m_Pose;
            m_Pose = new Pose(
                Vector3.Lerp(previous.position, raw.position, Alpha(positionCutoff, dt)),
                Quaternion.Slerp(previous.rotation, raw.rotation, Alpha(rotationCutoff, dt)));

            var m = Alpha(MotionCutoff, dt);
            m_Velocity = Vector3.Lerp(m_Velocity, (m_Pose.position - previous.position) / dt, m);
            m_AngularVelocity = Vector3.Lerp(m_AngularVelocity, AngularVelocity(previous.rotation, m_Pose.rotation, dt), m);

            m_Lead = Predict + (CompensateLag ? Tau(positionCutoff) : 0f);
            // Rotations are NOT pushed ahead: measured (ArticulatedGripTests, noise of 3 deg per joint), leading the
            // rotations makes a squeezed object shake 8.8 mm instead of < 3 mm. The joint jitter is angular.
            m_AngularLead = 0f;
            return Output(0f);
        }

        float m_Lead;
        float m_AngularLead;

        /// <summary>
        /// The output pushed <paramref name="extra"/> seconds further along the motion: a physics step with no new
        /// tracking sample (the same sample filtered twice would read as a stop, then a double jump).
        /// </summary>
        public Pose Output(float extra)
        {
            if (!m_Has)
                return m_Pose;
            var lead = m_Lead + extra;
            var angularLead = m_AngularLead + extra;
            if (lead <= 0f && angularLead <= 0f)
                return m_Pose;
            var turn = m_AngularVelocity * angularLead;
            var ahead = turn.sqrMagnitude > 1e-12f
                ? Quaternion.AngleAxis(turn.magnitude * Mathf.Rad2Deg, turn.normalized) * m_Pose.rotation
                : m_Pose.rotation;
            return new Pose(m_Pose.position + m_Velocity * lead, ahead);
        }

        /// <summary>World angular velocity (rad/s) turning <paramref name="from"/> into <paramref name="to"/> in dt.</summary>
        static Vector3 AngularVelocity(Quaternion from, Quaternion to, float dt)
        {
            (to * Quaternion.Inverse(from)).ToAngleAxis(out var angle, out var axis);
            if (angle > 180f)
                angle -= 360f;
            return float.IsFinite(axis.x) ? axis * (angle * Mathf.Deg2Rad / dt) : Vector3.zero;
        }

        /// <summary>Steady lag (s) of the low-pass on a ramp: its time constant.</summary>
        static float Tau(float cutoff) => 1f / (2f * Mathf.PI * Mathf.Max(cutoff, 1e-3f));

        static float Alpha(float cutoff, float dt) => 1f / (1f + Tau(cutoff) / dt);
    }
}
