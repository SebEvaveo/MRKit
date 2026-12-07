using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;

namespace Evaveo.MRKit.Localization.Tests
{
    public class LanguagesStepTests
    {
        sealed class FakeLoc : ILocBackend
        {
            public bool IsInitialized { get; set; } = true;
            public LocProfile Configured;
            public int Starts;
            public readonly HashSet<string> Ready = new HashSet<string>();
            public readonly List<string> Required = new List<string>();
            public void Configure(LocProfile profile) => Configured = profile;
            public string ApplyStartLanguage() { Starts++; return "en"; }
            public void Require(string table) => Required.Add(table);
            public bool IsReady(string table) => Ready.Contains(table);
        }

        static readonly LocProfile k_Experis = new(new[] { "fr", "en" }, "fr", "fr", LanguageMode.Choice, null, null);

        static StartupPipeline Run(LanguagesStep step)
        {
            var p = new StartupPipeline(new IStartupStep[] { step }, new ExitPolicy(), 30f);
            p.Start();
            return p;
        }

        [Test]
        public void Begin_AppliesProfile_ThenStartLanguage()
        {
            var loc = new FakeLoc();
            Run(new LanguagesStep(k_Experis, new string[0], 10f, loc));
            Assert.AreSame(k_Experis, loc.Configured);
            Assert.AreEqual(1, loc.Starts);
        }

        [Test]
        public void StartLanguage_WaitsForInitialisation()
        {
            var loc = new FakeLoc { IsInitialized = false };
            var p = Run(new LanguagesStep(k_Experis, new string[0], 10f, loc));
            Assert.AreEqual(0, loc.Starts);
            Assert.IsFalse(p.Finished);
            loc.IsInitialized = true;
            p.Tick(0.1f);
            Assert.AreEqual(1, loc.Starts);
            Assert.IsTrue(p.Finished);
            p.Tick(0.1f);
            Assert.AreEqual(1, loc.Starts);
        }

        [Test]
        public void WaitsForTables_ThenFinishes()
        {
            var loc = new FakeLoc();
            var p = Run(new LanguagesStep(null, new[] { "A", "B", "A", " " }, 10f, loc));
            CollectionAssert.AreEqual(new[] { "A", "B" }, loc.Required);
            Assert.AreSame(LocProfile.Default, loc.Configured);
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
            var p = Run(new LanguagesStep(null, new[] { "A" }, 5f, loc, k => "T:" + k));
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
