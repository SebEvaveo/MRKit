using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.XR.Hands;

namespace Evaveo.MRKit.Hands.Tests
{
    /// <summary>
    /// The real PF_PhysicsHands fed a SYNTHETIC hand (no recording needed): fast fists, a hand pushed through a table,
    /// a tracking glitch twisting a finger. The physics fingers must never leave their anatomical range, never blow
    /// up, follow a free hand closely, and come back onto the tracked hand once it is free again.
    /// </summary>
    public class HandsStressTests
    {
        const string k_Prefab = "Packages/com.evaveo.mrkit/Runtime/Modules/Hands/Prefabs/PF_PhysicsHands.prefab";
        /// <summary>
        /// Degrees a joint may sit past its limit, read after a physics step: PhysX limits give a few degrees under a
        /// contact within one step (PhysicsHand puts the joint back on its limit before the next). A flip is 90+.
        /// </summary>
        const float k_LimitSlack = 8f;

        GameObject m_Hands;
        GameObject m_Table;

        [TearDown]
        public void TearDown()
        {
            if (m_Hands != null)
                Object.Destroy(m_Hands);
            if (m_Table != null)
                Object.Destroy(m_Table);
        }

        // ------------------------------------------------------------ synthetic hand (palm frame: Z to the fingers, Y = back)

        static readonly (XRHandJointID first, Vector3 left, float[] lengths)[] k_Fingers =
        {
            (XRHandJointID.ThumbMetacarpal, new Vector3(0.03f, -0.005f, -0.025f), new[] { 0.04f, 0.032f, 0.025f }),
            (XRHandJointID.IndexProximal, new Vector3(0.022f, 0f, 0.045f), new[] { 0.040f, 0.024f, 0.020f }),
            (XRHandJointID.MiddleProximal, new Vector3(0.003f, 0f, 0.048f), new[] { 0.045f, 0.028f, 0.022f }),
            (XRHandJointID.RingProximal, new Vector3(-0.016f, 0f, 0.044f), new[] { 0.042f, 0.027f, 0.020f }),
            (XRHandJointID.LittleProximal, new Vector3(-0.033f, 0f, 0.036f), new[] { 0.032f, 0.020f, 0.018f }),
        };

        static readonly float[] k_Curl = { 75f, 95f, 65f };
        static readonly float[] k_ThumbCurl = { 25f, 45f, 55f };

        /// <summary>One hand: <paramref name="curl"/> 0 = open, 1 = fist. <paramref name="twist"/> rolls the index (glitch).</summary>
        static HandSample Make(Handedness hand, Pose palm, float curl, float twist = 0f)
        {
            var sample = new HandSample { Tracked = true, Time = Time.time };
            var side = hand == Handedness.Left ? 1f : -1f;
            void Set(XRHandJointID id, Vector3 position, Quaternion rotation)
            {
                var i = id.ToIndex();
                sample.Has[i] = true;
                sample.Poses[i] = new Pose(position, rotation);
                sample.Radius[i] = 0.009f;
            }
            Set(XRHandJointID.Palm, palm.position, palm.rotation);
            Set(XRHandJointID.Wrist, palm.position + palm.rotation * new Vector3(0f, 0f, -0.04f), palm.rotation);
            foreach (var (first, left, lengths) in k_Fingers)
            {
                var thumb = first == XRHandJointID.ThumbMetacarpal;
                var base_ = palm.position + palm.rotation * new Vector3(left.x * side, left.y, left.z);
                if (!thumb)
                {
                    // Metacarpal: halfway from the wrist (not simulated, needed by tracking consumers).
                    var meta = (XRHandJointID)((int)first - 1);
                    Set(meta, (base_ + palm.position + palm.rotation * new Vector3(0f, 0f, -0.04f)) / 2f, palm.rotation);
                }
                var rotation = thumb ? palm.rotation * Quaternion.Euler(0f, 35f * side, 0f) : palm.rotation;
                var position = base_;
                for (var k = 0; k < 3; k++)
                {
                    var bend = (thumb ? k_ThumbCurl[k] : k_Curl[k]) * curl;
                    rotation *= Quaternion.Euler(bend, 0f, 0f);
                    if (first == XRHandJointID.IndexProximal && twist != 0f)
                        rotation *= Quaternion.Euler(0f, 0f, twist);
                    Set((XRHandJointID)((int)first + k), position, rotation);
                    position += rotation * Vector3.forward * lengths[k];
                }
                Set((XRHandJointID)((int)first + 3), position, rotation);   // Tip.
            }
            return sample;
        }

        PhysicsHands Spawn()
        {
#if UNITY_EDITOR
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(k_Prefab);
#else
            GameObject prefab = null;
#endif
            Assume.That(prefab, Is.Not.Null);
            m_Hands = Object.Instantiate(prefab);
            return m_Hands.GetComponent<PhysicsHands>();
        }

        // ------------------------------------------------------------ measures

