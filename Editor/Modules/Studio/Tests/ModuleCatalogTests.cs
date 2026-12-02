using System;
using System.Linq;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.Editor.Tests
{
    [Serializable]
    public sealed class CatalogTestConfig : ModuleConfig
    {
        public override string ModuleId => "Test.Catalog";
        public override int CurrentVersion => 1;
        public override IMRModule CreateModule() => null;
    }

    public class ModuleCatalogTests
    {
        const string Folder = "Assets/__MRKitTestTemp/Tmp";

        static ModuleDescriptor Make(string id, string configType = null)
        {
            var d = ScriptableObject.CreateInstance<ModuleDescriptor>();
            d.SetForTest(id, id, ModuleCategory.Tools, configType ?? typeof(CatalogTestConfig).FullName);
            return d;
        }

        [SetUp]
        public void SetUp()
        {
            if (!AssetDatabase.IsValidFolder(Folder)) { if (!AssetDatabase.IsValidFolder("Assets/__MRKitTestTemp")) AssetDatabase.CreateFolder("Assets", "__MRKitTestTemp"); AssetDatabase.CreateFolder("Assets/__MRKitTestTemp", "Tmp"); }
        }

        [TearDown]
        public void TearDown() => AssetDatabase.DeleteAsset(Folder);

        [Test]
        public void Find_ReturnsDescriptorById()
        {
            AssetDatabase.CreateAsset(Make("Test.Catalog"), Folder + "/MD_TestCatalog.asset");
            var found = ModuleCatalog.Find("Test.Catalog");
            Assert.IsNotNull(found);
            Assert.AreEqual("Test.Catalog", found.Id);
        }

        [Test]
        public void Find_Unknown_ReturnsNull() => Assert.IsNull(ModuleCatalog.Find("Nope.Never"));

        [Test]
        public void ConfigTypeOf_ResolvesFullName()
        {
            Assert.AreEqual(typeof(CatalogTestConfig), ModuleCatalog.ConfigTypeOf(Make("Test.Catalog")));
            Assert.IsNull(ModuleCatalog.ConfigTypeOf(Make("Test.Catalog", "No.Such.Type")));
        }

        [Test]
        public void Problems_ReportsDuplicateId()
        {
            var problems = ModuleCatalog.Problems(new[] { Make("Test.Catalog"), Make("Test.Catalog") });
            Assert.IsTrue(problems.Any(p => p.StartsWith("ERREUR") && p.Contains("Test.Catalog")), string.Join("\n", problems));
        }

        [Test]
        public void Problems_ReportsUnknownConfigType()
        {
            var problems = ModuleCatalog.Problems(new[] { Make("Test.Catalog", "No.Such.Type") });
            Assert.IsTrue(problems.Any(p => p.StartsWith("ERREUR") && p.Contains("No.Such.Type")), string.Join("\n", problems));
            Assert.IsNotEmpty(ModuleCatalog.Problems(new[] { Make("Other.Id") }), "ModuleId différent du descripteur");
            Assert.IsEmpty(ModuleCatalog.Problems(new[] { Make("Test.Catalog") }));
        }

        [Test]
        public void FindModule_ReturnsElementByModuleId()
        {
            var def = ScriptableObject.CreateInstance<ExperienceDefinition>();
            def.ReplaceModules(new ModuleConfig[] { new CatalogTestConfig() }, null, 1);
            var so = new SerializedObject(def);
            var element = ModuleConfigEditing.FindModule(so, "Test.Catalog");
            Assert.IsNotNull(element);
            Assert.IsInstanceOf<CatalogTestConfig>(element.managedReferenceValue);
            Assert.IsNull(ModuleConfigEditing.FindModule(so, "Absent"));
            UnityEngine.Object.DestroyImmediate(def);
        }
    }
}
