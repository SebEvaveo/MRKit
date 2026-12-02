using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Evaveo.MRKit.Hands.Tests
{
    /// <summary>
    /// Articulated fingers (spherical joints, PhysicsHand's drive settings) squeeze a box, targets past the contact
    /// like a real hand going through the object, with the tracking noise of a Quest (palm and every joint), filtered
    /// like PhysicsHand filters it. By friction alone the box still dropped on some runs; with the grip assist
    /// (<see cref="HandTouchBody"/>) it must stay held, steady, and fall when the hand opens.
    /// </summary>
    public class ArticulatedGripTests
    {
        GameObject m_Palm, m_Box, m_Floor, m_Settings;
        float m_Bend;
        PhysicsMaterial m_Grip;

        ArticulationBody[] Finger(Transform palm, float x, HandPartKind kind)
        {
            var links = new ArticulationBody[3];
            var parent = palm;
            for (var i = 0; i < 3; i++)
            {
                var go = new GameObject("L" + i) { layer = LayerMask.NameToLayer("Hands") };
                go.transform.SetParent(parent, false);
                go.transform.localPosition = i == 0 ? new Vector3(x, 0.02f, 0f) : new Vector3(0f, 0.03f, 0f);
                var link = go.AddComponent<ArticulationBody>();
                link.useGravity = false;
                link.jointType = ArticulationJointType.SphericalJoint;
                link.twistLock = link.swingYLock = link.swingZLock = ArticulationDofLock.FreeMotion;
                link.matchAnchors = false;
                link.anchorRotation = link.parentAnchorRotation = Quaternion.identity;
                link.anchorPosition = Vector3.zero;
                link.parentAnchorPosition = go.transform.localPosition;
                link.solverIterations = 30;
                link.solverVelocityIterations = 10;
                link.mass = 0.05f;
                var shape = new GameObject("C") { layer = go.layer };
                shape.transform.SetParent(go.transform, false);
                shape.transform.localPosition = new Vector3(0f, 0.015f, 0f);
                var capsule = shape.AddComponent<CapsuleCollider>();
                capsule.radius = 0.009f;
                capsule.height = 0.048f;
                capsule.sharedMaterial = m_Grip;
                capsule.contactOffset = 0.002f;
                var part = shape.AddComponent<HandPart>();
                part.Hand = UnityEngine.XR.Hands.Handedness.Right;
                part.Kind = kind;
                part.Palm = palm;
                links[i] = link;
                parent = go.transform;
            }
            return links;
        }

        [TearDown]
        public void TearDown()
        {
            Object.Destroy(m_Palm);
            Object.Destroy(m_Box);
            Object.Destroy(m_Floor);
            Object.Destroy(m_Settings);
        }

        [UnityTest]
        public IEnumerator Squeezed_WithTrackingNoise_AssistedGripHolds_ThenLetsGo([Values(1, 2, 3, 4)] int seed)
        {
            Random.InitState(seed);
            m_Bend = 18f;
            m_Grip = new PhysicsMaterial("Grip") { staticFriction = 1.5f, dynamicFriction = 1.2f, frictionCombine = PhysicsMaterialCombine.Maximum };
            m_Settings = new GameObject("Physics Hands");
            m_Settings.AddComponent<PhysicsHands>();
            m_Floor = new GameObject("Floor");
            m_Floor.AddComponent<BoxCollider>().size = new Vector3(2f, 0.02f, 2f);
            m_Floor.transform.position = new Vector3(0f, 0.9f, 0f);

            // Palm DOWN, fingers hanging: once the hand opens nothing holds the box up any more.
            var home = new Vector3(0f, 1.3f, 0f);
            var homeRotation = Quaternion.Euler(0f, 0f, 180f);
            m_Palm = new GameObject("Palm") { layer = LayerMask.NameToLayer("Hands") };
            m_Palm.transform.SetPositionAndRotation(home, homeRotation);
            var root = m_Palm.AddComponent<ArticulationBody>();
            root.useGravity = false;
            root.mass = 0.05f;
            var a = Finger(m_Palm.transform, 0.034f, HandPartKind.Thumb);
            var b = Finger(m_Palm.transform, -0.034f, HandPartKind.Finger);

            m_Box = new GameObject("Box");
            m_Box.transform.position = home + homeRotation * new Vector3(0f, 0.075f, 0f);
            var box = m_Box.AddComponent<BoxCollider>();
            box.size = Vector3.one * 0.04f;
            box.sharedMaterial = m_Grip;
            box.contactOffset = 0.002f;
            var body = m_Box.AddComponent<Rigidbody>();
            body.mass = 0.1f;
            body.maxDepenetrationVelocity = 0.3f;
            body.solverIterations = 20;
            body.useGravity = false;
            body.isKinematic = true;   // At rest, like in a scene: the hand wakes it.
            var touch = m_Box.AddComponent<HandTouchBody>();

            var filters = new Dictionary<ArticulationBody, PoseFilter>();
            // Plain One Euro, as PhysicsHand runs it while something holds the fingers back (no lag compensation, no
            // prediction: measured here, they shook the squeezed box 8.8-11 mm).
            PoseFilter NewFilter() => new();
            var palmFilter = NewFilter();
            static ArticulationDrive D(float target) => new()
            {
                driveType = ArticulationDriveType.Force, stiffness = 3f, damping = 0.1f, forceLimit = 2f, target = target,
            };
            void Bend(ArticulationBody[] finger, float sign)
            {
                foreach (var link in finger)
                {
                    var noise = Random.insideUnitSphere * 3f;   // Degrees, each joint, each step.
                    var raw = Quaternion.Euler(noise.x, noise.y, sign * m_Bend + noise.z);
                    if (!filters.TryGetValue(link, out var filter))
                        filters[link] = filter = NewFilter();
                    var t = FingerJoint.Targets(Quaternion.identity, filter.Step(new Pose(Vector3.zero, raw), Time.fixedDeltaTime).rotation);
                    link.xDrive = D(t.x);
                    link.yDrive = D(t.y);
                    link.zDrive = D(t.z);
                }
            }
            void Step()
            {
                Bend(a, 1f);
                Bend(b, -1f);
                var palm = palmFilter.Step(new Pose(home + Random.insideUnitSphere * 0.0015f, homeRotation * Quaternion.Euler(Random.insideUnitSphere)), Time.fixedDeltaTime);
                (root.linearVelocity, root.angularVelocity) = BoneDrive.Velocities(root.transform.position, root.transform.rotation, palm,
                    Time.fixedDeltaTime, 4f, 50f);
            }

            for (var i = 0; i < 40; i++) { Step(); yield return new WaitForFixedUpdate(); }
            for (var i = 0; i < 40; i++) { Step(); yield return new WaitForFixedUpdate(); }

            var start = m_Box.transform.position - m_Palm.transform.position;
            var worst = 0f;
            var drops = 0;
            var wasAssisted = touch.IsAssisted;
            var previous = Quaternion.Inverse(m_Palm.transform.rotation) * start;
            var jump = 0f;
            var late = new List<Vector3>();
            for (var i = 0; i < 150; i++)
            {
                Step();
                yield return new WaitForFixedUpdate();
                var rel = Quaternion.Inverse(m_Palm.transform.rotation) * (m_Box.transform.position - m_Palm.transform.position);
                worst = Mathf.Max(worst, (m_Box.transform.position - m_Palm.transform.position - start).magnitude);
                jump = Mathf.Max(jump, (rel - previous).magnitude);
                previous = rel;
                if (i >= 75) late.Add(rel);
                if (wasAssisted && !touch.IsAssisted) drops++;
                wasAssisted = touch.IsAssisted;
            }
            var lateSpan = 0f;
            foreach (var p in late) foreach (var q in late) lateSpan = Mathf.Max(lateSpan, (p - q).magnitude);
            Debug.Log($"[GRIPTEST] seed {seed}: drift {worst * 1000f:0.0} mm, max jump/step {jump * 1000f:0.00} mm, span last second {lateSpan * 1000f:0.0} mm, along the fingers {Vector3.Dot(m_Box.transform.position - m_Palm.transform.position, m_Palm.transform.up) * 100f:0.0} cm, assist lost {drops}x");
            Assert.That(Vector3.Dot(m_Box.transform.position - m_Palm.transform.position, m_Palm.transform.up), Is.GreaterThan(0.02f), "still between the fingers");
            // Steady in the hand: it may settle once into the fingers at first, then must hardly move.
            Assert.That(lateSpan, Is.LessThan(0.003f), $"shakes {lateSpan * 1000f:0.0} mm in the hand");
            Assert.That(jump, Is.LessThan(0.002f), $"jumps {jump * 1000f:0.0} mm in one step");
            Assert.IsTrue(touch.IsAssisted, "grasped from both sides: assisted");

            // Open the hand: the assist lets go, the box falls.
            m_Bend = -15f;
            for (var i = 0; i < 60; i++) { Step(); yield return new WaitForFixedUpdate(); }
            Assert.IsFalse(touch.IsAssisted, "hand open: let go");
            Assert.That(m_Box.transform.position.y, Is.LessThan(1f), "fell to the floor");
        }
    }
}
