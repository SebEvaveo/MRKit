using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.XR.Hands;

namespace Evaveo.MRKit.Hands
{
    /// <summary>
    /// One tracking sample of one hand, in WORLD space: what <see cref="PhysicsHand"/> follows. Filled from the live
    /// XR Hands subsystem, or from a recording (replay in the Editor, measurements). Indexed by
    /// <c>XRHandJointID.ToIndex()</c>.
    /// </summary>
    public sealed class HandSample
    {
        public static readonly int Count = XRHandJointID.EndMarker.ToIndex();

        public bool Tracked;
        /// <summary>Headset time of the sample (s).</summary>
        public float Time;
        public readonly Pose[] Poses = new Pose[Count];
        public readonly bool[] Has = new bool[Count];
        /// <summary>Joint radius (m), 0 when tracking gives none.</summary>
        public readonly float[] Radius = new float[Count];

        public bool HasRoot => Tracked && Has[XRHandJointID.Palm.ToIndex()] && Has[XRHandJointID.Wrist.ToIndex()]
            && Has[XRHandJointID.MiddleProximal.ToIndex()];

        /// <summary>From the live hand; <paramref name="space"/> = the tracking space (camera's parent) in the scene.</summary>
        public void From(XRHand hand, Transform space, float time)
        {
            Tracked = hand.isTracked;
            Time = time;
            var scale = space != null ? space.lossyScale.x : 1f;
            for (var i = XRHandJointID.BeginMarker.ToIndex(); i < Count; i++)
            {
                var joint = hand.GetJoint(XRHandJointIDUtility.FromIndex(i));
                var ok = joint.TryGetPose(out var pose);
                Has[i] = Tracked && ok;
                if (!Has[i])
                    continue;
                Poses[i] = space != null ? new Pose(space.TransformPoint(pose.position), space.rotation * pose.rotation) : pose;
                Radius[i] = joint.TryGetRadius(out var radius) && radius > 0f ? radius * scale : 0f;
            }
        }

        public void CopyFrom(HandSample other)
        {
            Tracked = other.Tracked;
            Time = other.Time;
            System.Array.Copy(other.Poses, Poses, Count);
            System.Array.Copy(other.Has, Has, Count);
            System.Array.Copy(other.Radius, Radius, Count);
        }

        // ------------------------------------------------------------------ text form (recordings)

        /// <summary>One line: <c>time|L or R|tracked|joint;joint;…</c>, a joint = <c>px,py,pz,qx,qy,qz,qw,r</c> or <c>-</c>.</summary>
        public string ToLine(Handedness hand)
        {
            var c = CultureInfo.InvariantCulture;
            var text = new StringBuilder(2400);
            text.Append(Time.ToString("R", c)).Append('|').Append(hand == Handedness.Right ? 'R' : 'L').Append('|')
                .Append(Tracked ? '1' : '0').Append('|');
            for (var i = 0; i < Count; i++)
            {
                if (i > 0)
                    text.Append(';');
                if (!Has[i])
                {
                    text.Append('-');
                    continue;
                }
                var p = Poses[i];
                text.Append(p.position.x.ToString("0.#####", c)).Append(',').Append(p.position.y.ToString("0.#####", c)).Append(',')
                    .Append(p.position.z.ToString("0.#####", c)).Append(',').Append(p.rotation.x.ToString("0.#####", c)).Append(',')
                    .Append(p.rotation.y.ToString("0.#####", c)).Append(',').Append(p.rotation.z.ToString("0.#####", c)).Append(',')
                    .Append(p.rotation.w.ToString("0.#####", c)).Append(',').Append(Radius[i].ToString("0.#####", c));
            }
            return text.ToString();
        }

        public static bool TryParse(string line, out Handedness hand, out HandSample sample)
        {
            hand = Handedness.Left;
            sample = null;
            var parts = line.Split('|');
            if (parts.Length != 4)
                return false;
            var c = CultureInfo.InvariantCulture;
            sample = new HandSample
            {
                Time = float.Parse(parts[0], c),
                Tracked = parts[2] == "1",
            };
            hand = parts[1] == "R" ? Handedness.Right : Handedness.Left;
            var joints = parts[3].Split(';');
            for (var i = 0; i < Count && i < joints.Length; i++)
            {
                if (joints[i] == "-")
                    continue;
                var v = joints[i].Split(',');
                if (v.Length != 8)
                    continue;
                sample.Has[i] = true;
                sample.Poses[i] = new Pose(
                    new Vector3(float.Parse(v[0], c), float.Parse(v[1], c), float.Parse(v[2], c)),
                    new Quaternion(float.Parse(v[3], c), float.Parse(v[4], c), float.Parse(v[5], c), float.Parse(v[6], c)).normalized);
                sample.Radius[i] = float.Parse(v[7], c);
            }
            return true;
        }
    }
}
