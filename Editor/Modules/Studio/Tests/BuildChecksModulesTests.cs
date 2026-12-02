using System;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Evaveo.MRKit.Editor.Tests
{
    public class BuildChecksModulesTests
    {
        [Serializable] sealed class ConfigA : ModuleConfig
        {
            public override string ModuleId => "A";
            public override int CurrentVersion => 1;
            public override IMRModule CreateModule() => new PassiveModule(ModuleId);
        }

        GameObject m_Board;

        [SetUp] public void SetUp() => m_Board = new GameObject("board");
        [TearDown] public void TearDown() => Object.DestroyImmediate(m_Board);

        ExperienceDefinition Make(int sheetVersion, params ModuleConfig[] modules)
        {
            var d = ScriptableObject.CreateInstance<ExperienceDefinition>();
            var so = new SerializedObject(d);
            so.FindProperty("m_Id").stringValue = "Musee";
            so.FindProperty("m_Board").objectReferenceValue = m_Board;
            var list = so.FindProperty("m_Modules");
            list.arraySize = modules.Length;
            for (var i = 0; i < modules.Length; i++)
                list.GetArrayElementAtIndex(i).managedReferenceValue = modules[i];
            so.FindProperty("m_SheetVersion").intValue = sheetVersion;
            so.ApplyModifiedPropertiesWithoutUndo();
            return d;
        }

        [Test]
        public void ModulesCheck_Blocks_WhenNotMigrated()
        {
            var d = Make(0, new BuildConfig());
            var check = BuildChecks.ModulesCheck(d);
            Assert.AreEqual(CheckLevel.Block, check.Level);
            StringAssert.Contains("non migrée", check.Detail);
            Object.DestroyImmediate(d);
        }

        [Test]
        public void ModulesCheck_Blocks_WithoutStudio()
        {
            var d = Make(1, new ConfigA());
            var check = BuildChecks.ModulesCheck(d);
            Assert.AreEqual(CheckLevel.Block, check.Level);
            StringAssert.Contains("Studio", check.Detail);
            Object.DestroyImmediate(d);
        }

        [Test]
        public void ModulesCheck_Ok_ListsModuleIds()
        {
            var d = Make(1, new BuildConfig(), new ConfigA(), new ConfigA2 { Enabled = false });
            var check = BuildChecks.ModulesCheck(d);
            Assert.AreEqual(CheckLevel.Ok, check.Level, check.Detail);
            StringAssert.Contains("Studio", check.Detail);
            StringAssert.Contains("A", check.Detail);
            StringAssert.DoesNotContain("Off", check.Detail);
            Object.DestroyImmediate(d);
        }

        [Serializable] sealed class ConfigA2 : ModuleConfig
        {
            public override string ModuleId => "Off";
            public override int CurrentVersion => 1;
            public override IMRModule CreateModule() => new PassiveModule(ModuleId);
        }
    }
}
