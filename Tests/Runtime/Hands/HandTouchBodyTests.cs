using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.XR.Hands;

namespace Evaveo.MRKit.Hands.Tests
{
    /// <summary>
    /// The physical catch without a headset: two DYNAMIC "fingers" (solid capsules driven towards their tracked
    /// targets by <see cref="BoneDrive"/>, like PhysicsHand) close on a food-sized box resting on a floor, lift,
    /// then open. The targets go INTO the box (a real hand squeezes): the fingers must stop on its surface and
    /// carry it by pressure and friction alone (no parenting), steadily despite tracking noise, and drop it on opening.
    /// </summary>
    public class HandTouchBodyTests
    {
        GameObject m_Settings;
        GameObject m_Thumb;
        GameObject m_Finger;
        GameObject m_Food;
        GameObject m_Floor;
        PhysicsMaterial m_Grip;

        const float k_Half = 0.025f;   // Food: 5 cm box.
        const float k_Radius = 0.009f;

        GameObject Finger(string name, HandPartKind kind, float x)
        {
            var go = new GameObject(name) { layer = LayerMask.NameToLayer("Hands") };
            go.transform.position = new Vector3(x, k_Half, 0f);
            var body = go.AddComponent<Rigidbody>();
            body.useGravity = false;
            body.mass = 0.05f;
            body.solverIterations = 20;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            var capsule = go.AddComponent<CapsuleCollider>();
            capsule.direction = 2;   // Along Z, flat against the box side.
            capsule.radius = k_Radius;
            capsule.height = 0.05f;
            capsule.sharedMaterial = m_Grip;
            var part = go.AddComponent<HandPart>();
            part.Hand = Handedness.Right;
            part.Kind = kind;
            part.Palm = go.transform;
            return go;
        }

        [SetUp]
        public void SetUp()
        {
            Assert.That(LayerMask.NameToLayer("Hands"), Is.GreaterThanOrEqualTo(0), "layer Hands");
            m_Grip = new PhysicsMaterial("Grip") { staticFriction = 1.5f, dynamicFriction = 1.2f, frictionCombine = PhysicsMaterialCombine.Maximum };
            m_Settings = new GameObject("Physics Hands");
            m_Settings.AddComponent<PhysicsHands>();

            m_Floor = new GameObject("Floor");
            m_Floor.AddComponent<BoxCollider>().size = new Vector3(5f, 0.02f, 5f);
            m_Floor.transform.position = new Vector3(0f, -0.01f, 0f);

            m_Food = new GameObject("Food");
            m_Food.transform.position = new Vector3(0f, k_Half, 0f);
            m_Food.AddComponent<BoxCollider>().size = Vector3.one * 2f * k_Half;
            var body = m_Food.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            m_Food.AddComponent<HandTouchBody>();

            // One fixture instance runs every test: reset what a previous test moved.
            m_Noise = 0f;
            m_Held.Clear();
            m_ThumbTarget = new Vector3(0.2f, k_Half, 0f);
            m_FingerTarget = new Vector3(-0.2f, k_Half, 0f);
            m_Thumb = Finger("Thumb", HandPartKind.Thumb, 0.2f);
            m_Finger = Finger("Index", HandPartKind.Finger, -0.2f);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in new[] { m_Settings, m_Thumb, m_Finger, m_Food, m_Floor })
                Object.Destroy(go);
        }

        /// <summary>Moves both fingers a little each physics step, like a real hand does.</summary>
        /// <summary>Tracking noise added to every finger position, m (0 = perfect tracking).</summary>
        float m_Noise;

        Vector3 Shake() => m_Noise > 0f ? Random.insideUnitSphere * m_Noise : Vector3.zero;

        Vector3 m_ThumbTarget = new(0.2f, k_Half, 0f);
        Vector3 m_FingerTarget = new(-0.2f, k_Half, 0f);
        readonly System.Collections.Generic.List<Vector3> m_Held = new();

        static void Drive(Rigidbody body, Vector3 target) =>
            BoneDrive.Step(body, new Pose(target, Quaternion.identity), Time.fixedDeltaTime, 4f, 50f, 0.12f);

