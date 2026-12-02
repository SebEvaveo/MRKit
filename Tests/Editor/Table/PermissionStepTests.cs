using System;
using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;

namespace Evaveo.MRKit.Table.Tests
{
    public class PermissionStepTests
    {
        Action<bool> m_Answer;
        int m_Asks;

        StartupPipeline Run(TableStartup state, out PermissionStep step)
        {
            step = new PermissionStep(state, answer => { m_Asks++; m_Answer = answer; }, key => "T:" + key);
            var p = new StartupPipeline(new IStartupStep[] { step }, new ExitPolicy(), 10f);
            p.Start();
            return p;
        }

        [SetUp]
        public void SetUp()
        {
            m_Answer = null;
            m_Asks = 0;
        }

        [Test]
        public void Granted_FinishesWithSceneGranted()
        {
            var state = new TableStartup();
            var p = Run(state, out _);
            Assert.AreEqual("T:kit.welcome.permission", p.StatusText);
            m_Answer(true);
            Assert.IsTrue(p.Finished);
            Assert.IsTrue(state.SceneGranted);
        }

        [Test]
        public void Refused_FinishesWithoutClick()
        {
            var state = new TableStartup();
            var p = Run(state, out _);
            m_Answer(false);
            Assert.IsTrue(p.Finished);
            Assert.IsFalse(state.SceneGranted);
        }

        [Test]
        public void NeverAnswered_StallsToRetryAndSkip()
        {
            var state = new TableStartup();
            var p = Run(state, out _);
            p.Tick(10.1f);
            Assert.AreEqual(2, p.OfferedExits.Count);

            p.ChooseExit(PermissionStep.ExitRetry);
            Assert.AreEqual(2, m_Asks, "retry redemande");

            p.Tick(10.1f);
            p.ChooseExit(PermissionStep.ExitSkip);
            Assert.IsTrue(p.Finished);
            Assert.IsFalse(state.SceneGranted);
        }

        [Test]
        public void LateAnswer_AfterSkip_IsIgnored()
        {
            var state = new TableStartup();
            var p = Run(state, out _);
            var first = m_Answer;
            p.Tick(10.1f);
            p.ChooseExit(PermissionStep.ExitSkip);
            first(true);
            Assert.IsFalse(state.SceneGranted, "réponse arrivée après la fin : ignorée");
        }
    }
}
