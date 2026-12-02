using System;
using System.Linq;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Evaveo.MRKit.Editor.Tests
{
    public class ModuleInspectorModelTests
    {
        [Serializable] sealed class ConfigA : ModuleConfig
        {
            public override string ModuleId => "A";
            public override int CurrentVersion => 1;
            public override IMRModule CreateModule() => new PassiveModule(ModuleId);
        }

        [Serializable] sealed class ConfigB : ModuleConfig
        {
            public override string ModuleId => "B";
            public override int CurrentVersion => 1;
            public override IMRModule CreateModule() => new PassiveModule(ModuleId);
        }

        [Serializable] sealed class ConfigC : ModuleConfig
        {
            public override string ModuleId => "C";
            public override int CurrentVersion => 1;
            public override IMRModule CreateModule() => new PassiveModule(ModuleId);
        }

        static ExperienceDefinition Make(params ModuleConfig[] modules)
        {
            var d = ScriptableObject.CreateInstance<ExperienceDefinition>();
            var so = new SerializedObject(d);
            var list = so.FindProperty("m_Modules");
            list.arraySize = modules.Length;
            for (var i = 0; i < modules.Length; i++)
                list.GetArrayElementAtIndex(i).managedReferenceValue = modules[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            return d;
        }

        static ModuleDescriptor NoDescriptor(string id) => null;

        [Test]
        public void Sections_EnabledFirst_InSheetOrder()
        {
            var d = Make(new ConfigC(), new ConfigA { Enabled = false }, new ConfigB());
            var s = ModuleInspectorModel.Sections(d, NoDescriptor);
            CollectionAssert.AreEqual(new[] { "C", "B", "A" }, s.Select(x => x.ModuleId).ToArray());
            CollectionAssert.AreEqual(new[] { 0, 2, 1 }, s.Select(x => x.Index).ToArray());
            Object.DestroyImmediate(d);
        }

        [Test]
        public void Sections_Disabled_HideSettings()
        {
            var d = Make(new ConfigA(), new ConfigB { Enabled = false });
            var s = ModuleInspectorModel.Sections(d, NoDescriptor);
            Assert.IsTrue(s[0].ShowSettings);
            Assert.IsFalse(s[1].ShowSettings);
            Assert.AreEqual("A", s[0].Title);
            Assert.AreEqual("B (désactivé)", s[1].Title);
            Object.DestroyImmediate(d);
        }

        [Test]
        public void Sections_UseDescriptorDisplayName()
        {
            var descriptor = ScriptableObject.CreateInstance<ModuleDescriptor>();
            descriptor.SetForTest("A", "Module A", ModuleCategory.Tools, typeof(ConfigA).FullName);
            var d = Make(new ConfigA(), new ConfigB());
            var s = ModuleInspectorModel.Sections(d, id => id == "A" ? descriptor : null);
            Assert.AreEqual("Module A", s[0].Title);
            Assert.AreEqual("B", s[1].Title);
            Object.DestroyImmediate(d);
            Object.DestroyImmediate(descriptor);
        }

        [Test]
        public void CoreFields_ExcludeLegacyFields()
        {
            var legacy = new[]
            {
                "m_AdminRole", "m_ParticipantRole", "m_SingleRole", "m_Colocalise", "m_PhysicsHands", "m_ProductName",
                "m_PackageId", "m_Icon", "m_Version", "m_VersionCode", "m_AutoIncrement", "m_RenderPipeline", "m_VrRoom",
                "m_FallbackTable", "m_FallbackTableHeight", "m_BudgetRenderers", "m_BudgetTriangles", "m_BudgetTextureMB",
                "m_TargetFps", "m_LightmapMaxSizeAndroid", "m_LightmapCompressionAndroid", "m_BakePrefab",
            };
            CollectionAssert.IsEmpty(ModuleInspectorModel.CoreFields.Intersect(legacy));
            CollectionAssert.AreEqual(new[] { "m_Id", "m_DisplayName", "m_Primary", "m_Accent", "m_Background", "m_Theme",
                "m_Board", "m_Scene", "m_AdminPanel" }, ModuleInspectorModel.CoreFields.ToArray());
        }
    }
}
