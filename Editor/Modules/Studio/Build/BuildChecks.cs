using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using Evaveo.MRKit.Core;
using UnityEditor;

namespace Evaveo.MRKit.Editor
{
    public enum CheckLevel { Ok, Warn, Block }

    public sealed class Check
    {
        public string Label;
        public CheckLevel Level;
        public string Detail;

        public Check(string label, CheckLevel level, string detail)
        {
            Label = label;
            Level = level;
            Detail = detail;
        }
    }

    /// <summary>
    /// What is checked before building an XP (Build tab). Each check comes from a real trap of the project: the
    /// build scene read from the scene reference while the path said another one (Experis, 2026-10-28), lightmaps
    /// stripped or multiplying the build's shader variants, a second Unity Editor eating the CPU (2026-11-02)…
    /// </summary>
    public static class BuildChecks
    {
        public static List<Check> Run(ExperienceDefinition xp)
        {
            var list = new List<Check>();
            if (xp == null)
                return list;
            list.Add(BuildPipeline.isBuildingPlayer
                ? new Check("Build", CheckLevel.Block, "un build est déjà en cours")
                : new Check("Build", CheckLevel.Ok, "aucun build en cours"));
            list.Add(ModulesCheck(xp));
            list.Add(SceneCheck(xp.Scene != null ? AssetDatabase.GetAssetPath(xp.Scene) : null, xp.ScenePath));
            var errors = ConsoleErrors();
            list.Add(errors > 0
                ? new Check("Console", CheckLevel.Block, $"{errors} erreur(s) dans la console")
                : new Check("Console", CheckLevel.Ok, "aucune erreur"));
            list.AddRange(DiscoveredChecks(xp.Id));
            var others = OtherEditors();
            list.Add(others.Count > 0
                ? new Check("Autres Unity", CheckLevel.Warn, "ouvert(s) : " + string.Join(", ", others) + " — ils prennent le processeur")
                : new Check("Autres Unity", CheckLevel.Ok, "aucun autre Editor ouvert"));
            return list;
        }

        /// <summary>
        /// The sheet's modules: blocks a sheet not migrated, a module setting whose type no longer exists (class renamed
        /// without <c>[MovedFrom]</c>), a sheet without the Studio module or an invalid sheet; else lists the enabled ids.
        /// </summary>
        public static Check ModulesCheck(ExperienceDefinition xp)
        {
            const string label = "Modules";
            if (xp == null)
                return new Check(label, CheckLevel.Block, "aucune fiche");
            if (xp.SheetVersion == 0)
                return new Check(label, CheckLevel.Block, "fiche non migrée (ancienne fiche à plat) : recréer ses modules dans l'Inspector");
            if (UnityEditor.SerializationUtility.HasManagedReferencesWithMissingTypes(xp))
                return new Check(label, CheckLevel.Block,
                    "réglage de module au type introuvable (classe renommée ou supprimée) : corriger la fiche");
            if (xp.GetModule<Core.Modules.BuildConfig>() == null)
                return new Check(label, CheckLevel.Block, "pas de module Studio (version, paquet) : l'ajouter à la fiche");
            if (!xp.Validate(out var error))
                return new Check(label, CheckLevel.Block, "fiche invalide : " + error);
            var ids = xp.Modules.Where(m => m != null && m.Enabled).Select(m => m.ModuleId);
            return new Check(label, CheckLevel.Ok, string.Join(", ", ids));
        }

        /// <summary>
        /// The build uses the scene <b>reference</b> first (<c>XpCatalog.ScenePathOf</c>): when the reference and the
        /// stored path disagree, the build would use a scene the definition's path does not show.
        /// </summary>
        public static Check SceneCheck(string sceneRefPath, string scenePathField)
        {
            var used = !string.IsNullOrEmpty(sceneRefPath) ? sceneRefPath : scenePathField;
            if (string.IsNullOrEmpty(used))
                return new Check("Scène", CheckLevel.Block, "aucune scène dans la fiche");
            if (!string.IsNullOrEmpty(sceneRefPath) && !string.IsNullOrEmpty(scenePathField) && sceneRefPath != scenePathField)
                return new Check("Scène", CheckLevel.Block,
                    $"la fiche désigne {sceneRefPath} (référence) mais son chemin dit {scenePathField} : le build prendrait la référence");
            return new Check("Scène", CheckLevel.Ok, used);
        }

        /// <summary>
        /// Contrôles des modules qui <b>bloquent</b> (ex. ciel cuit périmé), pour les builds et publications lancés hors de
        /// l'onglet Build (CLI, serveur de build) : null si rien ne bloque, sinon une ligne par contrôle.
        /// </summary>
        public static string BlockingModuleProblems(string xpId)
        {
            var blocking = DiscoveredChecks(xpId).Where(c => c.Level == CheckLevel.Block).ToList();
            return blocking.Count == 0 ? null : string.Join("\n  - ", blocking.Select(c => c.Label + " : " + c.Detail));
        }

        /// <summary>Contrôles des modules (<see cref="IXpBuildCheck"/>) ; une exception devient un avertissement.</summary>
        static IEnumerable<Check> DiscoveredChecks(string xpId)
        {
            var result = new List<Check>();
            foreach (var type in TypeCache.GetTypesDerivedFrom<IXpBuildCheck>())
            {
                if (type.IsAbstract || type.IsInterface || type.GetConstructor(System.Type.EmptyTypes) == null) continue;
                try { result.AddRange(((IXpBuildCheck)System.Activator.CreateInstance(type)).Run(xpId)); }
                catch (System.Exception e) { result.Add(new Check(type.Name, CheckLevel.Warn, "contrôle en échec : " + e.Message)); }
            }
            return result;
        }

        /// <summary>Errors in the console now (Unity's internal LogEntries).</summary>
        public static int ConsoleErrors()
        {
            var type = Type.GetType("UnityEditor.LogEntries, UnityEditor");
            var method = type?.GetMethod("GetCountsByType", BindingFlags.Static | BindingFlags.Public);
            if (method == null)
                return 0;
            var args = new object[] { 0, 0, 0 };
            method.Invoke(null, args);
            return (int)args[0];
        }

        /// <summary>Other Unity Editors running (with a window: import workers have none).</summary>
        public static List<string> OtherEditors()
        {
            var me = Process.GetCurrentProcess().Id;
            return Process.GetProcessesByName("Unity")
                .Where(p => p.Id != me && p.MainWindowHandle != IntPtr.Zero)
                .Select(p => string.IsNullOrEmpty(p.MainWindowTitle) ? $"PID {p.Id}" : p.MainWindowTitle)
                .ToList();
        }
    }
}
