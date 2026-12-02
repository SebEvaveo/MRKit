using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;

namespace Evaveo.MRKit.Core.Tests
{
    public class StartupPipelineTests
    {
        static StartupPipeline Pipeline(ExitPolicy policy, params IStartupStep[] steps) =>
            new StartupPipeline(steps, policy ?? new ExitPolicy(), 20f);

        static string[] Offered(StartupPipeline p) => p.OfferedExits.Select(e => e.Id).ToArray();

        [Test]
        public void Steps_RunInPhaseOrder_ThenRegistrationOrder()
        {
            var content = new FakeStep("content", StartupPhase.Content, "reload");
            var permA = new FakeStep("a", StartupPhase.Permissions, "retry");
            var permB = new FakeStep("b", StartupPhase.Permissions, "retry");
            var p = Pipeline(null, content, permA, permB);
            p.Start();
            Assert.AreSame(permA, p.Current);
            permA.Handle.Done();
            Assert.AreSame(permB, p.Current);
            permB.Handle.Done();
            Assert.AreSame(content, p.Current);
        }

        [Test]
        public void Done_AdvancesToNextStep_AndFinishedAfterLast()
        {
            var a = new FakeStep("a", StartupPhase.Space, "retry");
            var b = new FakeStep("b", StartupPhase.Content, "reload");
            var p = Pipeline(null, a, b);
            p.Start();
            Assert.IsFalse(p.Finished);
            Assert.AreEqual(1, a.Begun);
            Assert.AreEqual(0, b.Begun);
            a.Handle.Done();
            Assert.AreEqual(1, b.Begun);
            Assert.IsFalse(p.Finished);
            b.Handle.Done();
            Assert.IsTrue(p.Finished);
            Assert.IsNull(p.Current);
        }

        [Test]
        public void EmptyPipeline_IsFinishedOnStart()
        {
            var p = Pipeline(null);
            p.Start();
            Assert.IsTrue(p.Finished);
        }

        [Test]
        public void Fail_OffersAllowedExits_DefaultFirst()
        {
            var policy = new ExitPolicy();
            policy.Allow("coloc", "solo", "retry");
            var coloc = new FakeStep("coloc", StartupPhase.Placement, "retry", "solo", "back");
            var p = Pipeline(policy, coloc);
            p.Start();
            coloc.Handle.Fail("Table introuvable");
            Assert.AreEqual(StepState.Failed, p.CurrentState);
            CollectionAssert.AreEqual(new[] { "solo", "retry" }, Offered(p));
            Assert.AreEqual("Table introuvable", p.StatusText);
        }

        [Test]
        public void NoPolicyEntry_AllowsAllDeclaredExits_InDeclaredOrder()
        {
            var coloc = new FakeStep("coloc", StartupPhase.Placement, "retry", "solo", "back");
            var p = Pipeline(null, coloc);
            p.Start();
            coloc.Handle.Fail("x");
            CollectionAssert.AreEqual(new[] { "retry", "solo", "back" }, Offered(p));
        }

        [Test]
        public void Pipeline_OffersExits_WhenStepStalls()
        {
            var table = new FakeStep("table", StartupPhase.Space, "retry", "front");
            var p = Pipeline(null, table);
            p.Start();
            p.Tick(19.9f);
            CollectionAssert.IsEmpty(p.OfferedExits);
            p.Tick(0.2f);
            CollectionAssert.AreEqual(new[] { "retry", "front" }, Offered(p));
            Assert.AreEqual(StepState.Running, p.CurrentState);
        }

        [Test]
        public void Pipeline_IgnoresExit_WhenNotOffered()
        {
            var table = new FakeStep("table", StartupPhase.Space, "retry");
            var p = Pipeline(null, table);
            p.Start();
            p.ChooseExit("retry");
            CollectionAssert.IsEmpty(table.Taken);
            table.Handle.Fail("x");
            p.ChooseExit("unknown");
            CollectionAssert.IsEmpty(table.Taken);
        }

        [Test]
        public void ChooseExit_CallsTakeExit_AndClearsExits()
        {
            var coloc = new FakeStep("coloc", StartupPhase.Placement, "retry", "solo");
            var p = Pipeline(null, coloc);
            p.Start();
            coloc.Handle.Fail("x");
            p.ChooseExit("solo");
            CollectionAssert.AreEqual(new[] { "solo" }, coloc.Taken);
            CollectionAssert.IsEmpty(p.OfferedExits);
            Assert.AreEqual(StepState.Running, p.CurrentState);
            p.Tick(19f);
            CollectionAssert.IsEmpty(p.OfferedExits, "le chrono de l'étape repart de zéro après une sortie");
            p.ChooseExit("solo");
            Assert.AreEqual(1, coloc.Taken.Count, "un second clic sur la même sortie est ignoré");
        }

        [Test]
        public void StaleHandle_IsIgnored_AfterStepDone()
        {
            var a = new FakeStep("a", StartupPhase.Space, "retry");
            var b = new FakeStep("b", StartupPhase.Content, "reload");
            var p = Pipeline(null, a, b);
            p.Start();
            var old = a.Handle;
            old.Done();
            old.Done();
            old.Fail("trop tard");
            Assert.AreSame(b, p.Current);
            Assert.AreEqual(StepState.Running, p.CurrentState);
            CollectionAssert.IsEmpty(p.OfferedExits);
        }

