using NUnit.Framework;
using UnityEditor;

namespace Evaveo.MRKit.Editor.Tests
{
    sealed class XpCliTests : ModuleTestFixture
    {
        [TearDown]
        public void TearDown() => SessionState.EraseString(PendingModuleAdd.Key);

        [Test]
        public void Modules_ListsByCategory()
        {
            XpCli.AddModule("TestXp", "Fake.A");
            XpCli.RemoveModule("TestXp", "Fake.A");
            var lines = XpCli.Modules("TestXp").Split('\n');
            Assert.AreEqual("OK TestXp : 3 modules", lines[0]);
            Assert.AreEqual("Platform | Fake.C | v1 | actif", lines[1]);
            Assert.AreEqual("Space | Fake.B | v1 | actif", lines[2]);
            Assert.AreEqual("Content | Fake.A | v1 | désactivé", lines[3]);
        }

        [Test]
        public void Doctor_ReadyAndProblems()
        {
            XpCli.AddModule("TestXp", "Fake.C");
            StringAssert.StartsWith("OK TestXp : prêt\nsupports :\n  casque : jouable", XpCli.Doctor("TestXp"));
            XpCli.AddModule("TestXp", "Fake.A");
            FakeAConfig.ValidateError = "il manque X";
            var lines = XpCli.Doctor("TestXp").Split('\n');
            Assert.AreEqual("ERREUR TestXp : 1 problème", lines[0]);
            Assert.AreEqual("Fake.A | MissingSetting | il manque X", lines[1]);
            PendingModuleAdd.Begin("TestXp", "Fake.X", new[] { "com.test.pkg" });
            StringAssert.Contains("en attente : Fake.X pour TestXp : com.test.pkg", XpCli.Doctor("TestXp"));
        }

        [Test]
        public void UnknownXp_IsError_ForEveryCommand()
        {
            const string e = "ERREUR XP introuvable : Nope";
            Assert.AreEqual(e, XpCli.Modules("Nope"));
            Assert.AreEqual(e, XpCli.AddModule("Nope", "Fake.A"));
            Assert.AreEqual(e, XpCli.RemoveModule("Nope", "Fake.A"));
            Assert.AreEqual(e, XpCli.SetModule("Nope", "Fake.A", "m_Count", "1"));
            Assert.AreEqual(e, XpCli.Doctor("Nope"));
        }

        [Test]
        public void RemoveModule_KeepsSettings()
        {
            XpCli.AddModule("TestXp", "Fake.A");
            StringAssert.StartsWith("OK", XpCli.SetModule("TestXp", "Fake.A", "m_Count", "8"));
            StringAssert.StartsWith("OK retiré", XpCli.RemoveModule("TestXp", "Fake.A"));
            var a = (FakeAConfig)Config("Fake.A");
            Assert.IsFalse(a.Enabled);
            Assert.AreEqual(8, a.Count);
        }
    }
}
