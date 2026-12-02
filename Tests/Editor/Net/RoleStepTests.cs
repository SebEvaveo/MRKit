using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;

namespace Evaveo.MRKit.Net.Tests
{
    public class RoleStepTests
    {
        static string Text(string key) => "T:" + key;

        static StartupPipeline Run(RoleStep step) =>
            new StartupPipeline(new IStartupStep[] { step }, new ExitPolicy(), 20f);

        [Test]
        public void Role_DoneWhenChosen()
        {
            var step = new RoleStep(Text, soloAtOnce: false);
            var pipeline = Run(step);
            var heard = new List<NetRole>();
            step.Chose += heard.Add;
            pipeline.Start();
            Assert.AreEqual("T:kit.welcome.role", pipeline.StatusText);
            Assert.IsFalse(pipeline.Finished);

            step.Choose(NetRole.Host);

            Assert.IsTrue(pipeline.Finished);
            Assert.AreEqual(NetRole.Host, step.Chosen);
            CollectionAssert.AreEqual(new[] { NetRole.Host }, heard);
        }

        [Test]
        public void Role_SoloExit_ChoosesSolo()
        {
            var step = new RoleStep(Text, soloAtOnce: false);
            var pipeline = Run(step);
            var heard = new List<NetRole>();
            step.Chose += heard.Add;
            pipeline.Start();

            step.TakeExit("solo");

            Assert.IsTrue(pipeline.Finished);
            Assert.AreEqual(NetRole.Solo, step.Chosen);
            CollectionAssert.AreEqual(new[] { NetRole.Solo }, heard);
        }

        [Test]
        public void Role_SoloAtOnce_DoneOnBegin()
        {
            var step = new RoleStep(Text, soloAtOnce: true);
            var pipeline = Run(step);
            var heard = new List<NetRole>();
            step.Chose += heard.Add;

            pipeline.Start();

            Assert.IsTrue(pipeline.Finished);
            Assert.AreEqual(NetRole.Solo, step.Chosen);
            CollectionAssert.AreEqual(new[] { NetRole.Solo }, heard);
        }

        [Test]
        public void Role_ChooseIgnored_BeforeBegin()
        {
            var step = new RoleStep(Text, soloAtOnce: false);
            var pipeline = Run(step);
            var heard = new List<NetRole>();
            step.Chose += heard.Add;

            step.Choose(NetRole.Host);
            pipeline.Start();

            Assert.IsFalse(pipeline.Finished);
            Assert.AreEqual(NetRole.Solo, step.Chosen);
            CollectionAssert.IsEmpty(heard);

            step.Choose(NetRole.Participant);
            step.Choose(NetRole.Host);   // Déjà choisi : ignoré.
            Assert.IsTrue(pipeline.Finished);
            Assert.AreEqual(NetRole.Participant, step.Chosen);
            CollectionAssert.AreEqual(new[] { NetRole.Participant }, heard);
        }

        [Test]
        public void Role_RetryExit_KeepsRunning()
        {
            var step = new RoleStep(Text, soloAtOnce: false);
            var pipeline = Run(step);
            pipeline.Start();
            pipeline.Tick(25f);   // Calé : les sorties sont proposées.
            CollectionAssert.AreEqual(new[] { "solo", "retry" }, ExitIds(pipeline.OfferedExits));

            pipeline.ChooseExit("retry");

            Assert.IsFalse(pipeline.Finished);
            Assert.AreEqual(StepState.Running, pipeline.CurrentState);
            Assert.AreEqual("T:kit.welcome.role", pipeline.StatusText);
            Assert.AreSame(step, pipeline.Current);
            Assert.AreEqual("T:kit.exit.solo", step.Exits[0].Label);
            Assert.AreEqual("T:anchor.retry", step.Exits[1].Label);
        }

        [Test]
        public void Exits_Labels_FollowTextFunction()
        {
            var prefix = "A:";
            var step = new RoleStep(key => prefix + key, soloAtOnce: false);

            prefix = "B:";   // La table de traduction arrive après la construction.

            Assert.AreEqual("B:kit.exit.solo", step.Exits[0].Label);
            Assert.AreEqual("B:anchor.retry", step.Exits[1].Label);
        }

        static List<string> ExitIds(IReadOnlyList<StepExit> exits)
        {
            var ids = new List<string>();
            foreach (var e in exits) ids.Add(e.Id);
            return ids;
        }
    }
}
