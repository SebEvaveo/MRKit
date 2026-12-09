using System.Linq;
using Evaveo.MRKit.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.Editor.Tests
{
    static class XpTestRoot
    {
        internal const string Path = "Assets/XPs/__TestXp";

        internal static bool Begin()
        {
            var createdXps = !AssetDatabase.IsValidFolder("Assets/XPs");
            XpCatalog.Root = Path;
            return createdXps;
        }

        internal static void End(bool createdXps)
        {
            XpCatalog.Root = XpCatalog.DefaultRoot;
            AssetDatabase.DeleteAsset(Path);
            if (createdXps && AssetDatabase.IsValidFolder("Assets/XPs")
                && AssetDatabase.GetSubFolders("Assets/XPs").Length == 0
                && AssetDatabase.FindAssets("", new[] { "Assets/XPs" }).Length == 0)
                AssetDatabase.DeleteAsset("Assets/XPs");
        }
    }

    public sealed class XpCatalogTests
    {
        const string Root = XpTestRoot.Path;
        bool m_CreatedXps;
        EditorBuildSettingsScene[] m_Scenes;

        [SetUp]
        public void SetUp()
        {
            m_Scenes = EditorBuildSettings.scenes;
            m_CreatedXps = XpTestRoot.Begin();
        }

        [TearDown]
        public void TearDown()
        {
            EditorBuildSettings.scenes = m_Scenes;
            XpTestRoot.End(m_CreatedXps);
        }

        [Test]
        public void FindReturnsDefinitionOrNull()
        {
            StringAssert.StartsWith("OK", XpCatalog.Create("Trouve"));
            Assert.AreEqual("Trouve", XpCatalog.Find("Trouve").Id);
            Assert.IsNull(XpCatalog.Find("Inconnue"));
        }

        [Test]
        public void CreateMakesTreeAssetSceneBoardAndRules()
        {
            var result = XpCatalog.Create("Musee");
            StringAssert.StartsWith("OK", result);
            var root = Root + "/Musee";
            foreach (var f in new[] { "Art/Models", "Art/Materials", "Art/Textures", "Art/Prefabs", "Dev/Scripts", "Dev/Editor", "Dev/Tests", "Dev/UI" })
                Assert.IsTrue(AssetDatabase.IsValidFolder(root + "/" + f), f);
            var rules = AssetDatabase.LoadAssetAtPath<TextAsset>(root + "/CLAUDE.md");
            Assert.IsNotNull(rules);
            StringAssert.Contains("Musee", rules.text);
            StringAssert.DoesNotContain("{{", rules.text);
            var asmdef = AssetDatabase.LoadAssetAtPath<UnityEditorInternal.AssemblyDefinitionAsset>(root + "/Dev/Scripts/GodMode.XP.Musee.asmdef");
            Assert.IsNotNull(asmdef);
            StringAssert.Contains("Evaveo.MRKit.Core", asmdef.text);
            StringAssert.Contains("Evaveo.MRKit.UI", asmdef.text);
            // XP sans code (2026-12-07) : pas de MuseeContent, l'entrée est XpContent du Kit ; un ancrage vide évite le
            // warning de l'asmdef sans script.
            Assert.IsFalse(System.IO.File.Exists(root + "/Dev/Scripts/MuseeContent.cs"), "MuseeContent.cs");
            StringAssert.Contains("namespace GodMode.XP.Musee", System.IO.File.ReadAllText(root + "/Dev/Scripts/MuseeAssembly.cs"));
            var def = AssetDatabase.LoadAssetAtPath<ExperienceDefinition>(root + "/Musee.asset");
            Assert.IsNotNull(def);
            Assert.AreEqual("Musee", def.Id);
            Assert.AreEqual(root + "/Musee.unity", AssetDatabase.GetAssetPath(def.Scene));
            Assert.AreEqual(root + "/Musee.unity", def.ScenePath);
            Assert.AreEqual(root + "/Art/Prefabs/PF_Musee_Board.prefab", AssetDatabase.GetAssetPath(def.Board));
            Assert.IsTrue(def.Validate(out var error), error);
            StringAssert.Contains("m_Definition: {fileID: 11400000, guid: " + AssetDatabase.AssetPathToGUID(root + "/Musee.asset"),
                System.IO.File.ReadAllText(root + "/Musee.unity"));
        }

        [Test]
        public void ContentWiringSkipsAMissingScene()
        {
            StringAssert.StartsWith("OK", XpContentWiring.Wire("Absente", Root + "/Absente/Absente.unity"));
        }

        [Test]
        public void CreateRejectsDuplicateAndInvalidNames()
        {
            StringAssert.StartsWith("OK", XpCatalog.Create("Musee"));
            var before = AssetDatabase.GetSubFolders(Root);
            StringAssert.StartsWith("ERREUR", XpCatalog.Create("Musee"));
            StringAssert.StartsWith("ERREUR", XpCatalog.Create("9 bad"));
            StringAssert.StartsWith("ERREUR", XpCatalog.Create(""));
            CollectionAssert.AreEquivalent(before, AssetDatabase.GetSubFolders(Root));
            Assert.IsFalse(AssetDatabase.IsValidFolder(Root + "/9 bad"));
        }

        [Test]
        public void MakeBuildSceneLeavesOnlyOneEnabled()
        {
            StringAssert.StartsWith("OK", XpCatalog.Create("Musee"));
            StringAssert.StartsWith("OK", XpCatalog.MakeBuildScene("Musee"));
            var enabled = EditorBuildSettings.scenes.Where(s => s.enabled).ToArray();
            Assert.AreEqual(1, enabled.Length);
            Assert.AreEqual(Root + "/Musee/Musee.unity", enabled[0].path);
        }

        [Test]
        public void ListShowsCreatedXp()
        {
            StringAssert.StartsWith("OK", XpCatalog.Create("Musee"));
            StringAssert.Contains("Musee", XpCatalog.List());
        }

        [Test]
        public void SetColorsAndRolesUpdateDefinition()
        {
            StringAssert.StartsWith("OK", XpCatalog.Create("Musee"));
            StringAssert.StartsWith("OK", XpCatalog.SetColors("Musee", "#FF0000", "00FF00", "#0000FF"));
            StringAssert.StartsWith("OK", XpCatalog.SetRoles("Musee", "Guide", "Visiteur", false));
            StringAssert.StartsWith("ERREUR", XpCatalog.SetColors("Musee", "pas", "#000", "#000"));
            StringAssert.StartsWith("ERREUR", XpCatalog.SetRoles("Inconnu", "a", "b", false));
            var def = AssetDatabase.LoadAssetAtPath<ExperienceDefinition>(Root + "/Musee/Musee.asset");
            Assert.AreEqual(Color.red, def.Primary);
            Assert.AreEqual(Color.green, def.Accent);
            var net = ModuleConfigEditing.FindModule(new SerializedObject(def), "Net");
            Assert.AreEqual("Guide", net.FindPropertyRelative("m_AdminRole.Label").stringValue);
            Assert.AreEqual("Visiteur", net.FindPropertyRelative("m_ParticipantRole.Label").stringValue);
        }

        [Test]
        public void AdoptCreatesTreeAndDefinitionPointingToExistingScene()
        {
            var result = XpCatalog.Adopt("Ancienne", XpCatalog.SceneTemplate);
            StringAssert.StartsWith("OK", result);
            var root = Root + "/Ancienne";
            foreach (var f in new[] { "Art/Prefabs", "Dev/Scripts", "Dev/UI" })
                Assert.IsTrue(AssetDatabase.IsValidFolder(root + "/" + f), f);
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<TextAsset>(root + "/CLAUDE.md"));
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<UnityEditorInternal.AssemblyDefinitionAsset>(root + "/Dev/Scripts/GodMode.XP.Ancienne.asmdef"));
            var def = AssetDatabase.LoadAssetAtPath<ExperienceDefinition>(root + "/Ancienne.asset");
            Assert.IsNotNull(def);
            Assert.AreEqual("Ancienne", def.Id);
            Assert.AreEqual(XpCatalog.SceneTemplate, AssetDatabase.GetAssetPath(def.Scene));
            Assert.AreEqual(XpCatalog.SceneTemplate, def.ScenePath);
            Assert.IsFalse(System.IO.File.Exists(root + "/Ancienne.unity"), "the template must not be copied");
            StringAssert.StartsWith("ERREUR", XpCatalog.Adopt("Ancienne", XpCatalog.SceneTemplate));
        }

        [Test]
        public void AdoptRejectsMissingScene()
        {
            StringAssert.StartsWith("ERREUR", XpCatalog.Adopt("Fantome", "Assets/nope.unity"));
            Assert.IsFalse(AssetDatabase.IsValidFolder(Root + "/Fantome"));
        }

        [Test]
        public void ApplyThemeWritesVariables()
        {
            StringAssert.StartsWith("OK", XpCatalog.Create("Musee"));
            StringAssert.StartsWith("OK", XpCatalog.SetColors("Musee", "#FF0000", "#00FF00", "#0000FF"));   // Calls ApplyTheme.
            var uss = Root + "/Musee/Dev/UI/MuseeColors.uss";
            var text = System.IO.File.ReadAllText(uss);
            StringAssert.Contains("--xp-primary: #FF0000", text);
            StringAssert.Contains("--xp-accent: #00FF00", text);
            StringAssert.Contains("--xp-background: #0000FF", text);
            var def = XpCatalog.Find("Musee");
            Assert.IsNotNull(def.Theme, "a theme is created and assigned");
            var tss = AssetDatabase.GetAssetPath(def.Theme);
            StringAssert.Contains("MuseeColors.uss", System.IO.File.ReadAllText(tss));
            StringAssert.Contains("Runtime/Core/UI/Styles/Theme.uss", System.IO.File.ReadAllText(tss));

            // An existing theme is completed, not replaced; a second call adds the import only once.
            System.IO.File.AppendAllText(tss, "\n/* hand-written */\n");
            StringAssert.StartsWith("OK", XpCatalog.ApplyTheme("Musee"));
            var after = System.IO.File.ReadAllText(tss);
            StringAssert.Contains("hand-written", after);
            Assert.AreEqual(after.IndexOf("MuseeColors.uss"), after.LastIndexOf("MuseeColors.uss"));
            Assert.AreEqual(tss, AssetDatabase.GetAssetPath(XpCatalog.Find("Musee").Theme));

            // A hand-written file of the same name is never overwritten.
            System.IO.File.WriteAllText(uss, ":root { --mine: #123456; }\n");
            StringAssert.StartsWith("ERREUR", XpCatalog.ApplyTheme("Musee"));
            StringAssert.Contains("--mine", System.IO.File.ReadAllText(uss));
        }

        [Test]
        public void CreateBoardAssignsNewBoard()
        {
            StringAssert.StartsWith("OK", XpCatalog.Create("Musee"));
            StringAssert.StartsWith("OK", XpCatalog.CreateBoard("Musee", "Salle"));
            var def = AssetDatabase.LoadAssetAtPath<ExperienceDefinition>(Root + "/Musee/Musee.asset");
            Assert.AreEqual(Root + "/Musee/Art/Prefabs/PF_Musee_Salle.prefab", AssetDatabase.GetAssetPath(def.Board));
            StringAssert.StartsWith("ERREUR", XpCatalog.AssignBoard("Musee", "Assets/nope.prefab"));
        }
    }

    public sealed class XpBuildTests
    {
        bool m_CreatedXps;

        [SetUp]
        public void SetUp() => m_CreatedXps = XpTestRoot.Begin();

        [TearDown]
        public void TearDown() => XpTestRoot.End(m_CreatedXps);

        [Test]
        public void SettingsRestoredAfterFailedBuild()
        {
            StringAssert.StartsWith("OK", XpCatalog.Create("Musee"));
            var product = PlayerSettings.productName;
            var version = PlayerSettings.bundleVersion;
            var code = PlayerSettings.Android.bundleVersionCode;
            var scenes = EditorBuildSettings.scenes.Select(s => s.path + s.enabled).ToArray();
            var result = XpBuild.Build("Musee", "");
            StringAssert.StartsWith("ERREUR", result);
            Assert.IsTrue(XpBuild.LastBuildAppliedSettings, "the definition's settings must be applied before the failure");
            Assert.AreEqual(product, PlayerSettings.productName);
            Assert.AreEqual(version, PlayerSettings.bundleVersion);
            Assert.AreEqual(code, PlayerSettings.Android.bundleVersionCode);
            Assert.AreEqual(1, XpCatalog.Find("Musee").Studio().VersionCode, "a failed build must not consume a version");
            CollectionAssert.AreEqual(scenes, EditorBuildSettings.scenes.Select(s => s.path + s.enabled).ToArray());
        }

        [Test]
        public void DefaultApkPathCarriesTheVersion() =>
            Assert.AreEqual("Builds/Musee/Musee-1.0.3.apk", XpBuild.DefaultApkPath("Musee", "1.0.3"));
    }
}
