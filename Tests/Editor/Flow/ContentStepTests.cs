using System.Linq;
using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;

namespace Evaveo.MRKit.Flow.Tests
{
    public class ContentStepTests
    {
        sealed class FakeContent : IXpContent
        {
            public void Begin(XpContext ctx) { }
            public void End() { }
        }

        static StartupPipeline Run(ContentStep step)
        {
            var pipeline = new StartupPipeline(new IStartupStep[] { step }, new ExitPolicy(), 20f);
            pipeline.Start();
            return pipeline;
        }

        [Test]
        public void ContentStep_Fails_WhenContentMissing()
        {
            var begun = 0;
            var pipeline = Run(new ContentStep(() => null, _ => begun++, () => { }));
            Assert.AreEqual(StepState.Failed, pipeline.CurrentState);
            StringAssert.Contains("Contenu non branché", pipeline.StatusText);
            CollectionAssert.AreEqual(new[] { "reload" }, pipeline.OfferedExits.Select(e => e.Id).ToArray());
            Assert.AreEqual(0, begun);
        }

        [Test]
        public void ContentStep_BeginsContent_ThenDone()
        {
            var content = new FakeContent();
            IXpContent begun = null;
            var pipeline = Run(new ContentStep(() => content, c => begun = c, () => { }));
            Assert.AreSame(content, begun);
            Assert.IsTrue(pipeline.Finished);
        }

        [Test]
        public void ContentStep_Reload_CallsReload()
        {
            var reloads = 0;
            var pipeline = Run(new ContentStep(() => null, _ => { }, () => reloads++));
            pipeline.ChooseExit("reload");
            Assert.AreEqual(1, reloads);
        }

        [Test]
        public void ContentStep_IsContentPhase_WithStableId()
        {
            var step = new ContentStep(() => null, _ => { }, () => { });
            Assert.AreEqual("content", step.Id);
            Assert.AreEqual(StartupPhase.Content, step.Phase);
        }
    }
}
