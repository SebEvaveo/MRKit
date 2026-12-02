using System.Linq;
using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;

namespace Evaveo.MRKit.Core.Tests
{
    public class StatusModelTests
    {
        static (StartupPipeline pipeline, StatusModel model, FakeStep step) Bound(params string[] exits)
        {
            var step = new FakeStep("table", StartupPhase.Space, exits.Length > 0 ? exits : new[] { "retry", "front" });
            var pipeline = new StartupPipeline(new IStartupStep[] { step }, new ExitPolicy(), 20f);
            var model = new StatusModel();
            model.Bind(pipeline);
            pipeline.Start();
            return (pipeline, model, step);
        }

        [Test]
        public void Bind_ShowsWaiting_WhileStepRuns()
        {
            var (_, model, step) = Bound();
            step.Handle.Status("Regarde la table");
            Assert.IsTrue(model.Visible);
            Assert.AreEqual(StatusLevel.Waiting, model.Level);
            Assert.AreEqual("Regarde la table", model.Text);
            CollectionAssert.IsEmpty(model.Exits);
        }

        [Test]
        public void Bind_ShowsExits_WhenStepFails_AsError()
        {
            var (_, model, step) = Bound();
            step.Handle.Fail("Table introuvable");
            Assert.AreEqual(StatusLevel.Error, model.Level);
            Assert.AreEqual("Table introuvable", model.Text);
            CollectionAssert.AreEqual(new[] { "retry", "front" }, model.Exits.Select(e => e.Id).ToArray());
        }

        [Test]
        public void Bind_ShowsExits_WhenStepStalls_AsWarning()
        {
            var (pipeline, model, step) = Bound();
            step.Handle.Status("Cherche la table");
            pipeline.Tick(21f);
            Assert.AreEqual(StatusLevel.Warning, model.Level);
            Assert.AreEqual("Cherche la table", model.Text);
            CollectionAssert.AreEqual(new[] { "retry", "front" }, model.Exits.Select(e => e.Id).ToArray());
        }

        [Test]
        public void Bind_Clears_WhenPipelineFinished()
        {
            var (_, model, step) = Bound();
            var changes = 0;
            model.Changed += () => changes++;
            step.Handle.Done();
            Assert.IsFalse(model.Visible);
            CollectionAssert.IsEmpty(model.Exits);
            Assert.Greater(changes, 0);
        }

        [Test]
        public void Choose_RelaysToPipeline()
        {
            var (_, model, step) = Bound();
            string chosen = null;
            model.ExitChosen += id => chosen = id;
            step.Handle.Fail("x");
            model.Choose("front");
            Assert.AreEqual("front", chosen);
            CollectionAssert.AreEqual(new[] { "front" }, step.Taken);
            CollectionAssert.IsEmpty(model.Exits);
        }

        [Test]
        public void Show_ThenClear_TogglesVisible()
        {
            var model = new StatusModel();
            Assert.IsFalse(model.Visible);
            model.Show(StatusLevel.Info, "Plateau non aligné", null);
            Assert.IsTrue(model.Visible);
            Assert.AreEqual(StatusLevel.Info, model.Level);
            CollectionAssert.IsEmpty(model.Exits);
            model.Clear();
            Assert.IsFalse(model.Visible);
        }

        [Test]
        public void Notice_SurvivesPipelineChanges()
        {
            var (_, model, step) = Bound();
            model.SetNotice(new[] { "ERREUR règle de sortie a" });
            step.Handle.Status("Regarde la table");
            Assert.IsTrue(model.Visible);
            StringAssert.Contains("ERREUR règle de sortie a", model.Text);
            StringAssert.Contains("Regarde la table", model.Text);
            step.Handle.Fail("Table introuvable");
            StringAssert.Contains("ERREUR règle de sortie a", model.Text);
            StringAssert.Contains("Table introuvable", model.Text);
        }

        [Test]
        public void Notice_SurvivesPipelineEnd()
        {
            var (_, model, step) = Bound();
            model.SetNotice(new[] { "ERREUR a", "ERREUR b" });
            step.Handle.Done();
            Assert.IsTrue(model.Visible, "l'erreur de réglage reste tant que l'XP tourne");
            Assert.IsFalse(model.HasMessage, "plus d'étape en cours");
            Assert.AreEqual(StatusLevel.Error, model.Level);
            Assert.AreEqual("ERREUR a\nERREUR b", model.Text);
            model.Clear();
            Assert.IsTrue(model.Visible);
            Assert.AreEqual("ERREUR a\nERREUR b", model.Text);
        }

        [Test]
        public void Notice_Deduplicated()
        {
            var model = new StatusModel();
            model.SetNotice(new[] { "ERREUR a", "ERREUR b", "ERREUR a", "", null });
            CollectionAssert.AreEqual(new[] { "ERREUR a", "ERREUR b" }, model.NoticeLines.ToArray());
            Assert.AreEqual("ERREUR a\nERREUR b", model.Notice);
        }

        [Test]
        public void NoNotice_TextIsMessage()
        {
            var model = new StatusModel();
            model.Show(StatusLevel.Warning, "Plateau non aligné", null);
            Assert.AreEqual("Plateau non aligné", model.Text);
            Assert.IsTrue(model.HasMessage);
        }
    }
}