        [Test]
        public void Validate_ReportsDuplicateStepId()
        {
            var errors = StartupPipeline.Validate(new IStartupStep[]
            {
                new FakeStep("table", StartupPhase.Space, "retry"),
                new FakeStep("table", StartupPhase.Placement, "retry"),
            }, new ExitPolicy());
            Assert.AreEqual(1, errors.Count);
            StringAssert.StartsWith("ERREUR", errors[0]);
            StringAssert.Contains("table", errors[0]);
        }

        [Test]
        public void Validate_ReportsStepWithoutExit()
        {
            var errors = StartupPipeline.Validate(new IStartupStep[] { new FakeStep("mute", StartupPhase.Space) }, new ExitPolicy());
            Assert.AreEqual(1, errors.Count);
            StringAssert.Contains("mute", errors[0]);
        }

        [Test]
        public void Validate_ReportsNoAllowedExit()
        {
            var policy = new ExitPolicy();
            policy.Allow("coloc", "teleport");
            var errors = StartupPipeline.Validate(new IStartupStep[] { new FakeStep("coloc", StartupPhase.Placement, "retry", "solo") }, policy);
            Assert.AreEqual(1, errors.Count);
            StringAssert.Contains("coloc", errors[0]);
        }

        [Test]
        public void Validate_Ok_ReturnsEmpty()
        {
            var policy = new ExitPolicy();
            policy.Allow("coloc", "solo");
            var errors = StartupPipeline.Validate(new IStartupStep[] { new FakeStep("coloc", StartupPhase.Placement, "retry", "solo") }, policy);
            CollectionAssert.IsEmpty(errors);
        }

        [Test]
        public void Ctor_Throws_WhenStepDeclaresNoExit()
        {
            var ex = Assert.Throws<System.InvalidOperationException>(() => Pipeline(null, new FakeStep("mute", StartupPhase.Space)));
            StringAssert.Contains("mute", ex.Message);
        }

        [Test]
        public void Ctor_Throws_OnDuplicateStepId()
        {
            var ex = Assert.Throws<System.InvalidOperationException>(() => Pipeline(null,
                new FakeStep("table", StartupPhase.Space, "retry"), new FakeStep("table", StartupPhase.Placement, "retry")));
            StringAssert.Contains("table", ex.Message);
        }

        [Test]
        public void Ctor_Throws_OnPolicyWithUndeclaredExit()
        {
            var policy = new ExitPolicy();
            policy.Allow("coloc", "teleport");
            var ex = Assert.Throws<System.InvalidOperationException>(() =>
                Pipeline(policy, new FakeStep("coloc", StartupPhase.Placement, "retry", "solo")));
            StringAssert.Contains("teleport", ex.Message);
        }

        [Test]
        public void Ctor_Throws_OnPolicyMixingKnownAndUnknownExit()
        {
            var policy = new ExitPolicy();
            policy.Allow("coloc", "retry", "teleport");
            var ex = Assert.Throws<System.InvalidOperationException>(() =>
                Pipeline(policy, new FakeStep("coloc", StartupPhase.Placement, "retry", "solo")));
            StringAssert.Contains("teleport", ex.Message);
        }

        [Test]
        public void DoneAfterFail_IsRecovery_ClearsExitsAndAdvances()
        {
            var a = new FakeStep("a", StartupPhase.Space, "retry");
            var b = new FakeStep("b", StartupPhase.Placement, "retry");
            var p = Pipeline(null, a, b);
            p.Start();
            a.Handle.Fail("x");
            a.Handle.Done();   // L'étape s'est rétablie seule.
            Assert.AreEqual("b", p.Current.Id);
            Assert.AreEqual(StepState.Running, p.CurrentState);
            CollectionAssert.IsEmpty(p.OfferedExits);

            a.Handle.Done();   // Ancien handle : ignoré.
            Assert.AreEqual("b", p.Current.Id);
        }

        [Test]
        public void BackExit_RestartsPreviousStep()
        {
            var a = new FakeStep("a", StartupPhase.Space, "retry");
            var b = new FakeStep("b", StartupPhase.Placement, "retry", "back");
            var p = Pipeline(null, a, b);
            p.Start();
            a.Handle.Done();
            b.Handle.Fail("x");
            p.ChooseExit("back");
            Assert.AreEqual("a", p.Current.Id);
            Assert.AreEqual(2, a.Begun, "l'étape précédente recommence");
        }

        [Test]
        public void StepFailed_RaisedOncePerFailure_WithReason()
        {
            var a = new FakeStep("a", StartupPhase.Space, "retry");
            var p = Pipeline(null, a);
            var failures = new List<string>();
            p.StepFailed += (step, reason) => failures.Add(step.Id + ":" + reason);
            p.Start();
            a.Handle.Fail("Table introuvable");
            p.Tick(30f);
            CollectionAssert.AreEqual(new[] { "a:Table introuvable" }, failures);
        }

        [Test]
        public void Changed_RaisedOnEachTransition()
        {
            var a = new FakeStep("a", StartupPhase.Space, "retry");
            var p = Pipeline(null, a);
            var count = 0;
            p.Changed += () => count++;
            p.Start();
            Assert.AreEqual(1, count, "Start");
            a.Handle.Status("Cherche la table");
            Assert.AreEqual(2, count, "Status");
            Assert.AreEqual("Cherche la table", p.StatusText);
            a.Handle.Fail("x");
            Assert.AreEqual(3, count, "Fail");
            p.ChooseExit("retry");
            Assert.AreEqual(4, count, "ChooseExit");
            a.Handle.Done();
            Assert.AreEqual(5, count, "Done");
        }
    }
}
