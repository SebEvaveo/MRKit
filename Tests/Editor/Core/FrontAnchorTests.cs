using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Core.Tests
{
    public class FrontAnchorTests
    {
        GameObject m_Go;

        [SetUp]
        public void SetUp() => m_Go = new GameObject("Anchor");

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(m_Go);

        [Test]
        public void FrontAnchor_PlacesAtDistanceAndHeight()
        {
            var anchor = new FrontAnchor(m_Go.transform, 0.7f, 0.8f);
            anchor.PlaceInFront(new Vector3(0f, 1.6f, 0f), Vector3.forward);
            Assert.AreSame(m_Go.transform, anchor.Anchor);
            Assert.That(Vector3.Distance(new Vector3(0f, 0.8f, 0.7f), m_Go.transform.position), Is.LessThan(1e-4f));
            Assert.That(Vector3.Distance(Vector3.back, m_Go.transform.forward), Is.LessThan(1e-4f), "tourné vers la tête");
        }

        [Test]
        public void FrontAnchor_IgnoresHeadPitch()
        {
            var anchor = new FrontAnchor(m_Go.transform, 1f, 0.75f);
            anchor.PlaceInFront(new Vector3(0f, 1.6f, 0f), new Vector3(1f, -1f, 0f));
            Assert.That(Vector3.Distance(new Vector3(1f, 0.75f, 0f), m_Go.transform.position), Is.LessThan(1e-4f));
            Assert.AreEqual(0f, m_Go.transform.forward.y, 1e-4f);
        }
    }
}
