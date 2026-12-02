using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;

namespace Evaveo.MRKit.Localization.Tests
{
    public class LanguagesStepTests
    {
        sealed class FakeLoc : ILocBackend
        {
            public string Current { get; set; } = "en";
            public IReadOnlyList<string> Available { get; set; } = new[] { "en", "fr", "ar" };
            public bool HasChosen { get; set; }
            public readonly HashSet<string> Ready = new HashSet<string>();
            public readonly List<string> Required = new List<string>();
            public readonly List<string> Sets = new List<string>();
            public void Set(string code) { Sets.Add(code); Current = code; }
            public void Require(string table) => Required.Add(table);
            public bool IsReady(string table) => Ready.Contains(table);
        }

        static StartupPipeline Run(LanguagesStep step)
        {
            var p = new StartupPipeline(new IStartupStep[] { step }, new ExitPolicy(), 30f);
            p.Start();
            return p;
        }

        [Test]
        public void FirstLaunch_SetsDefaultLanguage()
        {
            var loc = new FakeLoc();
            Run(new LanguagesStep("fr", new string[0], 10f, loc));
            CollectionAssert.AreEqual(new[] { "fr" }, loc.Sets);
        }

        [Test]
        public void PlayerChoice_IsKept()
        {
            var loc = new FakeLoc { HasChosen = true };
            Run(new LanguagesStep("fr", new string[0], 10f, loc));
            CollectionAssert.IsEmpty(loc.Sets);
        }

        [Test]
        public void UnknownDefault_IsIgnored()
        {
            var loc = new FakeLoc();
            Run(new LanguagesStep("xx", new string[0], 10f, loc));
            CollectionAssert.IsEmpty(loc.Sets);
        }

        [Test]
        public void WaitsForTables_ThenFinishes()
        {
            var loc = new FakeLoc();
            var p = Run(new LanguagesStep("en", new[] { "A", "B", "A", " " }, 10f, loc));
            CollectionAssert.AreEqual(new[] { "A", "B" }, loc.Required);
            Assert.IsFalse(p.Finished);
            loc.Ready.Add("A");
            p.Tick(1f);
            Assert.IsFalse(p.Finished);
            loc.Ready.Add("B");
            p.Tick(1f);
            Assert.IsTrue(p.Finished);
        }

        [Test]
        public void TablesTooSlow_FailsWithSkip()
        {
            var loc = new FakeLoc();
            var p = Run(new LanguagesStep("en", new[] { "A" }, 5f, loc, k => "T:" + k));
            p.Tick(5.1f);
            Assert.AreEqual(StepState.Failed, p.CurrentState);
            Assert.AreEqual("T:kit.welcome.texts", p.StatusText);
            p.ChooseExit(LanguagesStep.ExitSkip);
            Assert.IsTrue(p.Finished);
        }

        [Test]
        public void Config_CreatesModuleThatAddsTheStep()
        {
            var steps = new List<IStartupStep>();
            new LocalizationConfig().CreateModule().Install(new MRContext(), steps);
            Assert.AreEqual(1, steps.Count);
            Assert.AreEqual(LanguagesStep.StepId, steps[0].Id);
        }
    }
}
