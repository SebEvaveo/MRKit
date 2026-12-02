using NUnit.Framework;

namespace Evaveo.MRKit.Table.Tests
{
    public class TouchSurfaceTests
    {
        [Test]
        public void ATipBelowTheSurface_PullsItDownAtOnce()
        {
            var s = new TouchSurface();
            Assert.AreEqual(-0.02f, s.Observe(-0.02f, 0.016f), 1e-6f);
        }

        [Test]
        public void AFingerRestingAboveTheBoard_LiftsTheSurfaceToIt()
        {
            // Board shown 2 cm under the real table: the finger laid flat stays at +0.02.
            var s = new TouchSurface { Relax = 0.01f };
            for (var i = 0; i < 300; i++) s.Observe(0.02f, 0.016f);
            Assert.AreEqual(0.02f, s.Height, 1e-5f);
        }

        [Test]
        public void AHoveringHand_TeachesNothing()
        {
            var s = new TouchSurface();
            for (var i = 0; i < 300; i++) s.Observe(0.15f, 0.016f);
            Assert.AreEqual(0f, s.Height, 1e-6f);
        }

        [Test]
        public void TheSurfaceStaysWithinItsBounds_AndIgnoresNaN()
        {
            var s = new TouchSurface { Min = -0.05f };
            s.Observe(-0.5f, 0.016f);
            Assert.AreEqual(-0.05f, s.Height, 1e-6f);
            s.Observe(float.NaN, 0.016f);
            Assert.AreEqual(-0.05f, s.Height, 1e-6f);
            Assert.AreEqual(0.06f, s.Contact(0.01f), 1e-6f);
        }
    }
}
