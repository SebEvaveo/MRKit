using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour.Tests
{
    public sealed class BirdOrbitTests
    {
        static BirdOrbit Orbit(float omega) => new BirdOrbit
        {
            Center = new Vector3(1f, 0f, 2f), Radius = 0.5f, Ellipse = 1f, Height = 0.2f, Bob = 0f, Omega = omega,
        };

        [Test]
        public void StaysOnItsCircle()
        {
            var o = Orbit(1.3f);
            for (var t = 0f; t < 10f; t += 0.7f)
            {
                var p = o.PositionAt(t);
                Assert.AreEqual(0.2f, p.y, 1e-5f);
                Assert.AreEqual(0.5f, Vector2.Distance(new Vector2(p.x, p.z), new Vector2(1f, 2f)), 1e-5f);
            }
        }

        [Test]
        public void VelocityIsTheDerivative()
        {
            var o = Orbit(0.8f);
            o.Bob = 0.05f; o.Ellipse = 0.8f; o.Phase = 1f;
            const float t = 2.3f, h = 1e-3f;
            var numeric = (o.PositionAt(t + h) - o.PositionAt(t - h)) / (2f * h);
            Assert.Less((numeric - o.VelocityAt(t)).magnitude, 1e-3f);
        }

        [Test]
        public void FacesWhereItFlies()
        {
            foreach (var omega in new[] { 1f, -1f })
            {
                var o = Orbit(omega);
                var forward = o.RotationAt(1f, 0f) * Vector3.forward;
                Assert.Greater(Vector3.Dot(forward, o.VelocityAt(1f).normalized), 0.999f);
            }
        }
    }
}
