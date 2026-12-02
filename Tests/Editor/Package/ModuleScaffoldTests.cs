using System;
using System.Linq;
using Evaveo.MRKit.Core.Modules;
using Evaveo.MRKit.Editor.Modules;
using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Editor.Package.Tests
{
    public class ModuleScaffoldTests
    {
        [Serializable] class VersionDefine { public string name; public string expression; public string define; }
        [Serializable] class Asmdef
        {
            public string name; public string[] references; public string[] includePlatforms;
            public string[] defineConstraints; public VersionDefine[] versionDefines;
        }

        static ModuleSpec Spec(string package = null)
        {
            Assert.IsTrue(ModuleScaffold.TryParse("Foo.Bar", "Contenu", package, out var spec, out var error), error);
            return spec;
        }

        static string File(ModuleSpec spec, string suffix) => ModuleScaffold.Plan(spec, "0.1.0").Single(f => f.RelativePath.EndsWith(suffix)).Text;

        [Test] public void TryParse_AcceptsFrenchCategory()
        {
            Assert.IsTrue(ModuleScaffold.TryParse("Foo", "Médias", null, out var spec, out _));
            Assert.AreEqual(ModuleCategory.Media, spec.Category);
            Assert.IsTrue(ModuleScaffold.TryParse("Foo", "tools", null, out spec, out _));
            Assert.AreEqual(ModuleCategory.Tools, spec.Category);
        }

        [Test] public void TryParse_RejectsUnknownCategory() =>
            Assert.IsFalse(ModuleScaffold.TryParse("Foo", "Cuisine", null, out _, out _));

        [Test] public void TryParse_SplitsPackageAndVersion()
        {
            Assert.IsTrue(ModuleScaffold.TryParse("Foo", "Outils", "com.unity.localization@1.5.0", out var spec, out _));
            Assert.AreEqual("com.unity.localization", spec.PackageName);
            Assert.AreEqual("1.5.0", spec.PackageMinVersion);
        }

        [Test] public void Validate_RejectsBadId()
        {
            foreach (var id in new[] { "foo", "Foo..Bar", "Core" })
            {
                var spec = new ModuleSpec { Id = id, Category = ModuleCategory.Tools };
                Assert.IsNotEmpty(ModuleScaffold.Validate(spec, Array.Empty<string>(), _ => false, true), id);
            }
        }

        [Test] public void Validate_RejectsExistingId() =>
            Assert.IsNotEmpty(ModuleScaffold.Validate(Spec(), new[] { "Foo.Bar" }, _ => false, true));

        [Test] public void Validate_RejectsExistingFolder() =>
            Assert.IsNotEmpty(ModuleScaffold.Validate(Spec(), Array.Empty<string>(), _ => true, true));

        [Test] public void Validate_RejectsReadOnlyPackage() =>
            Assert.IsNotEmpty(ModuleScaffold.Validate(Spec(), Array.Empty<string>(), _ => false, false));

        [Test] public void Plan_ListsSixFiles_AtExpectedPaths()
        {
            CollectionAssert.AreEquivalent(new[]
            {
                "Runtime/Modules/Foo.Bar/Evaveo.MRKit.Foo.Bar.asmdef",
                "Runtime/Modules/Foo.Bar/FooBarModule.cs",
                "Runtime/Modules/Foo.Bar/FooBarConfig.cs",
                "Tests/Editor/Modules/Foo.Bar/Evaveo.MRKit.Foo.Bar.Tests.asmdef",
                "Tests/Editor/Modules/Foo.Bar/FooBarModuleTests.cs",
                "Documentation~/Foo.Bar.md",
            }, ModuleScaffold.Plan(Spec(), "0.1.0").Select(f => f.RelativePath).ToArray());
        }

        [Test] public void Asmdef_ReferencesCoreOnly_WithoutConstraints_WhenNoPackage()
        {
            var a = JsonUtility.FromJson<Asmdef>(File(Spec(), "Foo.Bar.asmdef"));
            Assert.AreEqual("Evaveo.MRKit.Foo.Bar", a.name);
            CollectionAssert.AreEqual(new[] { "Evaveo.MRKit.Core" }, a.references);
            Assert.IsEmpty(a.defineConstraints);
            Assert.IsEmpty(a.versionDefines);
        }

        [Test] public void Asmdef_HasVersionDefineAndConstraint_WhenPackageRequired()
        {
            var a = JsonUtility.FromJson<Asmdef>(File(Spec("com.unity.localization@1.5.0"), "Foo.Bar.asmdef"));
            CollectionAssert.AreEqual(new[] { "MRKIT_FOO_BAR" }, a.defineConstraints);
            Assert.AreEqual("com.unity.localization", a.versionDefines[0].name);
            Assert.AreEqual("1.5.0", a.versionDefines[0].expression);
            Assert.AreEqual("MRKIT_FOO_BAR", a.versionDefines[0].define);
        }

        [Test] public void TestAsmdef_SharesDefineConstraint()
        {
            var a = JsonUtility.FromJson<Asmdef>(File(Spec("com.unity.localization"), "Tests.asmdef"));
            CollectionAssert.Contains(a.defineConstraints, "UNITY_INCLUDE_TESTS");
            CollectionAssert.Contains(a.defineConstraints, "MRKIT_FOO_BAR");
            CollectionAssert.AreEqual(new[] { "Editor" }, a.includePlatforms);
        }

        [Test] public void ModuleClass_DeclaresId()
        {
            var text = File(Spec(), "FooBarModule.cs");
            StringAssert.Contains("namespace Evaveo.MRKit.Foo.Bar", text);
            StringAssert.Contains("public sealed class FooBarModule : IMRModule", text);
            StringAssert.Contains("Id => \"Foo.Bar\"", text);
        }

        [Test] public void Config_CreatesModule()
        {
            var text = File(Spec(), "FooBarConfig.cs");
            StringAssert.Contains("public sealed class FooBarConfig : ModuleConfig", text);
            StringAssert.Contains("CreateModule() => new FooBarModule()", text);
            StringAssert.Contains("CurrentVersion => 1", text);
        }

        [Test] public void DocPage_HasRequiredSections()
        {
            var text = File(Spec(), "Foo.Bar.md");
            foreach (var h in ModuleScaffold.DocSections)
                StringAssert.Contains(h, text);
        }

        [Test] public void DefineSymbol_UppercasesAndReplacesDots()
        {
            Assert.AreEqual("MRKIT_PLATFORM_ANDROIDXR", ModuleScaffold.DefineSymbol("Platform.AndroidXR"));
            Assert.AreEqual("PlacementTable", ModuleScaffold.TypePrefix("Placement.Table"));
        }
    }
}