        sealed class Worst
        {
            public float Limit;
            public string LimitAt = "";
            public float Gap;
            public string GapAt = "";
            public float Angle;
            public string AngleAt = "";
            public readonly List<float> Gaps = new();
            public bool Broken;

            public float P95()
            {
                if (Gaps.Count == 0)
                    return 0f;
                Gaps.Sort();
                return Gaps[Mathf.Min(Gaps.Count - 1, (int)(Gaps.Count * 0.95f))];
            }
        }

        /// <summary>Degrees past the authored limits, and the finger shape gap in the palm frame (m), of one hand.</summary>
        static void Measure(PhysicsHand hand, Worst worst, bool gaps)
        {
            if (!hand.Visible || hand.Palm == null)
                return;
            var palm = hand.Palm.transform;
            var tracked = hand.RawPose(XRHandJointID.Palm);
            var inverse = Quaternion.Inverse(tracked.rotation);
            var gap = 0f;
            var gapAt = "";
            foreach (var bone in hand.Bones)
            {
                var body = bone.Body;
                if (body == null)
                    continue;
                if (float.IsNaN(body.transform.position.x))
                {
                    worst.Broken = true;
                    continue;
                }
                var position = body.jointPosition;
                var n = 0;
                Check(body.twistLock, body.xDrive, "X");
                Check(body.swingYLock, body.yDrive, "Y");
                Check(body.swingZLock, body.zDrive, "Z");
                var wanted = palm.position + palm.rotation * (inverse * (hand.RawPose(bone.Joint).position - tracked.position));
                if (System.Enum.TryParse<XRHandJointID>(body.transform.parent.name, out var parentJoint))
                {
                    var actual = Quaternion.Inverse(body.transform.parent.rotation) * body.transform.rotation;
                    var target = Quaternion.Inverse(hand.TargetPose(parentJoint).rotation) * hand.TargetPose(bone.Joint).rotation;
                    var angle = Quaternion.Angle(actual, target);
                    if (gaps && angle > worst.Angle)
                    {
                        worst.Angle = angle;
                        var e = (Quaternion.Inverse(target) * actual).eulerAngles;
                        worst.AngleAt = $"{hand.Handedness}.{bone.Joint} err {e.x:0},{e.y:0},{e.z:0}";
                    }
                }
                var d = Vector3.Distance(body.transform.position, wanted);
                if (d > gap)
                {
                    gap = d;
                    gapAt = $"{hand.Handedness}.{bone.Joint}";
                }

                void Check(ArticulationDofLock dofLock, ArticulationDrive drive, string axis)
                {
                    if (dofLock == ArticulationDofLock.LockedMotion)
                        return;
                    var value = n < position.dofCount ? position[n] * Mathf.Rad2Deg : 0f;
                    n++;
                    if (dofLock != ArticulationDofLock.LimitedMotion)
                        return;
                    var past = Mathf.Max(drive.lowerLimit - value, value - drive.upperLimit);
                    if (past > worst.Limit)
                    {
                        worst.Limit = past;
                        worst.LimitAt = $"{bone.Joint}.{axis}={value:0}[{drive.lowerLimit:0},{drive.upperLimit:0}]";
                    }
                }
            }
            if (!gaps)
                return;
            if (gap > worst.Gap)
            {
                worst.Gap = gap;
                worst.GapAt = gapAt;
            }
            worst.Gaps.Add(gap);
        }

        // ------------------------------------------------------------ tests

        [UnityTest]
        public IEnumerator Fists_StayInRange_AndFollow([Values(0.7f, 1.5f)] float rate)
        {
            // Open / close (0.7: a grasp, 1.5: very fast) while the palm sweeps 0.4 m/s and turns. Gap measured against
            // the REAL (raw) hand: filter lag included.
            var hands = Spawn();
            var clock = 0f;
            hands.Feed = h =>
            {
                var x = h == Handedness.Left ? -0.15f : 0.15f;
                var palm = new Pose(new Vector3(x + 0.1f * Mathf.Sin(clock * 4f), 1f + 0.05f * Mathf.Sin(clock * 5f), 0.3f),
                    Quaternion.Euler(25f * Mathf.Sin(clock * 3f), 20f * Mathf.Sin(clock * 2f), 0f));
                return Make(h, palm, 0.5f - 0.5f * Mathf.Cos(clock * 2f * Mathf.PI * rate));
            };
            var worst = new Worst();
            for (var i = 0; i < 72 * 4; i++)
            {
                yield return new WaitForFixedUpdate();
                clock += Time.fixedDeltaTime;
                if (clock < 0.5f)
                    continue;   // Settling and calibration.
                Measure(hands.Left, worst, true);
                Measure(hands.Right, worst, true);
            }
            var resets = hands.Left.FingerResets + hands.Right.FingerResets;
            Debug.Log($"[HandsStress] fists {rate} Hz: past limits {worst.Limit:0.0} deg ({worst.LimitAt}), finger gap p95 {worst.P95() * 1000f:0.0} mm, " +
                      $"max {worst.Gap * 1000f:0.0} mm ({worst.GapAt}), projections {hands.Left.LimitProjections + hands.Right.LimitProjections}, worst joint {worst.Angle:0} deg ({worst.AngleAt}), resets {resets}");
            Assert.IsFalse(worst.Broken, "a bone blew up (NaN)");
            Assert.That(worst.Limit, Is.LessThan(k_LimitSlack), $"joint out of its range: {worst.LimitAt}");
            Assert.That(worst.P95(), Is.LessThan(rate < 1f ? 0.012f : 0.02f), "free fingers trail the real ones");
            Assert.That(resets, Is.EqualTo(0), "a free hand must never need a finger reset");
        }

