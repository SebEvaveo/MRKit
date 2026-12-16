using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Poi.Tests
{
    public sealed class PoiPathLayoutTests
    {
        readonly List<PoiPathLayout.Dash> m_Dashes = new();

        [Test]
        public void DashesStayClearOfBothEnds()
        {
            PoiPathLayout.Dashes(Vector3.zero, new Vector3(1f, 0f, 0f), 0.1f, 0.05f, 0.2f, m_Dashes);
            Assert.That(m_Dashes.Count, Is.GreaterThan(0));
            foreach (var d in m_Dashes)
            {
                Assert.That(d.Center.x - 0.025f, Is.GreaterThanOrEqualTo(0.2f - 1e-5f));
                Assert.That(d.Center.x + 0.025f, Is.LessThanOrEqualTo(0.8f + 1e-5f));
            }
        }

        [Test]
        public void DashesAreEvenlySpacedAndCentred()
        {
            PoiPathLayout.Dashes(Vector3.zero, new Vector3(0f, 0f, 1f), 0.1f, 0.05f, 0f, m_Dashes);
            Assert.AreEqual(10, m_Dashes.Count);
            for (var i = 1; i < m_Dashes.Count; i++)
                Assert.AreEqual(0.1f, m_Dashes[i].Center.z - m_Dashes[i - 1].Center.z, 1e-5f);
            var first = m_Dashes[0].Center.z - 0.025f;
            var last = 1f - (m_Dashes[m_Dashes.Count - 1].Center.z + 0.025f);
            Assert.AreEqual(first, last, 1e-5f);
        }

        [Test]
        public void DirectionIsHorizontalAndTowardsTheEnd()
        {
            PoiPathLayout.Dashes(new Vector3(0f, 0f, 0f), new Vector3(-1f, 0.3f, 0f), 0.1f, 0.05f, 0f, m_Dashes);
            Assert.That(m_Dashes.Count, Is.GreaterThan(0));
            Assert.AreEqual(-1f, m_Dashes[0].Direction.x, 1e-5f);
            Assert.AreEqual(0f, m_Dashes[0].Direction.y, 1e-5f);
        }

        [Test]
        public void NoGapAtABendEnd()
        {
            // Gap only at the start: the last dash reaches the end of the segment (a bend the route goes through).
            PoiPathLayout.Dashes(Vector3.zero, new Vector3(1f, 0f, 0f), 0.1f, 0.05f, 0.2f, 0f, m_Dashes);
            Assert.That(m_Dashes.Count, Is.GreaterThan(0));
            Assert.That(m_Dashes[0].Center.x, Is.GreaterThanOrEqualTo(0.2f + 0.025f - 1e-4f));
            Assert.That(m_Dashes[m_Dashes.Count - 1].Center.x, Is.GreaterThan(0.9f));
        }

        [Test]
        public void TooShortSegmentHasNoDash()
        {
            PoiPathLayout.Dashes(Vector3.zero, new Vector3(0.1f, 0f, 0f), 0.1f, 0.05f, 0.04f, m_Dashes);
            Assert.AreEqual(0, m_Dashes.Count);
            PoiPathLayout.Dashes(Vector3.zero, Vector3.zero, 0.1f, 0.05f, 0f, m_Dashes);
            Assert.AreEqual(0, m_Dashes.Count);
        }
    }
}
