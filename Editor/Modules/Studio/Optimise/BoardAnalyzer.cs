using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Evaveo.MRKit.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Evaveo.MRKit.Editor
{
    /// <summary>One line of the Optimisation report: a measure with its source, and optionally an action to apply.</summary>
    public sealed class Finding
    {
        public string Text;
        /// <summary>Colour against the XP's budget, when there is one.</summary>
        public BudgetLevel? Level;
        /// <summary>Id of the <c>OptimiseActions</c> action (null = information only).</summary>
        public string Action;
        public string Arg;
        public string Arg2;
        public string ActionLabel;
        /// <summary>The action changes a setting shared by every XP.</summary>
        public bool Shared;
    }

    public sealed class ReportSection
    {
        public string Title;
        public List<Finding> Rows = new();
    }

    public sealed class AnalysisReport
    {
        public string Xp;
        public string Date;
        public List<ReportSection> Sections = new();
    }

    /// <summary>
    /// The Optimisation tab's analysis of an XP's board: everything read from the project (prefab, import settings,
    /// pipeline and XR settings, last APK, Editor.log); estimates say so. Run on click only — it walks the whole board.
    /// </summary>
    public static class BoardAnalyzer
    {
        public static AnalysisReport Analyze(string xpId)
        {
            var report = new AnalysisReport { Xp = xpId, Date = DateTime.Now.ToString("yyyy-MM-dd HH:mm") };
            var def = XpCatalog.Find(xpId);
            if (def == null || def.Board == null)
            {
                report.Sections.Add(new ReportSection { Title = "Plateau", Rows = { new Finding { Text = "Aucun plateau dans la fiche." } } });
                return report;
            }
            var board = def.Board;
            var boardPath = AssetDatabase.GetAssetPath(board);
            var ext = XpEditorExtensions.For(xpId);
            var renderers = board.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled && ActiveUpTo(r.transform, board.transform)).ToList();

            report.Sections.Add(DrawCalls(def, board, renderers, ext));
            report.Sections.Add(Triangles(def, board, renderers));
            var deps = AssetDatabase.GetDependencies(boardPath, true);
            report.Sections.Add(Textures(def, deps));
            report.Sections.Add(Shaders(deps));
            report.Sections.Add(Variants());
            report.Sections.Add(Pipeline());
            report.Sections.Add(Xr());
            report.Sections.Add(Package(xpId));
            report.Sections.Add(Fbx(deps));
            return report;
        }

        // ------------------------------------------------------------------------------------------------ renderers

        static ReportSection DrawCalls(ExperienceDefinition def, GameObject board, List<Renderer> renderers, IXpEditorExtension ext)
        {
            var s = new ReportSection { Title = "Renderers (≈ draw calls)" };
            var total = renderers.Count;
            s.Rows.Add(new Finding
            {
                Text = $"{total} renderers actifs sur le plateau (budget {def.StudioRead().BudgetRenderers}) — compte maximal, tout affiché à la fois",
                Level = OptimiseMath.Level(total, def.StudioRead().BudgetRenderers),
            });
            var materials = renderers.SelectMany(r => r.sharedMaterials).Where(m => m != null).Distinct().Count();
            var primitives = renderers.Count(r => r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null
                                                  && AssetDatabase.GetAssetPath(mf.sharedMesh) == "Library/unity default resources");
            s.Rows.Add(new Finding { Text = $"{materials} matériaux distincts ; {primitives} primitives Unity (cubes, capsules…) du blocking" });

            var counts = new Dictionary<Transform, int>();
            foreach (var r in renderers)
                for (var t = r.transform.parent; t != null && t != board.transform; t = t.parent)
                    counts[t] = counts.TryGetValue(t, out var n) ? n + 1 : 1;
            var picked = new List<Transform>();
            foreach (var kv in counts.OrderByDescending(kv => kv.Value))
            {
                if (picked.Count >= 8 || kv.Value < 20)
                    break;
                var t = kv.Key;
                if (picked.Any(p => t.IsChildOf(p) || p.IsChildOf(t)))
                    continue;
                // A pass-through (one child holds most of it) is not a group: its big child will be listed instead.
                if (t.Cast<Transform>().Any(c => counts.TryGetValue(c, out var cn) && cn >= kv.Value * 0.6))
                    continue;
                picked.Add(t);
            }
            foreach (var t in picked)
            {
                var source = SourceOf(t, out var groupPath);
                var mergeable = renderers.Count(r => r.transform.IsChildOf(t) && r is MeshRenderer && XpEditorExtensions.MayTouch(ext, r)
                                                      && r.GetComponentInParent<LODGroup>(true) == null && !r.name.StartsWith("Merged_"));
                s.Rows.Add(new Finding
                {
                    Text = $"  {t.name} : {counts[t]} renderers, dont {mergeable} fusionnables",
                    Action = mergeable >= 2 && source != null ? OptimiseActions.MergeAction : null,
                    Arg = source, Arg2 = groupPath, ActionLabel = "Fusionner",
                });
            }
            return s;
        }

        static ReportSection Triangles(ExperienceDefinition def, GameObject board, List<Renderer> renderers)
        {
            var s = new ReportSection { Title = "Triangles" };
            var lodHidden = new HashSet<Renderer>();
            foreach (var g in board.GetComponentsInChildren<LODGroup>(true))
            {
                var lods = g.GetLODs();
                for (var i = 1; i < lods.Length; i++)
                    foreach (var r in lods[i].renderers)
                        if (r != null) lodHidden.Add(r);
            }
            long total = 0;
            var perMesh = new Dictionary<Mesh, (int n, long tris)>();
            foreach (var r in renderers)
            {
                if (lodHidden.Contains(r))
                    continue;
                var mesh = r is SkinnedMeshRenderer sk ? sk.sharedMesh : r.TryGetComponent<MeshFilter>(out var mf) ? mf.sharedMesh : null;
                if (mesh == null)
                    continue;
                long t = 0;
                for (var i = 0; i < mesh.subMeshCount; i++)
                    t += mesh.GetIndexCount(i) / 3;
                total += t;
                perMesh[mesh] = perMesh.TryGetValue(mesh, out var v) ? (v.n + 1, v.tris + t) : (1, t);
            }
            s.Rows.Add(new Finding { Text = $"{total:N0} triangles (LOD 0, budget {def.StudioRead().BudgetTriangles:N0})", Level = OptimiseMath.Level(total, def.StudioRead().BudgetTriangles) });
            foreach (var kv in perMesh.OrderByDescending(kv => kv.Value.tris).Take(8))
                s.Rows.Add(new Finding { Text = $"  {kv.Key.name} : {kv.Value.n} × {kv.Value.tris / kv.Value.n:N0} = {kv.Value.tris:N0}" });
            return s;
        }

        // ------------------------------------------------------------------------------------------------- assets

        static ReportSection Textures(ExperienceDefinition def, string[] deps)
        {
            var s = new ReportSection { Title = "Textures (mémoire Android, estimée ASTC 6×6)" };
            var families = new Dictionary<string, (int n, double mb, int big)>();
            var count = 0;
            double total = 0;
            foreach (var path in deps)
            {
                if (AssetImporter.GetAtPath(path) is not TextureImporter ti)
                    continue;
                ti.GetSourceTextureWidthAndHeight(out var w, out var h);
                var android = ti.GetPlatformTextureSettings("Android");
                var max = android.overridden ? android.maxTextureSize : ti.maxTextureSize;
                var mb = OptimiseMath.TextureMB(w, h, max, ti.mipmapEnabled);
                total += mb;
                count++;
                var parts = Path.GetDirectoryName(path)!.Replace('\\', '/').Split('/');
                var family = string.Join("/", parts.Take(Math.Min(parts.Length, 5)));
                var f = families.TryGetValue(family, out var v) ? v : (n: 0, mb: 0.0, big: 0);
                families[family] = (f.n + 1, f.mb + mb, f.big + (Math.Max(w, h) >= 2048 ? 1 : 0));
            }
            s.Rows.Add(new Finding { Text = $"{total:0} Mo (estimé) pour {count} textures (budget {def.StudioRead().BudgetTextureMB} Mo)", Level = OptimiseMath.Level(total, def.StudioRead().BudgetTextureMB) });
            foreach (var kv in families.OrderByDescending(kv => kv.Value.mb).Take(8))
                s.Rows.Add(new Finding
                {
                    Text = $"  {kv.Key} : {kv.Value.n} textures, {kv.Value.mb:0.0} Mo, {kv.Value.big} sources ≥ 2048",
                    Action = kv.Value.mb >= 2 ? OptimiseActions.CapTexturesAction : null, Arg = kv.Key, ActionLabel = "Plafonner sur Android",
                });
            return s;
        }

        static ReportSection Shaders(string[] deps)
        {
            var s = new ReportSection { Title = "Shaders des matériaux du plateau" };
            var counts = deps.Select(AssetDatabase.LoadAssetAtPath<Material>).Where(m => m != null && m.shader != null)
                .GroupBy(m => m.shader.name).OrderByDescending(g => g.Count());
            foreach (var g in counts)
            {
                var pbr = g.Key.Contains("/Lit") || g.Key.Contains("Lit Tint") || g.Key.StartsWith("Shader Graphs/");
                s.Rows.Add(new Finding { Text = $"  {g.Count(),3} × {g.Key}" + (pbr && !g.Key.Contains("Baked") && !g.Key.Contains("Simple") ? "  (PBR complet)" : "") });
            }
            return s;
        }

        static ReportSection Variants()
        {
            var s = new ReportSection { Title = "Variantes de shader compilées au dernier build (Editor.log)" };
            var log = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Unity", "Editor", "Editor.log");
            List<(string shader, string pass, int compiled, double seconds)> parsed;
            try
            {
                using var stream = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(stream);
                var lines = new List<string>();
                string line;
                while ((line = reader.ReadLine()) != null)
                    lines.Add(line);
                parsed = ShaderVariantLog.Parse(lines);
            }
            catch (Exception e)
            {
                s.Rows.Add(new Finding { Text = "non vérifié : Editor.log illisible (" + e.Message + ")" });
                return s;
            }
            if (parsed.Count == 0)
            {
                s.Rows.Add(new Finding { Text = "rien de compilé dans le log actuel (tout venait du cache, ou pas de build depuis l'ouverture de Unity)" });
                return s;
            }
            foreach (var p in parsed.OrderByDescending(p => p.seconds).Take(8))
                s.Rows.Add(new Finding { Text = $"  {p.shader} / {p.pass} : {p.compiled:N0} variantes, {p.seconds / 60:0} min" });
            return s;
        }

        // --------------------------------------------------------------------------------------------- settings

        /// <summary>The render pipeline asset used on Android (its default quality level).</summary>
        public static RenderPipelineAsset AndroidPipeline(out int qualityIndex)
        {
            qualityIndex = 0;
            var qs = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset").FirstOrDefault();
            if (qs != null)
            {
                var map = new SerializedObject(qs).FindProperty("m_PerPlatformDefaultQuality");
                for (var i = 0; map != null && i < map.arraySize; i++)
                {
                    var e = map.GetArrayElementAtIndex(i);
                    if (e.FindPropertyRelative("first")?.stringValue == "Android")
                        qualityIndex = e.FindPropertyRelative("second").intValue;
                }
            }
            return QualitySettings.GetRenderPipelineAssetAt(qualityIndex) ?? GraphicsSettings.defaultRenderPipeline;
        }

        static ReportSection Pipeline()
        {
            var s = new ReportSection { Title = "Pipeline de rendu Android" };
            var asset = AndroidPipeline(out var q);
            if (asset == null)
            {
                s.Rows.Add(new Finding { Text = "non vérifié : aucun asset de pipeline" });
                return s;
            }
            var so = new SerializedObject(asset);
            float F(string n) => so.FindProperty(n)?.floatValue ?? -1;
            int I(string n) => so.FindProperty(n)?.intValue ?? -1;
            bool B(string n) => so.FindProperty(n)?.boolValue ?? false;
            s.Rows.Add(new Finding { Text = $"{AssetDatabase.GetAssetPath(asset)} (qualité {q}) — MSAA {I("m_MSAA")}×, HDR {(B("m_SupportsHDR") ? "oui" : "non")}" });
            var distance = F("m_ShadowDistance");
            var cascades = I("m_ShadowCascadeCount");
            var resolution = I("m_MainLightShadowmapResolution");
            var tableReady = cascades == 1 && distance <= 4 && resolution <= 1024 && !B("m_AdditionalLightShadowsSupported");
            s.Rows.Add(new Finding
            {
                Text = $"Ombres : distance {distance} m, {cascades} cascade(s), carte {resolution}, ombres des lumières additionnelles {(B("m_AdditionalLightShadowsSupported") ? "oui" : "non")}"
                       + (tableReady ? "" : " — réglées pour une pièce, pas pour une table"),
                Action = tableReady ? null : OptimiseActions.ShadowsAction, ActionLabel = "Régler pour une table", Shared = true,
            });
            var crossFade = B("m_EnableLODCrossFade");
            s.Rows.Add(new Finding
            {
                Text = $"Fondu enchaîné des LOD : {(crossFade ? "oui (variantes en plus, deux LOD dessinés pendant le fondu)" : "non")}",
                Action = crossFade ? OptimiseActions.LodFadeAction : null, ActionLabel = "Couper", Shared = true,
            });
            return s;
        }

        static ReportSection Xr()
        {
            var s = new ReportSection { Title = "Quest (OpenXR Android)" };
            var xr = OptimiseActions.OpenXrObjects();
            if (xr.Count == 0)
            {
                s.Rows.Add(new Finding { Text = "non vérifié : réglages OpenXR introuvables" });
                return s;
            }
            var feature = OptimiseActions.Find(xr, "FoveatedRenderingFeature Android");
            var android = OptimiseActions.Find(xr, "Android");
            var quest = OptimiseActions.Find(xr, "MetaQuestFeature Android");
            var featureOn = feature != null && new SerializedObject(feature).FindProperty("m_enabled").boolValue;
            var api = android != null ? new SerializedObject(android).FindProperty("m_foveatedRenderingApi")?.intValue ?? -1 : -1;
            var foveated = featureOn && api == 1;
            s.Rows.Add(new Finding
            {
                Text = $"Rendu fovéal : feature {(featureOn ? "activée" : "désactivée")}, API {(api == 1 ? "SRP Foveation" : api == 0 ? "Legacy" : "?")}"
                       + (foveated ? "" : " — moins de pixels en périphérie, gain GPU direct"),
                Action = foveated ? null : OptimiseActions.FoveationAction, ActionLabel = "Activer", Shared = true,
            });
            var questSo = quest == null ? null : new SerializedObject(quest);
            var symmetric = questSo != null && questSo.FindProperty("m_symmetricProjection").boolValue;
            var quest1Path = quest == null ? null : OptimiseActions.Quest1Enabled(quest);
            var quest1 = quest1Path != null && questSo.FindProperty(quest1Path).boolValue;
            var conflict = symmetric && quest1;
            s.Rows.Add(new Finding
            {
                Text = $"Projection symétrique (Quest 3, Vulkan) : {(symmetric ? "oui" : "non")}"
                       + (conflict ? " — mais la cible Quest 1 est cochée : le build OpenXR échoue (« only available on Quest 2 or higher »)" : ""),
                Level = conflict ? BudgetLevel.Red : null,
                Action = symmetric && !conflict ? null : OptimiseActions.SymmetricAction,
                ActionLabel = conflict ? "Décocher Quest 1" : "Activer", Shared = true,
            });
            return s;
        }

        static ReportSection Package(string xpId)
        {
            var s = new ReportSection { Title = "APK" };
            var apk = XpBuild.LastApk(xpId);
            s.Rows.Add(new Finding { Text = string.IsNullOrEmpty(apk) ? "aucun APK connu" : $"dernier APK : {Path.GetFileName(apk)}, {new FileInfo(apk).Length / 1048576} Mo" });
            if (Directory.Exists("Assets/StreamingAssets"))
                foreach (var f in new DirectoryInfo("Assets/StreamingAssets").EnumerateFiles("*", SearchOption.AllDirectories)
                             .Where(f => f.Extension != ".meta").OrderByDescending(f => f.Length).Take(5))
                    s.Rows.Add(new Finding { Text = $"  StreamingAssets : {f.Name}, {f.Length / 1048576} Mo (embarqué tel quel)" });
            foreach (var dir in Directory.GetDirectories("Assets", "Resources", SearchOption.AllDirectories)
                         .Where(d => !d.Replace('\\', '/').Contains("/Editor/")))
            {
                var bytes = new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Where(f => f.Extension != ".meta").Sum(f => f.Length);
                if (bytes > 1048576)
                    s.Rows.Add(new Finding { Text = $"  Resources embarqué d'office : {dir.Replace('\\', '/')}, {bytes / 1048576} Mo" });
            }
            return s;
        }

        static ReportSection Fbx(string[] deps)
        {
            var s = new ReportSection { Title = "Import des modèles du plateau" };
            var models = deps.Select(p => AssetImporter.GetAtPath(p) as ModelImporter).Where(m => m != null).ToList();
            var rigged = models.Count(m => m.animationType != ModelImporterAnimationType.None || m.importAnimation);
            var extras = models.Count(m => m.importCameras || m.importLights);
            s.Rows.Add(new Finding
            {
                Text = $"{models.Count} modèles : {rigged} importent un rig / des animations, {extras} des caméras / lumières",
                Action = rigged + extras > 0 ? OptimiseActions.CleanFbxAction : null, ActionLabel = "Ne plus les importer",
            });
            return s;
        }

        // -------------------------------------------------------------------------------------------------- utils

        /// <summary>The prefab that really owns <paramref name="t"/> (not an override of a nested instance), and its path there.</summary>
        static string SourceOf(Transform t, out string pathInSource)
        {
            var original = PrefabUtility.GetCorrespondingObjectFromOriginalSource(t);
            var target = original != null ? original : t;
            var asset = AssetDatabase.GetAssetPath(target);
            pathInSource = AnimationUtility.CalculateTransformPath(target, target.root);
            return string.IsNullOrEmpty(asset) ? null : asset;
        }

        static bool ActiveUpTo(Transform t, Transform root)
        {
            for (; t != null; t = t.parent)
            {
                if (!t.gameObject.activeSelf)
                    return false;
                if (t == root)
                    break;
            }
            return true;
        }
    }
}
