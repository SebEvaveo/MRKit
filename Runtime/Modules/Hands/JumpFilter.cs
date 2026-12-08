using UnityEngine;

namespace Evaveo.MRKit.Hands
{
    /// <summary>
    /// Freezes a tracked point (fingertip, ray hit) when tracking is lost or doubtful, instead of letting it
    /// wander. A move bigger than a hand can make in one frame is a tracking jump: the point stays where it was,
    /// and only a few consecutive steady frames make the new position trusted again.
    /// </summary>
    public sealed class JumpFilter
    {
        public enum State
        {
            /// <summary>Following the input.</summary>
            Steady,
            /// <summary>Lost or doubtful: holding the last trusted position.</summary>
            Frozen,
            /// <summary>Trusted again this frame, after a freeze; <see cref="Jumped"/> says if it came back elsewhere.</summary>
            Reacquired,
        }

        readonly float m_MaxSpeed;
        readonly int m_SteadyFrames;
        Vector3 m_Trusted;
        Vector3 m_Candidate;
        int m_Steady;
        bool m_Has;

        /// <param name="maxSpeed">Fastest a real hand moves, metres per second; faster is a tracking jump.</param>
        /// <param name="steadyFrames">Consecutive steady frames needed to trust the input again after a freeze.</param>
        public JumpFilter(float maxSpeed, int steadyFrames)
        {
            m_MaxSpeed = maxSpeed;
            m_SteadyFrames = Mathf.Max(1, steadyFrames);
        }

        public State Current { get; private set; } = State.Frozen;

        /// <summary>The last trusted position.</summary>
        public Vector3 Position => m_Trusted;

        /// <summary>After <see cref="State.Reacquired"/>: the input came back away from where it froze.</summary>
        public bool Jumped { get; private set; }

        public bool HasPosition => m_Has;

        public void Reset()
        {
            m_Has = false;
            m_Steady = 0;
            Current = State.Frozen;
            Jumped = false;
        }

        /// <param name="valid">Tracking reports a pose this frame.</param>
        /// <param name="jumpTolerance">Distance always accepted between two frames (noise), metres.</param>
        public State Update(bool valid, Vector3 raw, float deltaTime, float jumpTolerance = 0.01f)
        {
            Jumped = false;
            if (!valid)
            {
                m_Steady = 0;
                return Current = State.Frozen;
            }
            if (!m_Has)
            {
                m_Trusted = m_Candidate = raw;
                m_Has = true;
                return Current = State.Steady;
            }

            var limit = jumpTolerance + m_MaxSpeed * Mathf.Max(deltaTime, 1e-3f);
            if (Current == State.Steady || Current == State.Reacquired)
            {
                if (Vector3.Distance(raw, m_Trusted) <= limit)
                {
                    m_Trusted = raw;
                    return Current = State.Steady;
                }
                // A jump: freeze here, and start checking whether the new place holds.
                m_Candidate = raw;
                m_Steady = 1;
                return Current = State.Frozen;
            }

            // Frozen: the input must stay put a few frames before it is believed.
            m_Steady = Vector3.Distance(raw, m_Candidate) <= limit ? m_Steady + 1 : 1;
            m_Candidate = raw;
            if (m_Steady < m_SteadyFrames)
                return Current = State.Frozen;

            Jumped = Vector3.Distance(raw, m_Trusted) > limit;
            m_Trusted = raw;
            return Current = State.Reacquired;
        }
    }
}
