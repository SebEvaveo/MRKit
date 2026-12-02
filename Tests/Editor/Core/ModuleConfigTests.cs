using System;
using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Core.Tests
{
    [Serializable]
    sealed class FakeConfig : ModuleConfig
    {
        public string Id = "Fake";
        public string Error;
        public override string ModuleId => Id;
        public override int CurrentVersion => 1;
        public override IMRModule CreateModule() => null;
        public override string Validate() => Error;
    }

    [Serializable]
    sealed class FakeConfigV2 : ModuleConfig
    {
        public readonly List<int> Upgrades = new();
        public override string ModuleId => "FakeV2";
        public override int CurrentVersion => 2;
        public override IMRModule CreateModule() => null;
        public override void Upgrade(int fromVersion) => Upgrades.Add(fromVersion);
    }

    public class ModuleConfigTests
    {
        static ExperienceDefinition Sheet(params ModuleConfig[] modules)
        {
            var d = ScriptableObject.CreateInstance<ExperienceDefinition>();
            d.SetForTest("Test", new GameObject("Board"));
            d.ReplaceModules(modules, null, 1);
            return d;
        }

        [Test]
        public void GetModule_ReturnsFirstEnabled()
        {
            var a = new FakeConfig { Enabled = false };
            var b = new FakeConfig();
            var c = new FakeConfig();
            Assert.AreSame(b, Sheet(a, b, c).GetModule<FakeConfig>());
        }

        [Test]
        public void GetModule_IgnoresDisabled()
        {
            Assert.IsNull(Sheet(new FakeConfig { Enabled = false }).GetModule<FakeConfig>());
        }

        [Test]
        public void NewConfig_IsAtCurrentVersion()
        {
            Assert.AreEqual(2, new FakeConfigV2().Version);
            Assert.IsTrue(new FakeConfigV2().Enabled);
        }

        [Test]
        public void UpgradeModules_CallsUpgrade_WithOldVersion_ThenBumps()
        {
            var c = new FakeConfigV2();
            c.SetVersionForTest(1);
            var d = Sheet(c);
            Assert.AreEqual(1, d.UpgradeModules());
            CollectionAssert.AreEqual(new[] { 1 }, c.Upgrades);
            Assert.AreEqual(2, c.Version);
            Assert.AreEqual(0, d.UpgradeModules());
        }

        [Test]
        public void UpgradeModules_LeavesNewerConfigUntouched()
        {
            var c = new FakeConfigV2();
            c.SetVersionForTest(3);
            Assert.AreEqual(0, Sheet(c).UpgradeModules());
            Assert.IsEmpty(c.Upgrades);
            Assert.AreEqual(3, c.Version);
        }

        [Test]
        public void Validate_ReportsDuplicateModule()
        {
            var d = Sheet(new FakeConfig(), new FakeConfig());
            Assert.IsFalse(d.Validate(out var error));
            StringAssert.Contains("Fake", error);
        }

        [Test]
        public void Validate_ReportsModuleError()
        {
            var d = Sheet(new FakeConfig { Error = "prefab manquant" });
            Assert.IsFalse(d.Validate(out var error));
            StringAssert.Contains("prefab manquant", error);
        }

        [Test]
        public void ReplaceModules_SetsSheetVersion()
        {
            var d = ScriptableObject.CreateInstance<ExperienceDefinition>();
            Assert.AreEqual(0, d.SheetVersion);
            d.ReplaceModules(new ModuleConfig[] { new FakeConfig() },
                new[] { new ExitRule { StepId = "coloc", ExitIds = new[] { "solo" } } }, 1);
            Assert.AreEqual(1, d.SheetVersion);
            Assert.AreEqual(1, d.Modules.Count);
            Assert.AreEqual("coloc", d.ExitRules[0].StepId);
        }
    }
}