        [UnityTest]
        public IEnumerator PushedThroughTable_NoFlip_ComesBack()
        {
            // Palm down, the real hand goes 5 cm into the table, fingers curling against it, then rises: the physics
            // fingers stop on the table without folding backwards, and are back on the real hand once it is free.
            var hands = Spawn();
            m_Table = GameObject.CreatePrimitive(PrimitiveType.Cube);
            m_Table.transform.position = new Vector3(0f, 0.9f, 0.3f);
            m_Table.transform.localScale = new Vector3(1f, 0.2f, 1f);   // Top at 1.0 m.
            var clock = 0f;
            float Height(float t) => t < 0.6f ? 1.12f : t < 1.4f ? Mathf.Lerp(1.12f, 0.975f, (t - 0.6f) / 0.8f)
                : t < 2.4f ? 0.975f : t < 3f ? Mathf.Lerp(0.975f, 1.15f, (t - 2.4f) / 0.6f) : 1.15f;
            hands.Feed = h =>
            {
                var x = h == Handedness.Left ? -0.12f : 0.12f;
                var palm = new Pose(new Vector3(x, Height(clock), 0.3f), Quaternion.identity);
                return Make(h, palm, clock is > 1.4f and < 2.4f ? 0.6f : 0.1f);
            };
            var worst = new Worst();
            var after = new Worst();
            for (var i = 0; i < 72 * 4; i++)
            {
                yield return new WaitForFixedUpdate();
                clock += Time.fixedDeltaTime;
                if (clock < 0.5f)
                    continue;
                Measure(hands.Left, worst, false);
                Measure(hands.Right, worst, false);
                if (clock > 3.4f)
                {
                    Measure(hands.Left, after, true);
                    Measure(hands.Right, after, true);
                }
            }
            Debug.Log($"[HandsStress] table: past limits {worst.Limit:0.0} deg ({worst.LimitAt}), gap once free {after.Gap * 1000f:0.0} mm ({after.GapAt}), projections {hands.Left.LimitProjections + hands.Right.LimitProjections}, " +
                      $"resets {hands.Left.FingerResets + hands.Right.FingerResets}");
            Assert.IsFalse(worst.Broken, "a bone blew up (NaN)");
            Assert.That(worst.Limit, Is.LessThan(k_LimitSlack), $"finger folded out of its range: {worst.LimitAt}");
            Assert.That(after.Gap, Is.LessThan(0.012f), "fingers not back on the real hand");
        }

        [UnityTest]
        public IEnumerator TwistedGlitch_FingerStaysInRange_ComesBack()
        {
            // Tracking turns the index 170 deg about itself for a few frames (seen on Quest when fingers cross).
            var hands = Spawn();
            var clock = 0f;
            hands.Feed = h =>
            {
                var x = h == Handedness.Left ? -0.15f : 0.15f;
                var glitch = clock is > 1f and < 1.06f ? 170f : 0f;
                return Make(h, new Pose(new Vector3(x, 1.1f, 0.3f), Quaternion.identity), 0.3f, glitch);
            };
            var worst = new Worst();
            var after = new Worst();
            for (var i = 0; i < 72 * 2; i++)
            {
                yield return new WaitForFixedUpdate();
                clock += Time.fixedDeltaTime;
                if (clock < 0.5f)
                    continue;
                Measure(hands.Left, worst, false);
                Measure(hands.Right, worst, false);
                if (clock > 1.4f)
                {
                    Measure(hands.Left, after, true);
                    Measure(hands.Right, after, true);
                }
            }
            Debug.Log($"[HandsStress] glitch: past limits {worst.Limit:0.0} deg ({worst.LimitAt}), gap after {after.Gap * 1000f:0.0} mm ({after.GapAt}), joint {after.Angle:0} deg ({after.AngleAt})");
            Assert.IsFalse(worst.Broken, "a bone blew up (NaN)");
            Assert.That(worst.Limit, Is.LessThan(k_LimitSlack), $"finger out of its range: {worst.LimitAt}");
            Assert.That(after.Gap, Is.LessThan(0.008f), "finger not back on the real one");
        }
    }
}
