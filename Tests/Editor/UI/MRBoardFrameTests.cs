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
        public void RotatedBoardIsMeasuredWithoutInflatedBounds()
        {
            var board = new GameObject("Board");
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);   // test : géométrie jetable, jamais en runtime
            try
            {
                ground.transform.SetParent(board.transform, false);
                ground.transform.localScale = new Vector3(1.6f, 0.02f, 1.6f);
                board.transform.rotation = Quaternion.Euler(0f, 45f, 0f);
                var frame = MRBoardFrame.Measure(board.transform, board.transform.position + board.transform.rotation * new Vector3(0f, 1.5f, -3f));
                Assert.AreEqual(0.8f, frame.HalfWidth, 1e-3f, "demi-largeur réelle, pas celle de la boîte monde (1,13)");
            }
            finally { Object.DestroyImmediate(board); }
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
