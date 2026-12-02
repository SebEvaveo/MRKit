using System.Linq;
using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;
using UnityEditor;

namespace Evaveo.MRKit.Editor.Tests
{
    sealed class XpModulesDiagnoseTests : ModuleTestFixture
    {
        string Kinds() => string.Join(",", XpModules.Diagnose(Def).Select(i => $"{i.ModuleId}:{i.Kind}"));

        void Rule(string step, params string[] exits)
        {
            var so = new SerializedObject(Def);
            var rules = so.FindProperty("m_ExitRules");
            rules.arraySize++;
            var r = rules.GetArrayElementAtIndex(rules.arraySize - 1);
            r.FindPropertyRelative("StepId").stringValue = step;
            var ids = r.FindPropertyRelative("ExitIds");
            ids.arraySize = exits.Length;
            for (var i = 0; i < exits.Length; i++) ids.GetArrayElementAtIndex(i).stringValue = exits[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        [Test]
        public void Diagnose_AllReady_OneReadyPerModule()
        {
            XpModules.Add(Def, "Fake.A");
            Assert.AreEqual("Fake.A:Ready,Fake.B:Ready,Fake.C:Ready", Kinds());
        }

        [Test]
        public void Diagnose_IgnoresDisabledModules()
        {
            XpModules.Add(Def, "Fake.A");
            XpModules.Remove(Def, "Fake.A", false);
            Assert.AreEqual("Fake.B:Ready,Fake.C:Ready", Kinds());
        }

        [Test]
        public void Diagnose_MissingPackage_NamesPackageAndVersion()
        {
            XpModules.Add(Def, "Fake.C");
            Descriptors[2] = Descriptor("Fake.C", typeof(FakeCConfig), ModuleCategory.Platform,
                packages: new[] { Package("com.test.pkg", "2.1.0") });
            Packages.Installed["com.test.pkg"] = "2.0.9";
            var issue = XpModules.Diagnose(Def).Single();
            Assert.AreEqual(ModuleIssueKind.MissingPackage, issue.Kind);
            Assert.AreEqual("Installera : com.test.pkg@2.1.0", issue.Message);
            Packages.Installed["com.test.pkg"] = "2.1.0";
            Assert.AreEqual("Fake.C:Ready", Kinds());
        }

        [Test]
        public void Diagnose_UpgradeAvailable_WhenConfigOlder()
        {
            XpModules.Add(Def, "Fake.A");
            FakeAConfig.Current = 3;
            var issue = XpModules.Diagnose(Def).First(i => i.ModuleId == "Fake.A");
            Assert.AreEqual(ModuleIssueKind.UpgradeAvailable, issue.Kind);
            Assert.AreEqual("réglages v1 → v3", issue.Message);
        }

        [Test]
        public void Diagnose_ExitToChoose_WhenRuleAllowsNoDeclaredExit()
        {
            XpModules.Add(Def, "Fake.B");
            Rule("fb", "nope");
            Assert.AreEqual("Fake.B:ExitToChoose,Fake.C:Ready", Kinds());
        }

        [Test]
        public void Diagnose_MissingSetting()
        {
            XpModules.Add(Def, "Fake.A");
            FakeAConfig.ValidateError = "il faut un plateau";
            var issue = XpModules.Diagnose(Def).First(i => i.ModuleId == "Fake.A");
            Assert.AreEqual(ModuleIssueKind.MissingSetting, issue.Kind);
            Assert.AreEqual("il faut un plateau", issue.Message);
        }

        [Test]
        public void Preview_OrdersStepsByPhase_AndMarksFaulty()
        {
            XpModules.Add(Def, "Fake.A");
            Rule("fb", "nope");
            Rule("fa", "skip", "go");
            var steps = StartupPreview.Of(Def);
            Assert.AreEqual("fc,fb,fa", string.Join(",", steps.Select(s => s.StepId)));
            Assert.AreEqual("Fake.B", steps[1].ModuleId);
            Assert.AreEqual(StartupPhase.Space, steps[1].Phase);
            Assert.IsTrue(steps[1].Faulty);
            Assert.IsFalse(steps[2].Faulty);
            Assert.AreEqual(new[] { "skip", "go" }, steps[2].Allowed.ToArray());
            Assert.AreEqual(new[] { "go", "skip" }, steps[2].Exits.Select(e => e.Id).ToArray());
        }

        [Test]
        public void Preview_SurvivesModuleWhoseInstallThrows()
        {
            XpModules.Add(Def, "Fake.A");
            FakeBConfig.Throws = "pas de MRHost";
            Assert.AreEqual("fc,fa", string.Join(",", StartupPreview.Of(Def).Select(s => s.StepId)));
            var issue = XpModules.Diagnose(Def).First(i => i.ModuleId == "Fake.B");
            Assert.AreEqual(ModuleIssueKind.ExitToChoose, issue.Kind);
            StringAssert.Contains("pas de MRHost", issue.Message);
        }
    }
}
