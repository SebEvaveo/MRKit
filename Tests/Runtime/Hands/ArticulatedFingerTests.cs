using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Evaveo.MRKit.Hands.Tests
{
    /// <summary>
    /// The articulated finger, like PhysicsHand drives it: a palm root and three phalanges nested by spherical
    /// joints, drives pulling towards a bend. It must bend to the target, and stay in one piece (each phalanx on
    /// its parent's anchor) when an object blocks it.
    /// </summary>
    public class ArticulatedFingerTests
    {
        const float k_Length = 0.03f;
        const float k_Radius = 0.009f;
        GameObject m_Palm;
        GameObject m_Wall;
        readonly ArticulationBody[] m_Links = new ArticulationBody[3];

        [SetUp]
        public void SetUp()
        {
            m_Palm = new GameObject("Palm");
            m_Palm.transform.position = new Vector3(0f, 1f, 0f);
            var root = m_Palm.AddComponent<ArticulationBody>();
            root.useGravity = false;
            root.immovable = true;
            var parent = m_Palm.transform;
            for (var i = 0; i < 3; i++)
            {
                var go = new GameObject("Phalanx" + i);
                go.transform.SetParent(parent, false);
                go.transform.localPosition = new Vector3(0f, i == 0 ? 0.04f : k_Length, 0f);
                var link = go.AddComponent<ArticulationBody>();
                link.useGravity = false;
                link.mass = 0.05f;
                link.jointType = ArticulationJointType.SphericalJoint;
                link.twistLock = ArticulationDofLock.FreeMotion;
                link.swingYLock = ArticulationDofLock.FreeMotion;
                link.swingZLock = ArticulationDofLock.FreeMotion;
                link.matchAnchors = false;
                link.anchorRotation = Quaternion.identity;
                link.parentAnchorRotation = Quaternion.identity;
                link.anchorPosition = Vector3.zero;
                link.parentAnchorPosition = go.transform.localPosition;
                var shape = new GameObject("Collider");
                shape.transform.SetParent(go.transform, false);
                shape.transform.localPosition = new Vector3(0f, k_Length / 2f, 0f);
                var capsule = shape.AddComponent<CapsuleCollider>();
                capsule.radius = k_Radius;
                capsule.height = k_Length + 2f * k_Radius;
                m_Links[i] = link;
                parent = go.transform;
            }
        }

        [TearDown]
        public void TearDown()
        {
            Object.Destroy(m_Palm);
            if (m_Wall != null)
                Object.Destroy(m_Wall);
        }

        static ArticulationDrive Make(float target) => new()
        {
            driveType = DriveType, stiffness = Stiffness, damping = Damping, forceLimit = ForceLimit, target = target,
        };

        void Bend(float degrees)
        {
            foreach (var link in m_Links)
            {
                // The same targets PhysicsHand computes from tracking: child turned about X from its parent.
                var t = FingerJoint.Targets(Quaternion.identity, Quaternion.Euler(degrees, 0f, 0f));
                link.xDrive = Make(t.x);
                link.yDrive = Make(t.y);
                link.zDrive = Make(t.z);
            }
        }

        /// <summary>Worst distance between a phalanx and where its parent's anchor puts it (0 = in one piece).</summary>
        float WorstGap()
        {
            var worst = 0f;
            for (var i = 0; i < 3; i++)
            {
                var parent = i == 0 ? m_Palm.transform : m_Links[i - 1].transform;
                var anchor = parent.TransformPoint(m_Links[i].parentAnchorPosition);
                worst = Mathf.Max(worst, Vector3.Distance(anchor, m_Links[i].transform.position));
            }
            return worst;
        }

        [UnityTest]
        public IEnumerator Bends_ToTheTrackedAngle()
        {
            Bend(40f);
            for (var i = 0; i < 40; i++)
                yield return new WaitForFixedUpdate();
            var angle = Quaternion.Angle(m_Palm.transform.rotation, m_Links[2].transform.rotation);
            Assert.That(angle, Is.EqualTo(120f).Within(10f), "three joints of 40 degrees");
            Assert.That(WorstGap(), Is.LessThan(0.001f), "in one piece");
        }

        /// <summary>Drive settings under test (the values PhysicsHands passes).</summary>
        public static float Stiffness = 3f, Damping = 0.1f, ForceLimit = 2f;
        public static ArticulationDriveType DriveType = ArticulationDriveType.Force;

        [UnityTest]
        public IEnumerator MovingFast_KeepsItsShape()
        {
            // The palm moves and turns like a hand (1.5 m/s, 360 deg/s), driven as PhysicsHand drives it (velocity
            // set on the root, root as light as a phalanx): the bent finger must keep its bend, not flop.
            var root = m_Palm.GetComponent<ArticulationBody>();
            root.immovable = false;
            root.mass = 0.05f;
            Bend(30f);
            for (var i = 0; i < 30; i++)
                yield return new WaitForFixedUpdate();
            var worst = 0f;
            for (var i = 0; i < 120; i++)
            {
                var t = i * Time.fixedDeltaTime;
                var target = new Pose(new Vector3(0.2f * Mathf.Sin(t * 7f), 1f + 0.1f * Mathf.Sin(t * 11f), 0f),
                    Quaternion.Euler(60f * Mathf.Sin(t * 6f), 40f * Mathf.Sin(t * 5f), 0f));
                (root.linearVelocity, root.angularVelocity) = BoneDrive.Velocities(root.transform.position, root.transform.rotation,
                    target, Time.fixedDeltaTime, 4f, 50f);
                yield return new WaitForFixedUpdate();
                var parent = m_Palm.transform;
                foreach (var link in m_Links)
                {
                    var bend = Quaternion.Angle(parent.rotation * Quaternion.Euler(30f, 0f, 0f), link.transform.rotation);
                    worst = Mathf.Max(worst, bend);
                    parent = link.transform;
                }
            }
            Assert.That(worst, Is.LessThan(5f), $"finger flops by {worst:0.0} degrees");
            Assert.That(WorstGap(), Is.LessThan(0.001f), "in one piece");
        }

        [UnityTest]
        public IEnumerator MultiAxisBend_ReachesTheTrackedRotation([Values(0, 1, 2)] int c)
        {
            // Tracked joints turn on several axes at once (curl + spread + roll): the spherical joint must land on it.
            var wanted = c switch
            {
                0 => Quaternion.Euler(60f, 15f, 0f),
                1 => Quaternion.Euler(60f, 15f, 10f),
                _ => Quaternion.Euler(30f, 40f, 30f),
            };
            var t = FingerJoint.Targets(Quaternion.identity, wanted);
            m_Links[0].xDrive = Make(t.x);
            m_Links[0].yDrive = Make(t.y);
            m_Links[0].zDrive = Make(t.z);
            for (var i = 0; i < 80; i++)
                yield return new WaitForFixedUpdate();
            var local = Quaternion.Inverse(m_Palm.transform.rotation) * m_Links[0].transform.rotation;
            Assert.That(Quaternion.Angle(local, wanted), Is.LessThan(1f));
        }

        [UnityTest]
        public IEnumerator FeedForward_FollowsAMovingFinger([Values(false, true)] bool feedForward)
        {
            // Prefab drive (stiffness 10, damping 1.5): without the speed fed forward the joint trails the finger by
            // damping / stiffness = 150 ms. With it (deg/s, like PhysicsHand) it must stay close.
            var link = m_Links[0];
            var previous = 0f;
            var worst = 0f;
            for (var i = 0; i < 144; i++)
            {
                var t = i * Time.fixedDeltaTime;
                var target = 40f + 35f * Mathf.Sin(t * 2f * Mathf.PI * 1.5f);
                var speed = i == 0 ? 0f : (target - previous) / Time.fixedDeltaTime;
                previous = target;
                link.xDrive = new ArticulationDrive
                {
                    driveType = ArticulationDriveType.Force, stiffness = 10f, damping = 1.5f, forceLimit = 2f,
                    target = target, targetVelocity = feedForward ? speed : 0f,
                };
                yield return new WaitForFixedUpdate();
                if (i < 48)
                    continue;
                var local = (Quaternion.Inverse(m_Palm.transform.rotation) * link.transform.rotation).eulerAngles.x;
                if (local > 180f)
                    local -= 360f;
                worst = Mathf.Max(worst, Mathf.Abs(local - target));
            }
            Debug.Log($"[FeedForward] {feedForward}: worst {worst:0.0} deg");
            if (feedForward)
                Assert.That(worst, Is.LessThan(6f));
        }

        [UnityTest]
        public IEnumerator Hinge_CurlsTowardsPalm_NotBackwards([Values(60f, -60f)] float degrees)
        {
            // Prefab hinge (middle phalanx): flexion only, -5..105 deg. A tracked curl (+X) is reached; a backwards
            // bend stops at the limit.
            var link = m_Links[0];
            link.jointType = ArticulationJointType.RevoluteJoint;
            link.twistLock = ArticulationDofLock.LimitedMotion;
            var t = FingerJoint.Targets(Quaternion.identity, Quaternion.Euler(degrees, 0f, 0f));
            var drive = Make(t.x);
            drive.lowerLimit = -5f;
            drive.upperLimit = 105f;
            link.xDrive = drive;
            for (var i = 0; i < 80; i++)
                yield return new WaitForFixedUpdate();
            var local = (Quaternion.Inverse(m_Palm.transform.rotation) * link.transform.rotation).eulerAngles.x;
            if (local > 180f)
                local -= 360f;
            Assert.That(local, Is.EqualTo(degrees > 0f ? degrees : -5f).Within(3f));
        }

        [UnityTest]
        public IEnumerator Blocked_StaysInOnePiece()
        {
            // A wall in the way of the bend: the finger stops on it, the phalanges stay together.
            m_Wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            m_Wall.transform.localScale = new Vector3(0.2f, 0.2f, 0.01f);
            m_Wall.transform.position = new Vector3(0f, 1.07f, 0.03f);
            Bend(60f);
            var worst = 0f;
            for (var i = 0; i < 60; i++)
            {
                yield return new WaitForFixedUpdate();
                worst = Mathf.Max(worst, WorstGap());
            }
            Assert.That(worst, Is.LessThan(0.002f), $"phalanges came apart by {worst * 1000f:0.0} mm");
            var wallSide = m_Wall.transform.position.z - 0.005f - k_Radius;
            foreach (var link in m_Links)
                Assert.That(link.transform.position.z, Is.LessThan(wallSide + 0.004f), "stopped by the wall, not through it");
        }
    }
}
