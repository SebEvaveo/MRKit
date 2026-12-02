using NUnit.Framework;

namespace Evaveo.MRKit.Hands.Tests
{
    public class SettleTimerTests
    {
        [Test]
        public void Settle_NeedsStillAndUntouchedLongEnough()
        {
            var timer = new SettleTimer { SettleSpeed = 0.05f, SettleTime = 0.3f, UntouchedTime = 0.2f };
            Assert.IsFalse(timer.Step(0.01f, 0.1f, 0.2f));   // Still touched.
            Assert.IsFalse(timer.Step(0.01f, 1f, 0.2f));
            Assert.IsFalse(timer.Step(1f, 1f, 0.2f));        // Moving again: starts over.
            Assert.IsFalse(timer.Step(0.01f, 1f, 0.2f));
            Assert.IsTrue(timer.Step(0.01f, 1f, 0.2f));
        }
    }

    public class FingerJointClampTests
    {
        [Test]
        public void Clamp_KeepsTargetsInsideTheAnatomicalRange()
        {
            // Middle phalanx: flexion -5..110, the other axes locked. Hyperextension, roll and side bend are refused.
            var t = FingerJoint.Clamp(new UnityEngine.Vector3(-40f, 12f, 30f),
                UnityEngine.ArticulationDofLock.LimitedMotion, new UnityEngine.Vector2(-5f, 110f),
                UnityEngine.ArticulationDofLock.LockedMotion, default,
                UnityEngine.ArticulationDofLock.LockedMotion, default);
            Assert.AreEqual(new UnityEngine.Vector3(-5f, 0f, 0f), t);
            var free = FingerJoint.Clamp(new UnityEngine.Vector3(70f, 12f, -30f),
                UnityEngine.ArticulationDofLock.LimitedMotion, new UnityEngine.Vector2(-5f, 110f),
                UnityEngine.ArticulationDofLock.LimitedMotion, new UnityEngine.Vector2(-20f, 20f),
                UnityEngine.ArticulationDofLock.FreeMotion, default);
            Assert.AreEqual(new UnityEngine.Vector3(70f, 12f, -30f), free);
        }
    }
}
