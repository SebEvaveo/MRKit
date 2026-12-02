using System.IO;
using System.Linq;
using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;
using UnityEditor;

namespace Evaveo.MRKit.Editor.Tests
{
    sealed class XpModulesTests : ModuleTestFixture
    {
        [Test]
        public void Add_AddsConfig_WithDefaults_AndEnabled()
        {
            var r = XpModules.Add(Def, "Fake.C");
            StringAssert.StartsWith("OK ajouté : Fake.C", r);
            var c = Config("Fake.C");
            Assert.IsNotNull(c);
            Assert.IsTrue(c.Enabled);
            Assert.AreEqual(c.CurrentVersion, c.Version);
        }

        [Test]
        public void Add_AddsRequiredModules_Transitively()
        {
            var r = XpModules.Add(Def, "Fake.A");
            StringAssert.StartsWith("OK ajouté : Fake.A (+ requis : Fake.B, Fake.C)", r);
            Assert.AreEqual("Fake.A,Fake.B,Fake.C", Ids());
            Assert.AreEqual(3, ((FakeAConfig)Config("Fake.A")).Count, "réglages par défaut");
        }

        [Test]
        public void Add_HandlesRequirementCycle()
        {
            StringAssert.StartsWith("OK", XpModules.Add(Def, "Fake.X"));
            Assert.AreEqual("Fake.X,Fake.Y", Ids());
        }

        [Test]
        public void Add_FailsWholly_WhenRequiredModuleUnknown()
        {
            Descriptors[1] = Descriptor("Fake.B", typeof(FakeBConfig), ModuleCategory.Space, new[] { "Fake.Typo" });
            var r = XpModules.Add(Def, "Fake.A");
            StringAssert.StartsWith("ERREUR module inconnu : Fake.Typo", r);
            Assert.IsEmpty(Def.Modules);
        }

        [Test]
        public void Add_RefusesObsolete()
        {
            Descriptors[2] = Descriptor("Fake.C", typeof(FakeCConfig), ModuleCategory.Platform, obsolete: true);
            StringAssert.StartsWith("ERREUR module inconnu : Fake.C", XpModules.Add(Def, "Fake.A"));
            Assert.IsEmpty(Def.Modules);
        }

        [Test]
        public void Add_ReenablesDisabled_KeepingSettings()
        {
            XpModules.Add(Def, "Fake.A");
            XpModules.Set(Def, "Fake.A", "m_Count", "9");
            XpModules.Remove(Def, "Fake.A", false);
            Assert.IsFalse(Config("Fake.A").Enabled);
            StringAssert.StartsWith("OK ajouté : Fake.A", XpModules.Add(Def, "Fake.A"));
            Assert.IsTrue(Config("Fake.A").Enabled);
            Assert.AreEqual(9, ((FakeAConfig)Config("Fake.A")).Count);
            Assert.AreEqual(3, Def.Modules.Count);
        }

        [Test]
        public void Add_AlreadyActive_IsOk()
        {
            XpModules.Add(Def, "Fake.A");
            Assert.AreEqual("OK déjà actif : Fake.A", XpModules.Add(Def, "Fake.A"));
            Assert.AreEqual(3, Def.Modules.Count);
        }

        [Test]
        public void Remove_DisablesModuleAndDependents_KeepsSettings()
        {
            XpModules.Add(Def, "Fake.A");
            var r = XpModules.Remove(Def, "Fake.C", false);
            StringAssert.StartsWith("OK retiré : Fake.C (+ dépendants : Fake.A, Fake.B)", r);
            Assert.AreEqual("Fake.A(off),Fake.B(off),Fake.C(off)", Ids());
        }

        [Test]
        public void Remove_DeleteSettings_RemovesEntries()
        {
            XpModules.Add(Def, "Fake.A");
            var so = new SerializedObject(Def);
            var rules = so.FindProperty("m_ExitRules");
            rules.arraySize = 2;
            rules.GetArrayElementAtIndex(0).FindPropertyRelative("StepId").stringValue = "fa";
            rules.GetArrayElementAtIndex(1).FindPropertyRelative("StepId").stringValue = "fc";
            so.ApplyModifiedPropertiesWithoutUndo();
            StringAssert.StartsWith("OK retiré : Fake.B", XpModules.Remove(Def, "Fake.B", true));
            Assert.AreEqual("Fake.C", Ids());
            Assert.AreEqual(new[] { "fc" }, Def.ExitRules.Select(e => e.StepId).ToArray());
        }

