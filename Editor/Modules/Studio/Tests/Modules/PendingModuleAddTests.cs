using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;
using UnityEditor;

namespace Evaveo.MRKit.Editor.Tests
{
    sealed class PendingModuleAddTests : ModuleTestFixture
    {
        readonly List<string> m_Finished = new();

        [SetUp]
        public void SetUp()
        {
            SessionState.EraseString(PendingModuleAdd.Key);
            Descriptors[2] = Descriptor("Fake.C", typeof(FakeCConfig), ModuleCategory.Platform,
                packages: new[] { Package("com.test.pkg", "1.0.0") });
            m_Finished.Clear();
            PendingModuleAdd.Finished += m_Finished.Add;
        }

        [TearDown]
        public void TearDown()
        {
            PendingModuleAdd.Finished -= m_Finished.Add;
            SessionState.EraseString(PendingModuleAdd.Key);
        }

        static double Now => EditorApplication.timeSinceStartup;

        [Test]
        public void Add_WithMissingPackage_StartsInstall_AndWritesNoConfig()
        {
            var r = XpModules.Add(Def, "Fake.A");
            StringAssert.StartsWith("OK en cours : installation de com.test.pkg@1.0.0", r);
            Assert.AreEqual(new[] { "com.test.pkg@1.0.0" }, Packages.InstallCalls.ToArray());
            Assert.IsEmpty(Def.Modules);
            Assert.IsTrue(PendingModuleAdd.Active);
        }

        [Test]
        public void Add_WhenInstallThrows_IsError_AndLeavesNothingPending()
        {
            Packages.InstallThrows = "Package Manager indisponible";
            Assert.AreEqual("ERREUR installation : Package Manager indisponible", XpModules.Add(Def, "Fake.A"));
            Assert.IsFalse(PendingModuleAdd.Active);
            Assert.IsEmpty(Def.Modules);
        }

        [Test]
        public void Add_WhilePending_IsError()
        {
            XpModules.Add(Def, "Fake.A");
            StringAssert.StartsWith("ERREUR une installation est déjà en cours", XpModules.Add(Def, "Fake.X"));
            Assert.AreEqual(1, Packages.InstallCalls.Count);
        }

        [Test]
        public void Resume_Waits_WhileBusy()
        {
            XpModules.Add(Def, "Fake.A");
            Packages.Busy = true;
            Packages.Installed["com.test.pkg"] = "1.0.0";
            Assert.IsNull(PendingModuleAdd.Resume(Now));
            Assert.IsTrue(PendingModuleAdd.Active);
            Packages.Installed.Clear();
            Packages.Busy = false;
            Assert.IsNull(PendingModuleAdd.Resume(Now), "paquet pas encore arrivé");
        }

        [Test]
        public void Resume_AddsModules_WhenPackagesArrived()
        {
            XpModules.Add(Def, "Fake.A");
            Packages.Installed["com.test.pkg"] = "1.2.0";
            var r = PendingModuleAdd.Resume(Now);
            StringAssert.StartsWith("OK ajouté : Fake.A", r);
            Assert.AreEqual(new[] { r }, m_Finished.ToArray());
            Assert.IsFalse(PendingModuleAdd.Active);
            Assert.AreEqual("Fake.A,Fake.B,Fake.C", Ids());
        }

        [Test]
        public void Resume_RunsOnce()
        {
            XpModules.Add(Def, "Fake.A");
            Packages.Installed["com.test.pkg"] = "1.0.0";
            PendingModuleAdd.Resume(Now);
            Assert.IsNull(PendingModuleAdd.Resume(Now));
            Assert.AreEqual(1, m_Finished.Count);
        }

        [Test]
        public void Resume_Fails_OnPackageError()
        {
            XpModules.Add(Def, "Fake.A");
            Packages.LastError = "registre injoignable";
            Assert.AreEqual("ERREUR installation : registre injoignable", PendingModuleAdd.Resume(Now));
            Assert.IsFalse(PendingModuleAdd.Active);
            Assert.IsEmpty(Def.Modules);
        }

        [Test]
        public void Resume_Fails_AfterTimeout()
        {
            XpModules.Add(Def, "Fake.A");
            Assert.IsNull(PendingModuleAdd.Resume(Now + 1));
            var r = PendingModuleAdd.Resume(Now + ModulesSettings.instance.TimeoutSeconds + 1);
            Assert.AreEqual("ERREUR délai dépassé : com.test.pkg@1.0.0", r);
            Assert.IsFalse(PendingModuleAdd.Active);
            Assert.AreEqual(new[] { r }, m_Finished.ToArray());
        }

        [Test]
        public void PendingState_SurvivesRoundTrip_ThroughSessionState()
        {
            PendingModuleAdd.Begin("TestXp", "Fake.A", new[] { "com.test.pkg@1.0.0" });
            var json = SessionState.GetString(PendingModuleAdd.Key, "");
            SessionState.EraseString(PendingModuleAdd.Key);
            Assert.IsFalse(PendingModuleAdd.Active);
            SessionState.SetString(PendingModuleAdd.Key, json);
            Assert.IsTrue(PendingModuleAdd.Active);
            StringAssert.Contains("Fake.A", PendingModuleAdd.Describe());
            StringAssert.Contains("com.test.pkg@1.0.0", PendingModuleAdd.Describe());
            Packages.Installed["com.test.pkg"] = "1.0.0";
            StringAssert.StartsWith("OK ajouté : Fake.A", PendingModuleAdd.Resume(Now));
        }
    }
}
