using System.Collections.Generic;
using System.IO;
using System.Linq;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.Editor.Modules
{
    /// <summary>Écrit le squelette de <see cref="ModuleScaffold"/> dans le paquet, crée le descripteur et la ligne du CHANGELOG.</summary>
    public static class ModuleScaffoldWriter
    {
        public static string PackageVersion()
        {
            var info = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(MRKitPaths.Root + "/package.json");
            return info?.version ?? "0.0.0";
        }

        public static bool PackageWritable()
        {
            var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(ModuleDescriptor).Assembly);
            return info != null && info.source == UnityEditor.PackageManager.PackageSource.Embedded;
        }

        public static IEnumerable<string> ExistingIds() =>
            AssetDatabase.FindAssets("t:ModuleDescriptor")
                .Select(g => AssetDatabase.LoadAssetAtPath<ModuleDescriptor>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(d => d != null).Select(d => d.Id);

        /// <summary>« OK … » / « ERREUR … ». Refuse tout si un seul des chemins existe déjà.</summary>
        public static string Create(string id, string category, string package)
        {
            if (!ModuleScaffold.TryParse(id, category, package, out var spec, out var error)) return "ERREUR " + error;
            var errors = ModuleScaffold.Validate(spec, ExistingIds(), rel => Directory.Exists(Path.Combine(MRKitPaths.Root, rel)), PackageWritable());
            if (errors.Count > 0) return "ERREUR " + string.Join(" ; ", errors);
            var version = PackageVersion();
            var files = ModuleScaffold.Plan(spec, version);
            return Write(spec, files, version);
        }

        public static string Write(ModuleSpec spec, IReadOnlyList<ScaffoldFile> files, string coreVersion)
        {
            var root = MRKitPaths.Root;
            foreach (var f in files)
                if (File.Exists(Path.Combine(root, f.RelativePath))) return $"ERREUR {f.RelativePath} existe déjà";
            foreach (var f in files)
            {
                var path = Path.Combine(root, f.RelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, f.Text);
            }
            AssetDatabase.Refresh();

            var prefix = ModuleScaffold.TypePrefix(spec.Id);
            var descriptor = ScriptableObject.CreateInstance<ModuleDescriptor>();
            var assetPath = $"{root}/Runtime/Modules/{spec.Id}/{prefix}.asset";
            AssetDatabase.CreateAsset(descriptor, assetPath);
            var so = new SerializedObject(descriptor);
            so.FindProperty("m_Id").stringValue = spec.Id;
            so.FindProperty("m_DisplayName").stringValue = spec.Id;
            so.FindProperty("m_Category").enumValueIndex = (int)spec.Category;
            so.FindProperty("m_Version").stringValue = "0.1.0";
            so.FindProperty("m_MinCoreVersion").stringValue = coreVersion;
            so.FindProperty("m_DocPath").stringValue = $"Documentation~/{spec.Id}.md";
            so.FindProperty("m_ConfigType").stringValue = $"Evaveo.MRKit.{spec.Id}.{prefix}Config";
            var packages = so.FindProperty("m_RequiredPackages");
            packages.arraySize = string.IsNullOrEmpty(spec.PackageName) ? 0 : 1;
            if (packages.arraySize == 1)
            {
                packages.GetArrayElementAtIndex(0).FindPropertyRelative("Name").stringValue = spec.PackageName;
                packages.GetArrayElementAtIndex(0).FindPropertyRelative("MinVersion").stringValue = spec.PackageMinVersion ?? "";
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();

            var changelog = Path.Combine(root, "CHANGELOG.md");
            if (File.Exists(changelog))
            {
                var text = File.ReadAllText(changelog);
                const string head = "## [Unreleased]";
                var i = text.IndexOf(head, System.StringComparison.Ordinal);
                if (i >= 0)
                {
                    var end = text.IndexOf('\n', i);
                    text = text.Insert(end + 1, $"- {spec.Id} : nouveau module.\n");
                    File.WriteAllText(changelog, text);
                }
            }
            AssetDatabase.Refresh();
            return $"OK module {spec.Id} créé ({files.Count} fichiers + descripteur), recompilation en cours";
        }
    }
}
