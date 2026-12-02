using System;
using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.UI.Tests
{
    public sealed class MRButtonPanelModelTests
    {
        [Test]
        public void AddButtonReturnsIndexAndRaisesStructureChanged()
        {
            var m = new MRButtonPanelModel();
            var raised = 0;
            m.StructureChanged += () => raised++;
            Assert.AreEqual(0, m.AddButton(() => "a", null));
            Assert.AreEqual(1, m.AddButton(() => "b", null, hot: true));
            Assert.AreEqual(2, raised);
            Assert.IsTrue(m.Buttons[1].Hot);
        }

        [Test]
        public void ClickRunsHandlerOnlyWhenEnabledAndValid()
        {
            var m = new MRButtonPanelModel();
            var n = 0;
            m.AddButton(() => "a", () => n++);
            Assert.IsTrue(m.Click(0));
            Assert.AreEqual(1, n);
            m.Buttons[0].Enabled = false;
            Assert.IsFalse(m.Click(0));
            Assert.IsFalse(m.Click(5));
            Assert.IsFalse(m.Click(-1));
            Assert.AreEqual(1, n);
        }

        [Test]
        public void ThrowingHandlerIsReportedAndButtonSurvives()
        {
            var m = new MRButtonPanelModel();
            string error = null;
            m.OnError = e => error = e;
            var calls = 0;
            m.AddButton(() => "boom", () => { calls++; throw new InvalidOperationException("x"); });
            m.Evaluate();
            Assert.IsTrue(m.Click(0));
            Assert.IsTrue(m.Click(0));
            Assert.AreEqual(2, calls);
            StringAssert.Contains("boom", error);
            StringAssert.Contains("x", error);
        }

        [Test]
        public void EvaluateReportsChangesOnlyWhenTextsChange()
        {
            var m = new MRButtonPanelModel();
            var label = "on";
            m.AddButton(() => label, null);
            m.AddLine(() => "line");
            m.Status = () => "1 joueur";
            Assert.IsTrue(m.Evaluate());
            Assert.AreEqual("on", m.Buttons[0].Shown);
            Assert.AreEqual("line", m.Lines[0].Shown);
            Assert.AreEqual("1 joueur", m.ShownStatus);
            Assert.IsFalse(m.Evaluate());
            label = "off";
            Assert.IsTrue(m.Evaluate());
            Assert.AreEqual("off", m.Buttons[0].Shown);
            Assert.IsFalse(m.Evaluate());
        }

        [Test]
        public void InvalidateForcesNextEvaluateToReportEverything()
        {
            var m = new MRButtonPanelModel();
            m.AddButton(() => "a", null);
            m.Evaluate();
            Assert.IsFalse(m.Evaluate());
            m.Invalidate();
            Assert.IsTrue(m.Evaluate());
        }

        [Test]
        public void NullLabelsAndMissingStatusBecomeEmpty()
        {
            var m = new MRButtonPanelModel();
            m.AddButton(() => null, null);
            m.AddButton(null, null);
            m.Evaluate();
            Assert.AreEqual("", m.Buttons[0].Shown);
            Assert.AreEqual("", m.Buttons[1].Shown);
            Assert.AreEqual("", m.ShownStatus);
        }

        [Test]
        public void ClearDropsButtonsAndLines()
        {
            var m = new MRButtonPanelModel();
            m.AddButton(() => "a", null);
            m.AddLine(() => "l");
            m.Clear();
            Assert.AreEqual(0, m.Buttons.Count);
            Assert.AreEqual(0, m.Lines.Count);
        }

        [Test]
        public void PlacementIsAheadOfHeadOnHorizontalPlaneFacingIt()
        {
            MRPanelPlacement.Pose(new Vector3(1, 1.6f, 2), new Vector3(0, -0.5f, 1), 0.8f, 0f, -0.25f, out var p, out var r);
            Assert.AreEqual(1f, p.x, 1e-4f);
            Assert.AreEqual(1.35f, p.y, 1e-4f);
            Assert.AreEqual(2.8f, p.z, 1e-4f);
            Assert.AreEqual(Vector3.forward.z, (r * Vector3.forward).z, 1e-4f);
        }

        [Test]
        public void PlacementSideOffsetGoesRightOfGaze()
        {
            MRPanelPlacement.Pose(Vector3.zero, Vector3.forward, 1f, 0.5f, 0f, out var p, out _);
            Assert.AreEqual(0.5f, p.x, 1e-4f);
            Assert.AreEqual(1f, p.z, 1e-4f);
        }

        [Test]
        public void PlacementSurvivesGazeStraightUp()
        {
            MRPanelPlacement.Pose(Vector3.zero, Vector3.up, 1f, 0f, 0f, out var p, out _);
            Assert.AreEqual(1f, p.z, 1e-4f);
        }
    }
}
