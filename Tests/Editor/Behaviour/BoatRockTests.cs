using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour.Tests
{
    public sealed class BoatRockTests
    {
        static readonly Vector2 Roll = new Vector2(3f, 4.2f), Pitch = new Vector2(1.2f, 5.7f);

        [Test]
        public void RestsAtTimeZeroAndNeverTurnsTheHeading()
        {
            Assert.AreEqual(Vector3.zero, BoatRock.Angles(0f, BoatRock.Axis.X, Roll, Pitch));
            for (var t = 0f; t < 30f; t += 0.37f)
                Assert.AreEqual(0f, BoatRock.Angles(t, BoatRock.Axis.Z, Roll, Pitch).y);
        }

        [Test]
        public void StaysWithinItsAmplitudes()
        {
            for (var t = 0f; t < 30f; t += 0.11f)
            {
                var a = BoatRock.Angles(t, BoatRock.Axis.X, Roll, Pitch);
                Assert.LessOrEqual(Mathf.Abs(a.x), 3f + 1e-4f);
                Assert.LessOrEqual(Mathf.Abs(a.z), 1.2f + 1e-4f);
            }
        }

        [Test]
        public void RollTurnsAroundTheLengthAxis()
        {
            var t = 4.2f / 4f;                                             // quart de periode du roulis : maximum
            Assert.AreEqual(3f, BoatRock.Angles(t, BoatRock.Axis.X, Roll, Pitch).x, 1e-4f);
            Assert.AreEqual(3f, BoatRock.Angles(t, BoatRock.Axis.Z, Roll, Pitch).z, 1e-4f);
        }

        [Test]
        public void ZeroPeriodMeansNoMotion()
        {
            Assert.AreEqual(Vector3.zero, BoatRock.Angles(1.7f, BoatRock.Axis.X, new Vector2(3f, 0f), new Vector2(1f, 0f)));
        }
    }
}
