using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Core.Tests
{
    public sealed class GeometryAndHistoryTests
    {
        [Serializable]
        sealed class Doc
        {
            public int Value;
        }

        [Test]
        public void Triangulate_Square_GivesTwoTriangles()
        {
            var square = new List<Vector2> { new(0, 0), new(1, 0), new(1, 1), new(0, 1) };
            Assert.AreEqual(6, Geometry2D.Triangulate(square).Count);
            Assert.AreEqual(1f, Mathf.Abs(Geometry2D.SignedArea(square)), 1e-5f);
            Assert.IsTrue(Geometry2D.InsidePolygon(square, new Vector2(0.5f, 0.5f)));
        }

        [Test]
        public void CleanStroke_KeepsBothEnds()
        {
            var raw = new List<Vector2> { new(0, 0), new(0.5f, 0.01f), new(1, 0) };
            var clean = Geometry2D.CleanStroke(raw, 0.1f, 2, 0.02f);
            Assert.AreEqual(raw[0], clean[0]);
            Assert.AreEqual(raw[^1], clean[^1]);
        }

        [Test]
        public void History_GestureIsOneStep_AndNoChangeIsNoStep()
        {
            var history = new SnapshotHistory<Doc>();
            history.Commit(d => { });
            Assert.IsFalse(history.CanUndo);
            history.Begin();
            history.Live(d => d.Value = 1);
            history.Live(d => d.Value = 2);
            history.End();
            Assert.IsTrue(history.Undo());
            Assert.AreEqual(0, history.State.Value);
            Assert.IsTrue(history.Redo());
            Assert.AreEqual(2, history.State.Value);
        }
    }
}
