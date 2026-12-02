using NUnit.Framework;

namespace Evaveo.MRKit.Hands.Tests
{
    public class GraspLatchTests
    {
        const float k_Dt = 1f / 72f;
        static int Bits(params HandPartKind[] kinds)
        {
            var bits = 0;
            foreach (var kind in kinds)
                bits |= 1 << (int)kind;
            return bits;
        }

        [Test]
        public void Opposing_NeedsAFingerAndTheThumbOrThePalm()
        {
            Assert.IsTrue(GraspLatch.Opposing(Bits(HandPartKind.Thumb, HandPartKind.Finger)), "pinch");
            Assert.IsTrue(GraspLatch.Opposing(Bits(HandPartKind.Palm, HandPartKind.Finger)), "whole hand");
            Assert.IsFalse(GraspLatch.Opposing(Bits(HandPartKind.Finger)), "one finger pushing");
            Assert.IsFalse(GraspLatch.Opposing(Bits(HandPartKind.Thumb, HandPartKind.Palm)), "no finger opposite");
            Assert.IsFalse(GraspLatch.Opposing(0));
        }

        [Test]
        public void Grasps_AfterGraspTime_AndKeepsItThroughFlicker()
        {
            var latch = new GraspLatch { GraspTime = 0.05f, ReleaseTime = 0.12f };
            Assert.IsFalse(latch.Step(true, k_Dt));
            Assert.IsFalse(latch.Step(true, k_Dt));
            Assert.IsFalse(latch.Step(true, k_Dt));
            Assert.IsTrue(latch.Step(true, k_Dt), "4 steps = 55 ms");
            for (var i = 0; i < 5; i++)
                Assert.IsTrue(latch.Step(false, k_Dt), "a contact lost for a few steps: still held");
            Assert.IsTrue(latch.Step(true, k_Dt));
            for (var i = 0; i < 9; i++)   // 9 x 1/72 = 0.125 s
                latch.Step(false, k_Dt);
            Assert.IsFalse(latch.Held, "open for 0.12 s: let go");
        }

        [Test]
        public void BriefTouch_IsNotAGrasp()
        {
            var latch = new GraspLatch { GraspTime = 0.05f };
            latch.Step(true, k_Dt);
            latch.Step(true, k_Dt);
            latch.Step(false, k_Dt);
            latch.Step(true, k_Dt);
            Assert.IsFalse(latch.Held);
        }
    }
}
