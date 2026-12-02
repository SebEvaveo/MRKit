using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Flow;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Catalogue des XP, pilotable en CLI (<c>unity command eval</c>) : chaque méthode renvoie "OK …" ou "ERREUR …"
    /// et ne lève jamais d'exception vers l'appelant.
    /// </summary>
    public static class XpCatalog
    {
        internal static string DefaultRoot => StudioSettings.instance.XpRoot;
        internal const string SceneTemplate = "Packages/com.evaveo.mrkit/Runtime/Core/Templates/XpTemplate.unity";
        internal const string BoardTemplate = "Packages/com.evaveo.mrkit/Runtime/Core/Templates/PF_XpBoard_Base.prefab";
        internal const string RulesTemplate = "Packages/com.evaveo.mrkit/Editor/Modules/Studio/Templates/XpClaude.md.txt";

        static readonly Regex s_IdPattern = new("^[A-Za-z][A-Za-z0-9]*$");
        static readonly string[] s_Folders =
            { "Art/Models", "Art/Materials", "Art/Textures", "Art/Prefabs", "Dev/Scripts", "Dev/Editor", "Dev/Tests", "Dev/UI" };

        /// <summary>Dossier qui contient les XP (remplacé par les tests).</summary>
        internal static string Root = DefaultRoot;

        public static string Create(string id)
        {
            if (string.IsNullOrEmpty(id) || !s_IdPattern.IsMatch(id))
                return $"ERREUR id \"{id}\" invalide : lettres et chiffres uniquement, commençant par une lettre.";
            var root = $"{Root}/{id}";
            if (AssetDatabase.IsValidFolder(root) || Directory.Exists(root) || File.Exists(root))
                return $"ERREUR {root} existe déjà.";
            if (FindDefinition(id) != null)
                return $"ERREUR une XP \"{id}\" existe déjà.";
            foreach (var template in new[] { SceneTemplate, BoardTemplate, RulesTemplate })
                if (!File.Exists(template))
                    return $"ERREUR gabarit introuvable : {template}.";

            var createdFolders = new List<string>();
            try
            {
                EnsureFolder(root, createdFolders);
                foreach (var f in s_Folders)
                    EnsureFolder($"{root}/{f}", createdFolders);

                WriteRulesAndAssembly(id, root, withContent: true);

                var scenePath = $"{root}/{id}.unity";
                var boardPath = $"{root}/Art/Prefabs/PF_{id}_Board.prefab";
                if (!AssetDatabase.CopyAsset(SceneTemplate, scenePath))
                    throw new IOException($"copie de {SceneTemplate} impossible");
                if (!AssetDatabase.CopyAsset(BoardTemplate, boardPath))
                    throw new IOException($"copie de {BoardTemplate} impossible");

                var defPath = $"{root}/{id}.asset";
                var def = ScriptableObject.CreateInstance<ExperienceDefinition>();
                AssetDatabase.CreateAsset(def, defPath);
                var so = new SerializedObject(def);
                so.FindProperty("m_Id").stringValue = id;
                so.FindProperty("m_DisplayName").stringValue = id;
                so.FindProperty("m_Board").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(boardPath);
                so.FindProperty("m_Scene").objectReferenceValue = AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath);
                so.FindProperty("m_ScenePath").stringValue = scenePath;
                PoseDefaultModules(so, id);
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(def);
                AssetDatabase.SaveAssetIfDirty(def);

                AssignDefinitionInScene(scenePath, def);
                XpContentWiring.Schedule(id, scenePath);
                return $"OK XP {id} créée dans {root} (scène {scenePath}, plateau {boardPath}).";
            }
            catch (Exception e)
            {
                // Rollback: remove everything this call created, deepest first.
                for (var i = createdFolders.Count - 1; i >= 0; i--)
                    if (AssetDatabase.IsValidFolder(createdFolders[i]))
                        AssetDatabase.DeleteAsset(createdFolders[i]);
                return $"ERREUR création de {id} annulée : {e.Message}";
            }
        }

        /// <summary>
        /// Fait entrer une XP existante dans le gestionnaire : arborescence, règles, asmdef et fiche, qui référence la
        /// scène <paramref name="existingScenePath"/> telle quelle (rien n'est copié ni déplacé).
        /// </summary>
        public static string Adopt(string id, string existingScenePath)
        {
            if (string.IsNullOrEmpty(id) || !s_IdPattern.IsMatch(id))
                return $"ERREUR id \"{id}\" invalide : lettres et chiffres uniquement, commençant par une lettre.";
            var root = $"{Root}/{id}";
            if (AssetDatabase.IsValidFolder(root) || Directory.Exists(root) || File.Exists(root))
                return $"ERREUR {root} existe déjà.";
            if (FindDefinition(id) != null)
                return $"ERREUR une XP \"{id}\" existe déjà.";
            var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(existingScenePath ?? "");
            if (scene == null)
                return $"ERREUR scène introuvable : {existingScenePath}.";
            if (!File.Exists(RulesTemplate))
                return $"ERREUR gabarit introuvable : {RulesTemplate}.";

            var createdFolders = new List<string>();
            try
            {
                EnsureFolder(root, createdFolders);
                foreach (var f in s_Folders)
                    EnsureFolder($"{root}/{f}", createdFolders);
                WriteRulesAndAssembly(id, root);

                var def = ScriptableObject.CreateInstance<ExperienceDefinition>();
                AssetDatabase.CreateAsset(def, $"{root}/{id}.asset");
                Modify(def, so =>
                {
                    so.FindProperty("m_Id").stringValue = id;
                    so.FindProperty("m_DisplayName").stringValue = id;
                    so.FindProperty("m_Scene").objectReferenceValue = scene;
                    so.FindProperty("m_ScenePath").stringValue = existingScenePath;
                    PoseDefaultModules(so, id);
                });
                return $"OK XP {id} adoptée dans {root} (scène {existingScenePath}).";
            }
            catch (Exception e)
            {
                for (var i = createdFolders.Count - 1; i >= 0; i--)
                    if (AssetDatabase.IsValidFolder(createdFolders[i]))
                        AssetDatabase.DeleteAsset(createdFolders[i]);
                return $"ERREUR adoption de {id} annulée : {e.Message}";
            }
        }

        static void WriteRulesAndAssembly(string id, string root, bool withContent = false)
        {
            var rules = File.ReadAllText(RulesTemplate).Replace("{{ID}}", id).Replace("{{ROOT}}", root);
            File.WriteAllText($"{root}/CLAUDE.md", rules, new UTF8Encoding(false));
            AssetDatabase.ImportAsset($"{root}/CLAUDE.md");

            var asmdefPath = $"{root}/Dev/Scripts/GodMode.XP.{id}.asmdef";
            File.WriteAllText(asmdefPath, AsmdefJson(id), new UTF8Encoding(false));
            // An asmdef without any script raises a console warning: give it a first script. A new XP gets its
            // IXpContent entry point (wired on the scene's XpBootstrap once compiled, see XpContentWiring);
            // an adopted one keeps an empty anchor, its scene already has its own content.
            var anchorPath = withContent ? $"{root}/Dev/Scripts/{id}Content.cs" : $"{root}/Dev/Scripts/{id}Assembly.cs";
            File.WriteAllText(anchorPath, withContent ? ContentStub(id) :
                $"namespace GodMode.XP.{id}\n{{\n    /// <summary>Assembly GodMode.XP.{id} : le code propre à l'XP va dans ce dossier.</summary>\n    static class {id}Assembly {{ }}\n}}\n",
                new UTF8Encoding(false));
            AssetDatabase.ImportAsset(asmdefPath);
            AssetDatabase.ImportAsset(anchorPath);
        }

        public static string List()
        {
            if (!AssetDatabase.IsValidFolder(DefaultRoot))
                return "OK aucune XP (dossier Assets/XPs absent).";
            var lines = AssetDatabase.FindAssets("t:ExperienceDefinition", new[] { DefaultRoot })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Select(p => (path: p, def: AssetDatabase.LoadAssetAtPath<ExperienceDefinition>(p)))
                .Where(x => x.def != null)
                .Select(x => $"{x.def.Id}\t{x.def.DisplayName}\t{x.path}\t{x.def.ScenePath}")
                .ToList();
            return lines.Count == 0 ? "OK aucune XP." : $"OK {lines.Count} XP\n" + string.Join("\n", lines);
        }

        public static string CreateBoard(string id, string boardName)
        {
            try
            {
                var def = FindDefinition(id);
                if (def == null) return Missing(id);
                if (string.IsNullOrEmpty(boardName) || !s_IdPattern.IsMatch(boardName))
                    return $"ERREUR nom de plateau \"{boardName}\" invalide.";
                var folder = Path.GetDirectoryName(AssetDatabase.GetAssetPath(def))?.Replace('\\', '/') + "/Art/Prefabs";
                EnsureFolder(folder, new List<string>());
                var path = $"{folder}/PF_{id}_{boardName}.prefab";
                if (File.Exists(path)) return $"ERREUR {path} existe déjà.";
                if (!AssetDatabase.CopyAsset(BoardTemplate, path)) return $"ERREUR copie de {BoardTemplate} impossible.";
                var r = AssignBoard(id, path);
                return r.StartsWith("OK") ? $"OK plateau {path} créé et assigné à {id}." : r;
            }
            catch (Exception e) { return $"ERREUR {e.Message}"; }
        }

        public static string AssignBoard(string id, string prefabPath)
        {
            try
            {
                var def = FindDefinition(id);
                if (def == null) return Missing(id);
                var board = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                if (board == null) return $"ERREUR aucun prefab à {prefabPath}.";
                Modify(def, so => so.FindProperty("m_Board").objectReferenceValue = board);
                return $"OK plateau de {id} = {prefabPath}.";
            }
            catch (Exception e) { return $"ERREUR {e.Message}"; }
        }

        public static string SetColors(string id, string primaryHex, string accentHex, string backgroundHex)
        {
            try
            {
                var def = FindDefinition(id);
                if (def == null) return Missing(id);
                if (!TryColor(primaryHex, out var primary)) return $"ERREUR couleur \"{primaryHex}\" invalide.";
                if (!TryColor(accentHex, out var accent)) return $"ERREUR couleur \"{accentHex}\" invalide.";
                if (!TryColor(backgroundHex, out var background)) return $"ERREUR couleur \"{backgroundHex}\" invalide.";
                Modify(def, so =>
                {
                    so.FindProperty("m_Primary").colorValue = primary;
                    so.FindProperty("m_Accent").colorValue = accent;
                    so.FindProperty("m_Background").colorValue = background;
                });
                var theme = ApplyTheme(id);
                return theme.StartsWith("OK") ? $"OK couleurs de {id} mises à jour, thème régénéré." : theme;
            }
            catch (Exception e) { return $"ERREUR {e.Message}"; }
        }

        /// <summary>
        /// Writes <c>Dev/UI/&lt;id&gt;Colors.uss</c> (variables <c>--xp-primary</c>, <c>--xp-accent</c>,
        /// <c>--xp-background</c> from the definition) and imports it in the XP's theme (<see cref="ExperienceDefinition.Theme"/>):
        /// an existing .tss is completed, never rewritten; without one, <c>Dev/UI/&lt;id&gt;.tss</c> is created on top of
        /// the Kit's theme and assigned.
        /// </summary>
        public static string ApplyTheme(string id)
        {
            try
            {
                var def = FindDefinition(id);
                if (def == null) return Missing(id);
                var root = Path.GetDirectoryName(AssetDatabase.GetAssetPath(def))?.Replace('\\', '/');
                var ui = $"{root}/Dev/UI";
                EnsureFolder(ui, new List<string>());

                var ussPath = $"{ui}/{id}Colors.uss";
                if (File.Exists(ussPath) && !File.ReadAllText(ussPath).StartsWith(k_GeneratedHeader))
                    return $"ERREUR {ussPath} existe et n'a pas été généré par ApplyTheme : il n'est pas écrasé.";
                File.WriteAllText(ussPath, ThemeUss(id, def), new UTF8Encoding(false));
                AssetDatabase.ImportAsset(ussPath);

                var tssPath = def.Theme != null ? AssetDatabase.GetAssetPath(def.Theme) : $"{ui}/{id}.tss";
                var import = $"@import url(\"/{ussPath}\");";
                if (File.Exists(tssPath))
                {
                    var text = File.ReadAllText(tssPath);
                    if (!text.Contains($"{id}Colors.uss"))
                        File.WriteAllText(tssPath, text.TrimEnd() + "\n" + import + "\n", new UTF8Encoding(false));
                }
                else
                {
                    File.WriteAllText(tssPath,
                        "@import url(\"unity-theme://default\");\n" +
                        $"@import url(\"/{KitTheme}\");\n" +
                        import + "\n",
                        new UTF8Encoding(false));
                }
                AssetDatabase.ImportAsset(tssPath);
                var tss = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.ThemeStyleSheet>(tssPath);
                if (tss == null) return $"ERREUR thème {tssPath} illisible.";
                if (def.Theme != tss)
                    Modify(def, so => so.FindProperty("m_Theme").objectReferenceValue = tss);
                return $"OK thème de {id} : {ussPath} importé dans {tssPath}.";
            }
            catch (Exception e) { return $"ERREUR {e.Message}"; }
        }

        internal const string KitTheme = "Packages/com.evaveo.mrkit/Runtime/Core/UI/Styles/Theme.uss";

        const string k_GeneratedHeader = "/* Généré par XpCatalog.ApplyTheme";

        static string ThemeUss(string id, ExperienceDefinition def) =>
            $"{k_GeneratedHeader} depuis la fiche {id} : ne pas modifier à la main (SetColors le réécrit). */\n" +
            ":root {\n" +
            $"    --xp-primary: #{ColorUtility.ToHtmlStringRGB(def.Primary)};\n" +
            $"    --xp-accent: #{ColorUtility.ToHtmlStringRGB(def.Accent)};\n" +
            $"    --xp-background: #{ColorUtility.ToHtmlStringRGB(def.Background)};\n" +
            "}\n";


        /// <summary>
        /// Modules of a new sheet, in the migrated sheets' order: Studio (product name, package), Lighting, Placement.Table,
        /// Net, Colocation — colocalised, two roles, as XpCatalog always made them. Sheet version 1.
        /// </summary>
        static void PoseDefaultModules(SerializedObject so, string id)
        {
            var modules = so.FindProperty("m_Modules");
            modules.ClearArray();
            foreach (var moduleId in new[] { "Studio", "Lighting", "Placement.Table", "Net", "Colocation" })
            {
                var config = ModuleConfigEditing.CreateConfig(moduleId);
                if (config == null)
                    throw new InvalidOperationException($"module {moduleId} introuvable (descripteur ou type de config)");
                modules.arraySize++;
                modules.GetArrayElementAtIndex(modules.arraySize - 1).managedReferenceValue = config;
            }
            var studio = ModuleConfigEditing.FindModule(so, "Studio");
            studio.FindPropertyRelative("m_ProductName").stringValue = id;
            studio.FindPropertyRelative("m_PackageId").stringValue = "com.godmode." + id.ToLowerInvariant();
            so.FindProperty("m_SheetVersion").intValue = 1;
        }

        public static string SetRoles(string id, string admin, string participant, bool singleRole)
        {
            try
            {
                var def = FindDefinition(id);
                if (def == null) return Missing(id);
                if (string.IsNullOrWhiteSpace(admin)) return "ERREUR le rôle admin doit avoir un libellé.";
                if (!singleRole && string.IsNullOrWhiteSpace(participant))
                    return "ERREUR le rôle participant doit avoir un libellé (ou singleRole = true).";
                var probe = new SerializedObject(def);
                if (ModuleConfigEditing.FindModule(probe, "Net") == null)
                    return $"ERREUR fiche {id} sans module Net : l'ajouter à la fiche";
                Modify(def, so =>
                {
                    var net = ModuleConfigEditing.FindModule(so, "Net");
                    net.FindPropertyRelative("m_AdminRole.Label").stringValue = admin;
                    net.FindPropertyRelative("m_ParticipantRole.Label").stringValue = participant ?? "";
                    net.FindPropertyRelative("m_SingleRole").boolValue = singleRole;
                    // One role: no network nor colocalisation (labels kept in the disabled Net module), as before.
                    net.FindPropertyRelative("m_Enabled").boolValue = !singleRole;
                    var coloc = ModuleConfigEditing.FindModule(so, "Colocation");
                    if (coloc != null)
                        coloc.FindPropertyRelative("m_Enabled").boolValue = !singleRole;
                });
                return $"OK rôles de {id} : {admin} / {(singleRole ? "(rôle unique)" : participant)}.";
            }
            catch (Exception e) { return $"ERREUR {e.Message}"; }
        }

        public static string Open(string id)
        {
            try
            {
                var def = FindDefinition(id);
                if (def == null) return Missing(id);
                var path = ScenePathOf(def);
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return $"ERREUR scène de {id} introuvable.";
                for (var i = 0; i < EditorSceneManager.sceneCount; i++)
                    if (EditorSceneManager.GetSceneAt(i).isDirty)
                        return $"ERREUR la scène ouverte {EditorSceneManager.GetSceneAt(i).path} a des modifications non enregistrées.";
                EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                return $"OK {path} ouverte.";
            }
            catch (Exception e) { return $"ERREUR {e.Message}"; }
        }

        public static string MakeBuildScene(string id)
        {
            try
            {
                var def = FindDefinition(id);
                if (def == null) return Missing(id);
                var path = ScenePathOf(def);
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return $"ERREUR scène de {id} introuvable.";
                EditorBuildSettings.scenes = OnlyEnabled(EditorBuildSettings.scenes, path);
                return $"OK {path} est la seule scène de build activée.";
            }
            catch (Exception e) { return $"ERREUR {e.Message}"; }
        }

        internal static EditorBuildSettingsScene[] OnlyEnabled(EditorBuildSettingsScene[] scenes, string path)
        {
            var list = scenes.Select(s => new EditorBuildSettingsScene(s.path, false)).ToList();
            var index = list.FindIndex(s => s.path == path);
            if (index >= 0) list[index].enabled = true;
            else list.Add(new EditorBuildSettingsScene(path, true));
            return list.ToArray();
        }

        /// <summary>La fiche de l'XP <paramref name="id"/>, ou null.</summary>
        public static ExperienceDefinition Find(string id) => FindDefinition(id);

        internal static ExperienceDefinition FindDefinition(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            var direct = AssetDatabase.LoadAssetAtPath<ExperienceDefinition>($"{Root}/{id}/{id}.asset");
            if (direct != null) return direct;
            foreach (var folder in new[] { Root, DefaultRoot }.Distinct())
            {
                if (!AssetDatabase.IsValidFolder(folder)) continue;
                foreach (var guid in AssetDatabase.FindAssets("t:ExperienceDefinition", new[] { folder }))
                {
                    var def = AssetDatabase.LoadAssetAtPath<ExperienceDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                    if (def != null && def.Id == id) return def;
                }
            }
            return null;
        }

        internal static string ScenePathOf(ExperienceDefinition def) =>
            def.Scene != null ? AssetDatabase.GetAssetPath(def.Scene) : def.ScenePath;

        static string Missing(string id) => $"ERREUR aucune XP \"{id}\".";

        static void Modify(ExperienceDefinition def, Action<SerializedObject> edit)
        {
            var so = new SerializedObject(def);
            edit(so);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(def);
            AssetDatabase.SaveAssetIfDirty(def);
        }

        static bool TryColor(string hex, out Color color)
        {
            color = default;
            if (string.IsNullOrWhiteSpace(hex)) return false;
            hex = hex.Trim();
            if (!hex.StartsWith("#")) hex = "#" + hex;
            return ColorUtility.TryParseHtmlString(hex, out color);
        }

        static void EnsureFolder(string path, List<string> created)
        {
            var parts = path.Split('/');
            var current = parts[0];
            for (var i = 1; i < parts.Length; i++)
            {
                var next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next))
                {
                    if (string.IsNullOrEmpty(AssetDatabase.CreateFolder(current, parts[i])))
                        throw new IOException($"dossier {next} impossible à créer");
                    created.Add(next);
                }
                current = next;
            }
        }

        static string AsmdefJson(string id) =>
            "{\n" +
            $"    \"name\": \"GodMode.XP.{id}\",\n" +
            $"    \"rootNamespace\": \"GodMode.XP.{id}\",\n" +
            "    \"references\": [\"Evaveo.MRKit.Core\", \"Evaveo.MRKit.Flow\", \"Evaveo.MRKit.UI\"],\n" +
            "    \"includePlatforms\": [],\n" +
            "    \"excludePlatforms\": [],\n" +
            "    \"allowUnsafeCode\": false,\n" +
            "    \"overrideReferences\": false,\n" +
            "    \"autoReferenced\": true,\n" +
            "    \"noEngineReferences\": false\n" +
            "}\n";

        internal static string ContentTypeName(string id) => $"GodMode.XP.{id}.{id}Content, GodMode.XP.{id}";

        static string ContentStub(string id) => $@"using Evaveo.MRKit.Core;
