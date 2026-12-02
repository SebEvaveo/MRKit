using UnityEngine;

namespace Evaveo.MRKit.Hands
{
    /// <summary>Which part of a hand a collider is.</summary>
    public enum HandPartKind
    {
        Palm,
        Thumb,
        Finger,
    }

    /// <summary>
    /// Decides when an object let go by the hands is settled: slow enough, untouched by any
    /// hand, for long enough. Fed once per frame.
    /// </summary>
    public sealed class SettleTimer
    {
        float m_Still;

        public float SettleSpeed { get; set; } = 0.05f;
        public float SettleTime { get; set; } = 0.35f;
        public float UntouchedTime { get; set; } = 0.25f;

        public void Reset() => m_Still = 0f;

        /// <summary>Returns true on the frame the object counts as settled (then resets).</summary>
        public bool Step(float speed, float sinceTouch, float dt)
        {
            if (speed > SettleSpeed || sinceTouch < UntouchedTime)
            {
                m_Still = 0f;
                return false;
            }
            m_Still += dt;
            if (m_Still < SettleTime)
                return false;
            m_Still = 0f;
            return true;
        }
    }

    /// <summary>
    /// Decides when an object is GRASPED (grip assist): one hand touches it from opposite sides — a finger, and the
    /// thumb or the palm — for <see cref="GraspTime"/>; it is let go once that has stopped for <see cref="ReleaseTime"/>
    /// (contacts flicker from one step to the next while held). Fed once per physics step.
    /// </summary>
    public sealed class GraspLatch
    {
        float m_On;
        float m_Off;

        public float GraspTime { get; set; } = 0.05f;
        public float ReleaseTime { get; set; } = 0.12f;
        public bool Held { get; private set; }

        /// <summary>Contact kinds of one hand (bit per <see cref="HandPartKind"/>) that hold an object from both sides.</summary>
        public static bool Opposing(int kinds) =>
            (kinds & (1 << (int)HandPartKind.Finger)) != 0
            && (kinds & ((1 << (int)HandPartKind.Thumb) | (1 << (int)HandPartKind.Palm))) != 0;

        public void Reset()
        {
            m_On = 0f;
            m_Off = 0f;
            Held = false;
        }

        public bool Step(bool opposing, float dt)
        {
            if (opposing)
            {
                m_Off = 0f;
                m_On += dt;
                if (!Held && m_On >= GraspTime - 1e-5f)
                    Held = true;
            }
            else
            {
                m_On = 0f;
                m_Off += dt;
                if (Held && m_Off >= ReleaseTime - 1e-5f)
                    Held = false;
            }
            return Held;
        }
    }

    /// <summary>
    /// Drives a DYNAMIC body towards a tracked pose (Hand Physics Lab style): each physics step its velocity is set
    /// to reach the target in that step, capped. Free, it follows tracking; against an object it is stopped by the
    /// contact and pushes with a bounded force (mass x speed). Too far (tracking jump): teleport.
    /// Used on the palm, root of each hand's articulation, and in the tests.
    /// </summary>
    public static class BoneDrive
    {
        /// <summary>Velocities that bring a body from (position, rotation) onto the target in one step, capped.</summary>
        public static (Vector3 linear, Vector3 angular) Velocities(Vector3 position, Quaternion rotation, Pose target,
            float dt, float maxSpeed, float maxAngularSpeed)
        {
            var linear = Vector3.ClampMagnitude((target.position - position) / dt, maxSpeed);
            var delta = target.rotation * Quaternion.Inverse(rotation);
            delta.ToAngleAxis(out var angle, out var axis);
            if (angle > 180f)
                angle -= 360f;
            var angular = float.IsNaN(axis.x) || Mathf.Abs(angle) < 0.01f
                ? Vector3.zero
                : Vector3.ClampMagnitude(axis * (angle * Mathf.Deg2Rad / dt), maxAngularSpeed);
            return (linear, angular);
        }

        /// <summary>Returns true when the body was teleported.</summary>
        public static bool Step(Rigidbody body, Pose target, float dt, float maxSpeed, float maxAngularSpeed, float snapDistance)
        {
            if ((target.position - body.position).sqrMagnitude > snapDistance * snapDistance)
            {
                body.position = target.position;
                body.rotation = target.rotation;
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                return true;
            }
            (body.linearVelocity, body.angularVelocity) = Velocities(body.position, body.rotation, target, dt, maxSpeed, maxAngularSpeed);
            return false;
        }
    }

    /// <summary>
    /// A finger joint of the articulated hand: the child phalanx hangs on its parent (palm or previous phalanx) by a
    /// spherical joint whose zero is "child aligned with parent". The drive targets are the tracked bend, as a
    /// rotation vector in degrees (x = twist, y / z = swings, in the parent's frame).
    /// </summary>
    public static class FingerJoint
    {
        /// <summary>Where the child's joint sits in the parent's frame (set once per activation: the user's bone lengths).</summary>
        public static Vector3 Anchor(Pose parent, Pose child) =>
            Quaternion.Inverse(parent.rotation) * (child.position - parent.position);

        /// <summary>Drive targets (degrees) bending the child from "aligned with parent" to the tracked relative rotation.</summary>
        public static Vector3 Targets(Quaternion parent, Quaternion child)
        {
            var local = Quaternion.Inverse(parent) * child;
            local.ToAngleAxis(out var angle, out var axis);
            if (angle > 180f)
                angle -= 360f;
            return float.IsNaN(axis.x) || Mathf.Abs(angle) < 0.001f ? Vector3.zero : axis * angle;
        }

        /// <summary>
        /// Drive targets (degrees, X / Y / Z) kept inside the joint's authored range: a locked axis aims at 0, a limited
        /// one at most at its limit. A drive aimed past a limit pushes against it every step.
        /// </summary>
        public static Vector3 Clamp(Vector3 degrees, ArticulationDofLock x, Vector2 xLimits, ArticulationDofLock y,
            Vector2 yLimits, ArticulationDofLock z, Vector2 zLimits)
            => new(Axis(degrees.x, x, xLimits), Axis(degrees.y, y, yLimits), Axis(degrees.z, z, zLimits));

        public static Vector3 Clamp(ArticulationBody body, Vector3 degrees)
            => Clamp(degrees, body.twistLock, new Vector2(body.xDrive.lowerLimit, body.xDrive.upperLimit),
                body.swingYLock, new Vector2(body.yDrive.lowerLimit, body.yDrive.upperLimit),
                body.swingZLock, new Vector2(body.zDrive.lowerLimit, body.zDrive.upperLimit));

        static float Axis(float value, ArticulationDofLock dofLock, Vector2 limits) => dofLock switch
        {
            ArticulationDofLock.LockedMotion => 0f,
            ArticulationDofLock.LimitedMotion => Mathf.Clamp(value, limits.x, limits.y),
            _ => value,
        };
    }
}
