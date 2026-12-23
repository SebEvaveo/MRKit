using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.UI.Tests
{
    /// <summary>Laser on a pinched key: it ends where the hand aims, never on the key's centre.</summary>
    public class MRKeyHeldPointTests
    {
        MRKey m_Key;

        [SetUp]
        public void SetUp()
        {
            m_Key = Object.Instantiate(Resources.Load<MRKey>("PF_MRKey"));
            m_Key.Place(new Vector2(1f, 0.5f), new Vector2(0.2f, 0.1f));   // from x 0.9 to 1.1, y 0.45 to 0.55
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(m_Key.gameObject);

        static Ray At(float x, float y) => new(new Vector3(x, y, -1f), Vector3.forward);

        [Test]
        public void EndsOnTheAimedPointNotTheCentre()
        {
            var held = m_Key.HeldPoint(At(1.07f, 0.47f));
            Assert.IsTrue(held.HasValue);
            Assert.AreEqual(1.07f, held.Value.x, 1e-4f);
            Assert.AreEqual(0.47f, held.Value.y, 1e-4f);
        }

        [Test]
        public void SlippingJustOffStaysOnTheEdge() =>
            Assert.AreEqual(1.1f, m_Key.HeldPoint(At(1.12f, 0.5f)).Value.x, 1e-4f);

        [Test]
        public void LeavingForGoodFreesTheLaser() => Assert.IsNull(m_Key.HeldPoint(At(1.3f, 0.5f)));

        [Test]
        public void AimingAwayFreesTheLaser() =>
            Assert.IsNull(m_Key.HeldPoint(new Ray(new Vector3(1f, 0.5f, -1f), Vector3.back)));
    }
}