using Evaveo.MRKit.Flow;
using Evaveo.MRKit.UI;
using UnityEngine;

namespace GodMode.XP.{id}
{{
    /// <summary>Point d'entrée de l'XP {id} : appelé par XpBootstrap une fois le plateau posé et le rôle connu.</summary>
    public sealed class {id}Content : MonoBehaviour, IXpContent
    {{
        XpContext m_Context;

        public void Begin(XpContext ctx)
        {{
            m_Context = ctx;
            XrUiSetup.EnsureEventSystem(transform);
            XrUiSetup.EnableFarPointing();
            SandboxLog.Ok(""{id.ToLowerInvariant()}: started"");
        }}

        public void End()
        {{
            m_Context = null;
        }}
    }}
}}
".Replace("\r\n", "\n");

        static void AssignDefinitionInScene(string scenePath, ExperienceDefinition def)
        {
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            try
            {
                var bootstrap = scene.GetRootGameObjects()
                    .SelectMany(go => go.GetComponentsInChildren<XpBootstrap>(true))
                    .FirstOrDefault();
                if (bootstrap == null) throw new InvalidOperationException($"aucun XpBootstrap dans {scenePath}");
                var so = new SerializedObject(bootstrap);
                so.FindProperty("m_Definition").objectReferenceValue = def;
                so.ApplyModifiedPropertiesWithoutUndo();
                if (!EditorSceneManager.SaveScene(scene))
                    throw new IOException($"enregistrement de {scenePath} impossible");
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
