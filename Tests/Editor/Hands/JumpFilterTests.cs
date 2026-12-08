using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Hands.Tests
{
    public sealed class JumpFilterTests
    {
        const float k_Dt = 1f / 72f;

        [Test]
        public void FollowsANormalHand()
        {
            var filter = new JumpFilter(1.6f, 3);
            for (var i = 0; i < 20; i++)
                Assert.AreNotEqual(JumpFilter.State.Frozen, filter.Update(true, new Vector3(i * 0.005f, 0f, 0f), k_Dt));
            Assert.AreEqual(0.095f, filter.Position.x, 1e-5f);
        }

        [Test]
        public void LostTracking_HoldsTheLastPosition()
        {
            var filter = new JumpFilter(1.6f, 3);
            filter.Update(true, new Vector3(0.1f, 0f, 0f), k_Dt);
            Assert.AreEqual(JumpFilter.State.Frozen, filter.Update(false, new Vector3(5f, 0f, 0f), k_Dt));
            Assert.AreEqual(0.1f, filter.Position.x, 1e-6f);
        }

        [Test]
        public void AOneFrameJump_IsIgnoredAndTheTrackingCarriesOn()
        {
            var filter = new JumpFilter(1.6f, 3);
            filter.Update(true, Vector3.zero, k_Dt);
            Assert.AreEqual(JumpFilter.State.Frozen, filter.Update(true, new Vector3(0.3f, 0f, 0f), k_Dt));
            Assert.AreEqual(Vector3.zero, filter.Position);
            // Back where it was: one glitch frame, then steady again within the reacquire count.
            filter.Update(true, new Vector3(0.001f, 0f, 0f), k_Dt);
            filter.Update(true, new Vector3(0.002f, 0f, 0f), k_Dt);
            var state = filter.Update(true, new Vector3(0.003f, 0f, 0f), k_Dt);
            Assert.AreEqual(JumpFilter.State.Reacquired, state);
            Assert.IsFalse(filter.Jumped);
        }

        [Test]
        public void ComingBackElsewhere_IsReportedAsAJumpOnlyOnceSteady()
        {
            var filter = new JumpFilter(1.6f, 3);
            filter.Update(true, Vector3.zero, k_Dt);
            filter.Update(false, Vector3.zero, k_Dt);
            Assert.AreEqual(JumpFilter.State.Frozen, filter.Update(true, new Vector3(0.2f, 0f, 0f), k_Dt));
            Assert.AreEqual(JumpFilter.State.Frozen, filter.Update(true, new Vector3(0.2f, 0f, 0f), k_Dt));
            Assert.AreEqual(JumpFilter.State.Reacquired, filter.Update(true, new Vector3(0.2f, 0f, 0f), k_Dt));
            Assert.IsTrue(filter.Jumped);
            Assert.AreEqual(0.2f, filter.Position.x, 1e-6f);
        }
    }
}