        [Test]
        public void Remove_ReportsXpAssemblyUsingModule()
        {
            XpModules.Add(Def, "Fake.C");
            var file = Path.Combine(XpTestRoot.Path, "GodMode.XP.TestXp.asmdef");
            File.WriteAllText(file, "{ \"name\": \"GodMode.XP.TestXp\", \"references\": [\"Evaveo.MRKit.Editor.Tests\"] }");
            try
            {
                var r = XpModules.Remove(Def, "Fake.C", false);
                StringAssert.Contains("attention : code de l'XP : GodMode.XP.TestXp utilise Evaveo.MRKit.Editor.Tests", r);
            }
            finally { File.Delete(file); }
        }

        [Test]
        public void Set_WritesInt_Float_Bool_Enum_Asset()
        {
            XpModules.Add(Def, "Fake.A");
            var path = AssetDatabase.GetAssetPath(Def);
            StringAssert.StartsWith("OK", XpModules.Set(Def, "Fake.A", "m_Count", "7"));
            StringAssert.StartsWith("OK", XpModules.Set(Def, "Fake.A", "m_Speed", "2.5"));
            StringAssert.StartsWith("OK", XpModules.Set(Def, "Fake.A", "m_On", "true"));
            StringAssert.StartsWith("OK", XpModules.Set(Def, "Fake.A", "m_Mode", "Fast"));
            StringAssert.StartsWith("OK", XpModules.Set(Def, "Fake.A", "m_Label", "bonjour"));
            StringAssert.StartsWith("OK", XpModules.Set(Def, "Fake.A", "m_Asset", path));
            var a = (FakeAConfig)Config("Fake.A");
            Assert.AreEqual(7, a.Count);
            Assert.AreEqual(2.5f, a.Speed);
            Assert.IsTrue(a.On);
            Assert.AreEqual(FakeMode.Fast, a.Mode);
            Assert.AreEqual("bonjour", a.Label);
            Assert.AreEqual(Def, a.Asset);
            StringAssert.StartsWith("OK", XpModules.Set(Def, "Fake.A", "m_Asset", ""));
            Assert.IsNull(((FakeAConfig)Config("Fake.A")).Asset);
        }

        [Test]
        public void Set_RejectsBadValue_AndKeepsFiche()
        {
            XpModules.Add(Def, "Fake.A");
            StringAssert.StartsWith("ERREUR Fake.A.m_Mode attend", XpModules.Set(Def, "Fake.A", "m_Mode", "Turbo"));
            StringAssert.StartsWith("ERREUR Fake.A.m_Speed attend", XpModules.Set(Def, "Fake.A", "m_Speed", "2,5"));
            StringAssert.StartsWith("ERREUR Fake.A.m_Count attend", XpModules.Set(Def, "Fake.A", "m_Count", "beaucoup"));
            StringAssert.StartsWith("ERREUR Fake.A.m_Asset attend", XpModules.Set(Def, "Fake.A", "m_Asset", "Assets/Nope.asset"));
            var a = (FakeAConfig)Config("Fake.A");
            Assert.AreEqual(FakeMode.Slow, a.Mode);
            Assert.AreEqual(1f, a.Speed);
            Assert.AreEqual(3, a.Count);
            Assert.IsNull(a.Asset);
        }

        [Test]
        public void Set_UnknownField_IsError()
        {
            XpModules.Add(Def, "Fake.A");
            StringAssert.StartsWith("ERREUR Fake.A.m_Nope", XpModules.Set(Def, "Fake.A", "m_Nope", "1"));
        }

        [Test]
        public void AnyAction_UnknownModule_IsError()
        {
            StringAssert.StartsWith("ERREUR", XpModules.Add(Def, "Nope"));
            StringAssert.StartsWith("ERREUR", XpModules.Remove(Def, "Nope", false));
            StringAssert.StartsWith("ERREUR", XpModules.Set(Def, "Nope", "m_Count", "1"));
            StringAssert.StartsWith("ERREUR", XpModules.Add(null, "Fake.A"));
        }
    }
}
