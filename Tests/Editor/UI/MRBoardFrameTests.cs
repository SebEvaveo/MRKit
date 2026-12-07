using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.UI.Tests
{
    public class MRBoardFrameTests
    {
        static readonly Vector3 k_Min = new(-0.8f, 0f, -0.5f);
        static readonly Vector3 k_Max = new(0.8f, 0.2f, 0.5f);

        [Test]
        public void EdgeFacesTheViewer()
        {
            var front = MRBoardFrame.FromBounds(k_Min, k_Max, new Vector3(0.1f, 1.5f, -2f));
            Assert.AreEqual(Vector3.back, front.Side);
            Assert.AreEqual(new Vector3(0f, 0.2f, -0.5f), front.Edge);
            Assert.AreEqual(0.8f, front.HalfWidth, 1e-5f);
            Assert.AreEqual(Vector3.right, front.Along, "vers la droite du visiteur placé en -z");

            var side = MRBoardFrame.FromBounds(k_Min, k_Max, new Vector3(3f, 1.5f, 0.2f));
            Assert.AreEqual(Vector3.right, side.Side);
            Assert.AreEqual(0.5f, side.HalfWidth, 1e-5f);
        }

        [Test]
        public void AnchoredFollowsTheTargetHeadingAndOffsetRoundTrips()
        {
            var rot = Quaternion.Euler(10f, 90f, 0f);   // cap 90° (le tangage est ignoré)
            MRPanelPlacement.Anchored(Vector3.zero, rot, new Vector3(0f, 0.1f, 1f), null, out var p, out var r);
            Assert.That(Vector3.Distance(p, new Vector3(1f, 0.1f, 0f)), Is.LessThan(1e-4f));
            Assert.That(Vector3.Angle(r * Vector3.up, Vector3.up), Is.LessThan(0.01f), "debout");
            var back = MRPanelPlacement.OffsetOf(Vector3.zero, rot, p);
            Assert.That(Vector3.Distance(back, new Vector3(0f, 0.1f, 1f)), Is.LessThan(1e-4f));

            MRPanelPlacement.Anchored(Vector3.zero, Quaternion.identity, Vector3.forward, Vector3.zero, out p, out r);
            Assert.That(Vector3.Angle(r * Vector3.forward, Vector3.forward), Is.LessThan(0.01f), "dos vers la tête");
        }
    }
}
