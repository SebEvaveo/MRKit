using System.Collections.Generic;
using NUnit.Framework;

namespace Evaveo.MRKit.UI.Tests
{
    public sealed class MRTutorialModelTests
    {
        [Test]
        public void NotRunningUntilStarted()
        {
            var m = new MRTutorialModel();
            Assert.IsFalse(m.Running);
            m.Report(MRTutorialStep.Aim);
            Assert.AreEqual(MRTutorialStep.Done, m.Step);
        }

        [Test]
        public void EachGestureEndsItsOwnStep()
        {
            var m = new MRTutorialModel();
            var seen = new List<MRTutorialStep>();
            m.Changed += seen.Add;
            m.Start();
            m.Report(MRTutorialStep.Aim);
            m.Report(MRTutorialStep.Pinch);
            m.Report(MRTutorialStep.Touch);
            CollectionAssert.AreEqual(
                new[] { MRTutorialStep.Aim, MRTutorialStep.Pinch, MRTutorialStep.Touch, MRTutorialStep.Done }, seen);
            Assert.IsFalse(m.Running);
        }

        [Test]
        public void GestureOfAnotherStepChangesNothing()
        {
            var m = new MRTutorialModel();
            m.Start();
            m.Report(MRTutorialStep.Touch);
            m.Report(MRTutorialStep.Pinch);
            Assert.AreEqual(MRTutorialStep.Aim, m.Step);
        }

        [Test]
        public void SkipPassesTheStep()
        {
            var m = new MRTutorialModel();
            m.Start();
            m.Skip();
            Assert.AreEqual(MRTutorialStep.Pinch, m.Step);
            m.Skip();
            m.Skip();
            Assert.AreEqual(MRTutorialStep.Done, m.Step);
            m.Skip();
            Assert.AreEqual(MRTutorialStep.Done, m.Step);
        }

        [Test]
        public void StartAgainRestartsAndStopEnds()
        {
            var m = new MRTutorialModel();
            m.Start();
            m.Report(MRTutorialStep.Aim);
            m.Start();
            Assert.AreEqual(MRTutorialStep.Aim, m.Step);
            var raised = 0;
            m.Changed += _ => raised++;
            m.Stop();
            m.Stop();
            Assert.AreEqual(1, raised);
            Assert.IsFalse(m.Running);
        }
    }
}
