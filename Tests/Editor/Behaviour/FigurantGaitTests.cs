using NUnit.Framework;

namespace Evaveo.MRKit.Behaviour.Tests
{
    public sealed class FigurantGaitTests
    {
        [Test]
        public void StandsStillAtRestOnFootContact()
        {
            var g = FigurantGait.Default;
            var (lift, roll, pitch) = g.Pose(0f, 1f, 0f);
            Assert.AreEqual(0f, lift, 1e-6f);
            Assert.AreEqual(0f, roll, 1e-6f);
            Assert.AreEqual(g.Lean, pitch, 1e-6f);
        }

        [Test]
        public void BobsOncePerStepAndSwaysToAlternateSides()
        {
            var g = FigurantGait.Default;
            Assert.AreEqual(g.Bob, g.Pose(0.5f, 1f, 0f).lift, 1e-6f);
            Assert.AreEqual(g.Pose(0.5f, 1f, 0f).lift, g.Pose(1.5f, 1f, 0f).lift, 1e-6f);
            Assert.Greater(g.Pose(0.5f, 1f, 0f).roll, 0f);
            Assert.Less(g.Pose(1.5f, 1f, 0f).roll, 0f);
        }

        [Test]
        public void OnlyBreathesWhenStopped()
        {
            var g = FigurantGait.Default;
            var (lift, roll, pitch) = g.Pose(0.5f, 0f, g.BreathPeriod * 0.5f);
            Assert.AreEqual(g.Breath, lift, 1e-6f);
            Assert.AreEqual(0f, roll, 1e-6f);
            Assert.AreEqual(0f, pitch, 1e-6f);
        }

        [Test]
        public void StepRateFollowsSpeed()
        {
            var g = FigurantGait.Default;
            Assert.AreEqual(1.5f, g.StepRate(0.6f), 1e-5f);
            Assert.AreEqual(0f, g.StepRate(-1f), 1e-6f);
        }
    }
}
