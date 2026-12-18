using NUnit.Framework;

namespace Evaveo.MRKit.Diorama.Tests
{
    public class OrbitClockTests
    {
        [Test]
        public void Compress_ReferenceGivesReferenceDuration()
        {
            Assert.AreEqual(20.0, OrbitClock.Compress(365.25, 365.25, 20, 0.5), 1e-9);
        }

        [Test]
        public void Compress_SquareRootKeepsOrderAndShrinksGaps()
        {
            double mercury = OrbitClock.Compress(87.97, 365.25, 20, 0.5);
            double neptune = OrbitClock.Compress(60189, 365.25, 20, 0.5);
            Assert.Less(mercury, 20.0);
            Assert.Greater(neptune, 20.0);
            Assert.AreEqual(System.Math.Sqrt(60189 / 87.97), neptune / mercury, 1e-6);
        }

        [Test]
        public void Compress_KeepsRetrogradeSign_AndZeroMeansStill()
        {
            Assert.Less(OrbitClock.Compress(-5832.5, 23.93, 4, 0.5), 0);
            Assert.AreEqual(0.0, OrbitClock.Compress(0, 23.93, 4, 0.5));
        }

        [Test]
        public void Angle_WrapsEveryPeriod()
        {
            Assert.AreEqual(90f, OrbitClock.Angle(5, 20), 1e-4f);
            Assert.AreEqual(90f, OrbitClock.Angle(25, 20), 1e-4f);
            Assert.AreEqual(0f, OrbitClock.Angle(1e9, 0), 1e-4f);
        }
    }
}
