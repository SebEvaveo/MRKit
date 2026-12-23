using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Content.Tests
{
    /// <summary>Bulle au-dessus de la table : un des quatre côtés du plateau, jamais l'angle exact de la tête.</summary>
    public class GuideBubbleSideTests
    {
        static float YawFor(float boardYaw, Vector3? head)
        {
            var go = new GameObject("table");
            try
            {
                go.transform.rotation = Quaternion.Euler(0f, boardYaw, 0f);
                return Mathf.Repeat(GuideBubble.SideFacing(go.transform, head).eulerAngles.y + 0.01f, 360f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [TestCase(0f, -1f, 0f)]
        [TestCase(0.3f, -1f, 0f)]
        [TestCase(1f, 0.2f, 270f)]
        [TestCase(0f, 1f, 180f)]
        [TestCase(-1f, 0f, 90f)]
        public void FacesTheNearestSide(float x, float z, float yaw) =>
            Assert.AreEqual(yaw, YawFor(0f, new Vector3(x, 0.6f, z)), 0.1f);

        [Test]
        public void FollowsTheBoardHeading() => Assert.AreEqual(30f, YawFor(30f, new Vector3(0f, 0.6f, -1f)), 0.1f);

        [Test]
        public void WithoutHeadsetFacesTheFront() => Assert.AreEqual(45f, YawFor(45f, null), 0.1f);

        [TestCase(0.95f, 1.03f)]   // adulte debout
        [TestCase(0.60f, 0.84f)]   // enfant
        public void SitsJustAboveTheGuideHead(float eye, float bottom) =>
            Assert.AreEqual(bottom, GuideBubble.HeightOver(Vector3.zero, new Vector3(0f, 1.09f, 1.15f), new Vector3(0f, eye, -0.95f), 0.7f, 1.15f), 0.015f);

        [Test]
        public void StaysAtEyeLevelWhenTheGuideStandsAside() =>
            Assert.AreEqual(0.7f, GuideBubble.HeightOver(Vector3.zero, new Vector3(-1.15f, 1.09f, 0.1f), new Vector3(0f, 0.7f, -1.2f), 0.7f, 1.15f), 1e-4f);

        [Test]
        public void StaysAboveTheModelWhenTheGuideIsCloser() =>
            Assert.AreEqual(0.7f, GuideBubble.HeightOver(Vector3.zero, new Vector3(0f, 1f, -0.5f), new Vector3(0f, 0.9f, -1f), 0.7f, 1.15f), 1e-4f);
    }
}