        IEnumerator Fingers(float gap, float height, int steps)
        {
            var thumb = m_Thumb.GetComponent<Rigidbody>();
            var finger = m_Finger.GetComponent<Rigidbody>();
            for (var i = 1; i <= steps; i++)
            {
                var t = i / (float)steps;
                m_ThumbTarget = Vector3.Lerp(m_ThumbTarget, new Vector3(gap, height, 0f), t);
                m_FingerTarget = Vector3.Lerp(m_FingerTarget, new Vector3(-gap, height, 0f), t);
                Drive(thumb, m_ThumbTarget + Shake());
                Drive(finger, m_FingerTarget + Shake());
                yield return new WaitForFixedUpdate();
                m_Held.Add(m_Food.transform.position - (thumb.position + finger.position) / 2f);
            }
        }

        [UnityTest]
        public IEnumerator Squeezed_WithShakyTracking_IsStillCarried()
        {
            m_Noise = 0.0015f;   // Quest hand tracking jitters by a millimetre or two.
            Random.InitState(7);
            var gap = k_Half + k_Radius - 0.01f;   // Targets 1 cm inside the box: a real squeeze.
            yield return Fingers(gap, k_Half, 30);
            yield return Fingers(gap, k_Half + 0.15f, 60);
            m_Held.Clear();
            yield return Fingers(gap, k_Half + 0.15f, 60);
            Assert.That(m_Food.transform.position.y, Is.GreaterThan(k_Half + 0.1f), "still between the fingers despite the jitter");
            // Steady in the hand: the box hardly moves relative to the fingers while held still.
            var mean = Vector3.zero;
            foreach (var p in m_Held) mean += p;
            mean /= m_Held.Count;
            var worst = 0f;
            foreach (var p in m_Held) worst = Mathf.Max(worst, (p - mean).magnitude);
            Assert.That(worst, Is.LessThan(0.003f), $"trembles {worst * 1000f:0.0} mm in the hand");
        }

        [UnityTest]
        public IEnumerator Squeezed_IsCarriedByFriction_ThenFalls()
        {
            var touch = m_Food.GetComponent<HandTouchBody>();
            var taken = false;
            touch.Taken += _ => taken = true;

            // Close: each finger presses 3 mm into the box side.
            var gap = k_Half + k_Radius - 0.01f;
            yield return Fingers(gap, k_Half, 30);
            Assert.IsTrue(touch.IsLoose, "touched by the fingers: a physics object now");

            // Lift 15 cm, slowly.
            yield return Fingers(gap, k_Half + 0.15f, 60);
            yield return Fingers(gap, k_Half + 0.15f, 10);
            Assert.That(m_Food.transform.position.y, Is.GreaterThan(k_Half + 0.1f), "carried up between the fingers");
            Assert.IsNull(m_Food.transform.parent, "never parented to the hand");
            Assert.IsFalse(m_Food.GetComponent<Rigidbody>().isKinematic, "still a physics object while held");
            var thumbBody = m_Thumb.GetComponent<Rigidbody>();
            Assert.That(thumbBody.position.x, Is.GreaterThan(k_Half + k_Radius - 0.003f), "the finger stays on the surface, not inside");
            yield return null;
            Assert.IsTrue(taken, "left its spot: taken");

            // Open: it falls.
            yield return Fingers(0.15f, k_Half + 0.15f, 10);
            for (var i = 0; i < 60; i++)
                yield return new WaitForFixedUpdate();
            Assert.That(m_Food.transform.position.y, Is.LessThan(k_Half + 0.02f), "fell back to the floor");
        }

        [UnityTest]
        public IEnumerator Nudged_GoesBackToItsSpot()
        {
            var touch = m_Food.GetComponent<HandTouchBody>();
            // One finger brushes the side, then leaves.
            yield return Fingers(0.2f, k_Half, 1);
            var finger = m_Finger.GetComponent<Rigidbody>();
            for (var i = 1; i <= 20; i++)
            {
                Drive(finger, Vector3.Lerp(new Vector3(-0.2f, k_Half, 0f), new Vector3(-k_Half - k_Radius + 0.002f, k_Half, 0f), i / 20f));
                yield return new WaitForFixedUpdate();
            }
            for (var i = 0; i < 3; i++)   // The overlap check sees the finger's new place one step later.
                yield return new WaitForFixedUpdate();
            Assert.IsTrue(touch.IsLoose);
            for (var end = Time.time + 3f; Time.time < end && touch.IsLoose;)
            {
                Drive(finger, new Vector3(-0.3f, k_Half, 0f));
                yield return new WaitForFixedUpdate();
            }
            Assert.IsFalse(touch.IsLoose, "settled without leaving its spot: back to rest");
            Assert.That(Vector3.Distance(m_Food.transform.position, new Vector3(0f, k_Half, 0f)), Is.LessThan(0.001f));
        }
    }
}
