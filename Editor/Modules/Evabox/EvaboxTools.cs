using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Evabox;
using Evaveo.MRKit.Editor;
using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.EvaboxBridge
{
    /// <summary>
    /// The XP manager's bridge to Evabox (paquet <c>com.evaveo.evabox</c>, never modified here): it calls Evabox's
    /// public API on the XP's board and journals what it changes, so the Optimisation tab's « Revenir » undoes it.
    /// Static actions return « OK … » / « ERREUR … », like the rest of the Kit (usable from <c>unity command eval</c>).
    /// This assembly only compiles when the package is there (define <c>MRKIT_EVABOX</c>, version ≥ 0.23.0).
    /// </summary>
    public static class EvaboxTools
    {
        public const string MergeAction = "EvaboxMerge";
        public const string ReadWriteAction = "EvaboxReadWrite";
        /// <summary>Max side of a source texture in the merge (Evabox's own list; bigger ones are halved).</summary>
        public static readonly List<int> TextureSizes = EvaboxMaterialMerge.TextureSizes.ToList();
        public const int DefaultTextureSize = 1024;

        /// <summary>Evabox windows the bridge only opens (no API to call): label, menu path.</summary>
        public static readonly (string Label, string Menu)[] Windows =
        {
            ("Tailles de textures", "Evabox/Asset Pipeline/Texture Size Manager"),
            ("Statistiques de scène", "Evabox/Rendering & Perf/Scene Stats"),
            ("Budget perf", "Evabox/Rendering & Perf/Perf Budget"),
            ("Shaders", "Evabox/Rendering & Perf/Shader Library"),
            ("Validateur complet", "Evabox/Asset Pipeline/Asset Validator"),
        };

        public const string LightProbesMenu = "Evabox/Rendering & Perf/Light Probes";

        // ------------------------------------------------------------------------------------------------ status

        public static string Version() =>
            UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(EvaboxMaterialMerge).Assembly)?.version ?? "?";

        public static bool Licensed() => EvaboxLicenseGate.IsLicensed();

        public static string Status() =>
            $"Evabox {Version()} — licence {(Licensed() ? "active" : "ABSENTE sur cette machine : la fusion de matériaux est refusée")}";

        static string BoardPath(string xpId, out string error)
        {
            error = null;
            var def = XpCatalog.Find(xpId);
            if (def == null)
                error = $"ERREUR XP inconnue : {xpId}";
            else if (def.Board == null)
                error = $"ERREUR XP « {xpId} » : aucun plateau dans la fiche";
            return error == null ? AssetDatabase.GetAssetPath(def.Board) : null;
        }

        // ------------------------------------------------------------------------------------------------ material merge

        // Evabox 0.26: maxTextureSize (sources) + atlasPageSize (left at Evabox's default) replace the old maxSliceSize.
        static EvaboxMaterialMerge.Settings MergeSettings(string xpId, int maxTexture) =>
            new() { maxTextureSize = maxTexture > 0 ? maxTexture : DefaultTextureSize, jobName = xpId };

        /// <summary>Evabox's analysis, minus the renderers the Kit or the XP keep (<see cref="XpEditorExtensions.MayTouch"/>).</summary>
        static EvaboxMaterialMerge.Report AnalyzeMerge(GameObject root, string xpId, EvaboxMaterialMerge.Settings s)
        {
            var report = EvaboxMaterialMerge.Analyze(new[] { root }, s);
            var ext = XpEditorExtensions.For(xpId);
            foreach (var src in report.sources)
            {
                src.renderers.RemoveAll(r => !XpEditorExtensions.MayTouch(ext, r));
                if (src.renderers.Count == 0)
                    src.convert = false;
            }
            return report;
        }

        static string Describe(EvaboxMaterialMerge.Report r)
        {
            var converted = r.sources.Where(s => s.convert).ToList();
            if (converted.Count == 0)
                return null;
            return $"{converted.Sum(s => s.Instances)} renderers ({converted.Count} meshes), ~{converted.Sum(s => s.Saved)} draw calls en moins, " +
                   $"{r.ParamCount} matériaux fusionnés, {r.materials.Count(m => m.param < 0)} gardés tels quels";
        }

        /// <summary>What the merge would do on the board, without writing anything.</summary>
        public static string MergePreview(string xpId, int maxTexture = DefaultTextureSize)
        {
            var path = BoardPath(xpId, out var error);
            if (error != null)
                return error;
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var text = Describe(AnalyzeMerge(root, xpId, MergeSettings(xpId, maxTexture)));
                return text == null ? "OK fusion Evabox : rien à gagner sur ce plateau" : "OK fusion Evabox possible : " + text;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// Evabox Material Merge on the board prefab: same hierarchy and transforms, each mesh gets one « Evabox/Lit
        /// Array » material; lightmap UVs untouched. Outputs in Evabox's MaterialMerge folder, journalled.
        /// </summary>
        public static string Merge(string xpId, int maxTexture = DefaultTextureSize)
        {
            var busy = XpEditorExtensions.BusyReason();
            if (busy != null)
                return busy;
            if (!Licensed())
                return "ERREUR licence Evabox absente sur cette machine : l'activer (menu Evabox) avant la fusion";
            var path = BoardPath(xpId, out var error);
            if (error != null)
                return error;
            var settings = MergeSettings(xpId, maxTexture);
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var report = AnalyzeMerge(root, xpId, settings);
                var summary = Describe(report);
                if (summary == null)
                    return "OK fusion Evabox : rien à gagner sur ce plateau";
                var job = EvaboxMaterialMerge.Apply(report, settings);
                if (job == null)
                    return "ERREUR Evabox n'a rien appliqué (pipeline ou shaders : voir la console)";
                PrefabUtility.SaveAsPrefabAsset(root, path);
                var jobPath = AssetDatabase.GetAssetPath(job);
                var log = OptimisationJournal.Load();
                var e = log.Add(xpId, MergeAction, AssetDatabase.AssetPathToGUID(path) + ":", "EvaboxMergeJob", "", AssetDatabase.AssetPathToGUID(jobPath));
                e.CreatedAssets = new[] { Path.GetDirectoryName(jobPath)!.Replace('\\', '/') };
                OptimisationJournal.Save(log);
                return $"OK fusion Evabox appliquée sur {Path.GetFileName(path)} : {summary} (entrée {e.Id})";
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        static bool UsesJob(GameObject root, EvaboxMaterialMergeJob job) =>
            root.GetComponentsInChildren<MeshFilter>(true).Any(mf => job.FindByMerged(mf.sharedMesh) != null);

        /// <summary>Puts the original meshes and materials back, then deletes the merge's folder.</summary>
        public static string RevertMerge(string entryId)
        {
            var busy = XpEditorExtensions.BusyReason();
            if (busy != null)
                return busy;
            var log = OptimisationJournal.Load();
            var e = log.Find(entryId);
            if (e == null)
                return "ERREUR entrée inconnue : " + entryId;
            var prefab = AssetDatabase.GUIDToAssetPath(e.Target.Split(':')[0]);
            if (string.IsNullOrEmpty(prefab))
                return "ERREUR plateau introuvable : " + e.Target;
            var job = AssetDatabase.LoadAssetAtPath<EvaboxMaterialMergeJob>(AssetDatabase.GUIDToAssetPath(e.NewValue));
            if (job == null)
                return "ERREUR trace de la fusion Evabox introuvable (dossier supprimé ?) : annulation impossible";
            int restored;
            var root = PrefabUtility.LoadPrefabContents(prefab);
            try
            {
                var check = log.CanRevert(entryId, UsesJob(root, job) ? e.NewValue : "");
                if (check != RevertCheck.Ok)
                    return OptimisationJournal.Describe(check);
                restored = EvaboxMaterialMerge.Revert(job, new[] { root });
                PrefabUtility.SaveAsPrefabAsset(root, prefab);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
            foreach (var folder in e.CreatedAssets.Where(IsMergeFolder))
                AssetDatabase.DeleteAsset(folder);
            log.MarkReverted(entryId);
            OptimisationJournal.Save(log);
            AssetDatabase.SaveAssets();
            return $"OK fusion Evabox annulée : {restored} renderers remis d'origine";
        }

        /// <summary>Only a folder Evabox's merge made is ever deleted by the revert.</summary>
        internal static bool IsMergeFolder(string folder) =>
            !string.IsNullOrEmpty(folder) && folder.Replace('\\', '/').Contains("/MaterialMerge/") && AssetDatabase.IsValidFolder(folder);

        // ------------------------------------------------------------------------------------------------ QA (validator)

        /// <summary>Evabox's validator (Mobile preset) on the assets the board depends on, worst first.</summary>
        public static List<EvaboxCheckResult> Audit(string xpId, out string error)
        {
            var path = BoardPath(xpId, out error);
            if (error != null)
                return new List<EvaboxCheckResult>();
            var deps = new HashSet<string>(AssetDatabase.GetDependencies(path, true));
            var cfg = new EvaboxValidator.Config();
            cfg.ApplyPlatform("Mobile");
            var folders = MinimalFolders(deps.Where(d => d.StartsWith("Assets/", StringComparison.Ordinal))
                                             .Select(d => Path.GetDirectoryName(d)!.Replace('\\', '/')));
            return folders.SelectMany(f => EvaboxValidator.AuditProject(cfg, f))
                          .Where(r => deps.Contains(r.assetPath))
                          .GroupBy(r => r.assetPath + "|" + r.message).Select(g => g.First())
                          .OrderByDescending(r => r.severity).ThenBy(r => r.assetPath)
                          .ToList();
        }

        /// <summary>The folders to audit: each once, none inside another one of the list.</summary>
        internal static List<string> MinimalFolders(IEnumerable<string> folders)
        {
            var kept = new List<string>();
            foreach (var f in folders.Where(f => !string.IsNullOrEmpty(f)).Distinct().OrderBy(f => f.Length))
            {
                if (!kept.Any(k => f == k || f.StartsWith(k + "/", StringComparison.Ordinal)))
                    kept.Add(f);
            }
            return kept;
        }

        public static string ExportAudit(string xpId)
        {
            var rows = Audit(xpId, out var error);
            if (error != null)
                return error;
            var file = Path.Combine(XpBuild.BuildsFolder, xpId, $"{xpId}-evabox-qa.csv").Replace('\\', '/');
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, EvaboxValidator.ToCsv(rows));
            return $"OK {rows.Count} lignes exportées : {Path.GetFullPath(file)}";
        }

        static bool IsReadWriteFix(EvaboxCheckResult r) => r.fixId == "fix-rw-texture" || r.fixId == "fix-rw-model";

        public static int ReadWriteCount(List<EvaboxCheckResult> rows) => rows.Where(IsReadWriteFix).Select(r => r.assetPath).Distinct().Count();

        /// <summary>Turns Read/Write off on the board's textures and models where the validator flags it (journalled).</summary>
        public static string FixReadWrite(string xpId)
        {
            var busy = XpEditorExtensions.BusyReason();
            if (busy != null)
                return busy;
            var rows = Audit(xpId, out var error);
            if (error != null)
                return error;
            var todo = rows.Where(IsReadWriteFix).GroupBy(r => r.assetPath).Select(g => g.First()).ToList();
            if (todo.Count == 0)
                return "OK aucun Read/Write à couper sur ce plateau";
            var done = new List<string>();
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var r in todo)
                {
                    if (EvaboxValidator.TryFix(r))
                        done.Add(AssetDatabase.AssetPathToGUID(r.assetPath));
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
            if (done.Count == 0)
                return "ERREUR Evabox n'a rien corrigé";
            var board = AssetDatabase.AssetPathToGUID(BoardPath(xpId, out _));
            var log = OptimisationJournal.Load();
            var e = log.Add(xpId, ReadWriteAction, $"{board}:Read/Write ({done.Count} assets)", "isReadable",
                ReadWriteState(done, true), CurrentReadWrite(done));
            OptimisationJournal.Save(log);
            return $"OK Read/Write coupé sur {done.Count} assets (entrée {e.Id})";
        }

        /// <summary>« guid=1;guid=1 » — the journal's form of the Read/Write flags.</summary>
        internal static string ReadWriteState(IEnumerable<string> guids, bool readable) =>
            string.Join(";", guids.Select(g => g + "=" + (readable ? "1" : "0")));

        internal static string[] GuidsOf(string state) =>
            state.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Split('=')[0]).ToArray();

        static string CurrentReadWrite(IEnumerable<string> guids) =>
            string.Join(";", guids.Select(g => g + "=" + (IsReadable(AssetDatabase.GUIDToAssetPath(g)) ? "1" : "0")));

        static bool IsReadable(string path) => AssetImporter.GetAtPath(path) switch
        {
            TextureImporter t => t.isReadable,
            ModelImporter m => m.isReadable,
            _ => false,
        };

        public static string RevertReadWrite(string entryId)
        {
            var busy = XpEditorExtensions.BusyReason();
            if (busy != null)
                return busy;
            var log = OptimisationJournal.Load();
            var e = log.Find(entryId);
            if (e == null)
                return "ERREUR entrée inconnue : " + entryId;
            var guids = GuidsOf(e.OldValue);
            var check = log.CanRevert(entryId, CurrentReadWrite(guids));
            if (check != RevertCheck.Ok)
                return OptimisationJournal.Describe(check);
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var path in guids.Select(AssetDatabase.GUIDToAssetPath))
                {
                    switch (AssetImporter.GetAtPath(path))
                    {
                        case TextureImporter t: t.isReadable = true; t.SaveAndReimport(); break;
                        case ModelImporter m: m.isReadable = true; m.SaveAndReimport(); break;
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
            log.MarkReverted(entryId);
            OptimisationJournal.Save(log);
            return $"OK Read/Write remis sur {guids.Length} assets";
        }

        // ------------------------------------------------------------------------------------------------ windows

        public static string OpenWindow(string menu) =>
            EditorApplication.ExecuteMenuItem(menu)
                ? "OK ouvert : " + menu
                : "ERREUR menu Evabox introuvable : " + menu + " (version d'Evabox différente ?)";

        /// <summary>Evabox's LOD builder, pre-filled with the board.</summary>
        public static string OpenLodBuilder(string xpId)
        {
            var def = XpCatalog.Find(xpId);
            if (def == null || def.Board == null)
                return $"ERREUR XP « {xpId} » : aucun plateau dans la fiche";
            EvaboxLodBuilderWindow.Open(def.Board);
            return "OK LOD Builder Evabox ouvert sur " + def.Board.name;
        }

        /// <summary>Evabox's impostor baker, pre-filled with the board.</summary>
        public static string OpenImpostors(string xpId)
        {
            var def = XpCatalog.Find(xpId);
            if (def == null || def.Board == null)
                return $"ERREUR XP « {xpId} » : aucun plateau dans la fiche";
            EvaboxImpostorBaker.Open(def.Board);
            return "OK Impostors Evabox ouvert sur " + def.Board.name;
        }
    }

    /// <summary>« Revenir » of the journal for the Evabox actions.</summary>
    public sealed class EvaboxJournalHandler : IXpJournalHandler
    {
        public bool Handles(string action) => action == EvaboxTools.MergeAction || action == EvaboxTools.ReadWriteAction;

        public string Revert(string entryId) =>
            OptimisationJournal.Load().Find(entryId)?.Action == EvaboxTools.MergeAction
                ? EvaboxTools.RevertMerge(entryId)
                : EvaboxTools.RevertReadWrite(entryId);
    }
}
