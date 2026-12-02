using System;
using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Evaveo.MRKit.Flow.Tests
{
    public class XpBootstrapModulesTests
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
            so.FindProperty("m_SheetVersion").intValue = 1;
            so.ApplyModifiedPropertiesWithoutUndo();
            return d;
        }

        static string[] Ids(IEnumerable<IMRModule> modules) => modules.Select(m => m.Id).ToArray();

        [Test]
        public void ModulesOf_SkipsDisabled()
        {
            var d = Make(new ConfigA(), new ConfigB { Enabled = false }, new ConfigC());
            CollectionAssert.AreEqual(new[] { "A", "C" }, Ids(XpBootstrap.ModulesOf(d)));
            Object.DestroyImmediate(d);
        }

        [Test]
        public void ModulesOf_KeepsSheetOrder()
        {
            var d = Make(new ConfigC(), new ConfigA(), new ConfigB());
            CollectionAssert.AreEqual(new[] { "C", "A", "B" }, Ids(XpBootstrap.ModulesOf(d)));
            Object.DestroyImmediate(d);
        }

        [Test]
        public void ModulesOf_NullSheet_Empty()
        {
            CollectionAssert.IsEmpty(XpBootstrap.ModulesOf(null));
        }
    }
}
