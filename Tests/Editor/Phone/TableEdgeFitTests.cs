using System.Collections.Generic;
using Evaveo.MRKit.Phone;
using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Phone.Tests
{
    public class TableEdgeFitTests
    {
        // Table 1,2 m × 0,8 m à 0,75 m de haut, tournée de 30°, centrée en (0,5 ; 1) ; plus du sol et du bruit.
        static List<Vector3> Scene(out Quaternion rot)
        {
            rot = Quaternion.Euler(0f, 30f, 0f);
            var rng = new System.Random(1);
            var pts = new List<Vector3>();
            for (var i = 0; i < 3000; i++)
            {
                var local = new Vector3((float)rng.NextDouble() * 1.2f - 0.6f, 0f, (float)rng.NextDouble() * 0.8f - 0.4f);
                var p = new Vector3(0.5f, 0.75f + ((float)rng.NextDouble() - 0.5f) * 0.008f, 1f) + rot * local;
                pts.Add(p);
            }
            for (var i = 0; i < 1500; i++)
                pts.Add(new Vector3((float)rng.NextDouble() * 4f - 2f, 0f, (float)rng.NextDouble() * 4f - 1f));
            return pts;
        }

        [Test]
        public void Fit_FindsHeightSizeAndCentre()
        {
            Assert.IsTrue(TableEdgeFit.Fit(Scene(out _), 0.02f, 200, out var r));
            Assert.AreEqual(0.75f, r.Center.y, 0.005f);
            Assert.AreEqual(0.5f, r.Center.x, 0.03f);
            Assert.AreEqual(1f, r.Center.z, 0.03f);
            var big = Mathf.Max(r.HalfSize.x, r.HalfSize.y) * 2f;
            var small = Mathf.Min(r.HalfSize.x, r.HalfSize.y) * 2f;
            Assert.AreEqual(1.2f, big, 0.04f);
            Assert.AreEqual(0.8f, small, 0.04f);
        }

        [Test]
        public void Fit_RectangleFollowsTableHeading()
        {
            TableEdgeFit.Fit(Scene(out var rot), 0.02f, 200, out var r);
            var axis = Quaternion.Euler(0f, r.Yaw, 0f) * Vector3.right;
            var tableLong = rot * Vector3.right;
            var tableShort = rot * Vector3.forward;
            var aligned = Mathf.Max(Mathf.Abs(Vector3.Dot(axis, tableLong)), Mathf.Abs(Vector3.Dot(axis, tableShort)));
            Assert.Greater(aligned, 0.995f);
        }

        [Test]
        public void Fit_FailsWithTooFewPoints()
        {
            Assert.IsFalse(TableEdgeFit.Fit(new List<Vector3> { Vector3.zero, Vector3.one }, 0.02f, 200, out _));
        }

        [Test]
        public void Snap_PicksNearCornerOnly()
        {
            var r = new TableRect { Center = Vector3.zero, Yaw = 0f, HalfSize = new Vector2(0.5f, 0.3f) };
            var s = TableEdgeFit.Snap(new Vector3(0.47f, 0f, 0.33f), r, 0.07f, out var snapped);
            Assert.IsTrue(snapped);
            Assert.AreEqual(0.5f, s.x, 1e-4f);
            Assert.AreEqual(0.3f, s.z, 1e-4f);
            TableEdgeFit.Snap(new Vector3(0f, 0f, 0f), r, 0.07f, out snapped);
            Assert.IsFalse(snapped);
        }

        [Test]
        public void PoseFromEdge_FacesAwayFromViewer_CentredOnProposal()
        {
            var r = new TableRect { Center = new Vector3(0f, 0.7f, 1f), Yaw = 0f, HalfSize = new Vector2(0.6f, 0.4f) };
            var a = new Vector3(0.6f, 0.7f, 0.6f);
            var b = new Vector3(-0.6f, 0.7f, 0.6f);
            var pose = TableEdgeFit.PoseFromEdge(a, b, new Vector3(0f, 1.4f, 0f), r, 0.3f);
            Assert.Greater(Vector3.Dot(pose.forward, Vector3.forward), 0.999f);
            Assert.AreEqual(1f, pose.position.z, 1e-3f);
        }

        [Test]
        public void PoseFromEdge_WithoutProposal_InsetsFromEdge()
        {
            var pose = TableEdgeFit.PoseFromEdge(new Vector3(-0.5f, 0.7f, 1f), new Vector3(0.5f, 0.7f, 1f), Vector3.zero, null, 0.3f);
            Assert.AreEqual(1.3f, pose.position.z, 1e-3f);
            Assert.Greater(Vector3.Dot(pose.forward, Vector3.forward), 0.999f);
        }

        [Test]
        public void Guide_ShowsEdgesThenSecondCornerMessages()
        {
            var g = new PhoneTableGuide();
            g.Tick(0.1f, new PhoneScanInput { CameraGranted = true, Tracking = true, PlaneFound = true, Proposal = true });
            Assert.AreEqual("phone.edges", g.MessageKey);
            g.Tick(0.1f, new PhoneScanInput { CameraGranted = true, Tracking = true, PlaneFound = true, Proposal = true, CornerPending = true });
            Assert.AreEqual("phone.corner2", g.MessageKey);
        }
    }
}
