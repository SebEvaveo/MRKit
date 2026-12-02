using System.Linq;
using Evaveo.MRKit.Core;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Paquets Unity requis par les modules, au niveau projet : version installée, XP qui les utilisent, modules
    /// disponibles. Un paquet n'est retiré que par le bouton, après confirmation (jamais automatiquement).
    /// </summary>
    internal sealed class ModulePackagesWindow : EditorWindow
    {
        [MenuItem("MRKit/Paquets des modules")]
        static void Open() => GetWindow<ModulePackagesWindow>("Paquets des modules").minSize = new Vector2(480, 320);

        void OnFocus() => Rebuild();

        void CreateGUI() => Rebuild();

        void Rebuild()
        {
            var root = rootVisualElement;
            root.Clear();
            var scroll = new ScrollView();
            scroll.style.paddingLeft = scroll.style.paddingRight = 10;
            root.Add(scroll);
            var installed = (System.Func<string, string>)XpModules.Packages.InstalledVersion;
            var xps = AssetDatabase.FindAssets("t:" + nameof(ExperienceDefinition))
                .Select(g => AssetDatabase.LoadAssetAtPath<ExperienceDefinition>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(x => x != null).ToList();
            var all = XpModules.Descriptors();

            scroll.Add(Title("Paquets requis par les modules"));
            var usage = ModulePackageUsage.Compute(all, xps, installed);
            if (usage.Count == 0) scroll.Add(new Label("Aucun module ne requiert de paquet Unity."));
            foreach (var u in usage)
            {
                var row = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, marginTop = 4 } };
                var text = $"{u.Name}  —  {(u.InstalledVersion != null ? "v" + u.InstalledVersion : "absent")}  —  " +
                           (u.NeededBy.Count > 0 ? string.Join(", ", u.NeededBy) : "inutilisé par toutes les XP");
                row.Add(new Label(text) { style = { flexGrow = 1, whiteSpace = WhiteSpace.Normal } });
                if (u.InstalledVersion != null && u.NeededBy.Count == 0)
                {
                    var name = u.Name;
                    row.Add(new Button(() =>
                    {
                        if (!EditorUtility.DisplayDialog("Retirer un paquet", $"Retirer {name} du projet ? Aucune XP ne l'utilise " +
                                                         "(modules désactivés seulement). Le projet se recompilera.", "Retirer", "Annuler"))
                            return;
                        Client.Remove(name);
                        Debug.Log($"[Modules] retrait demandé : {name}");
                    }) { text = "Retirer" });
                }
                scroll.Add(row);
            }

            scroll.Add(Title("Modules"));
            foreach (var (d, available) in ModulePackageUsage.Modules(all, installed))
                scroll.Add(new Label($"{(available ? "✓" : "✕")}  {d.DisplayName ?? d.Id} ({d.Id})" +
                                     (available ? "" : "  — indisponible : " + string.Join(", ", d.RequiredPackages
                                         .Where(p => installed(p.Name) == null || PackageManagerGateway.CompareVersions(installed(p.Name), p.MinVersion) < 0)
                                         .Select(XpModules.PackageId))))
                    { style = { whiteSpace = WhiteSpace.Normal } });
        }

        static Label Title(string text) =>
            new(text) { style = { unityFontStyleAndWeight = FontStyle.Bold, marginTop = 10, marginBottom = 2 } };
    }
}
