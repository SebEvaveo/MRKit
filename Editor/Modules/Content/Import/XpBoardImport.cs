using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Editor;
using Evaveo.MRKit.Json;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;

namespace Evaveo.MRKit.Content.Import
{
    /// <summary>
    /// Import d'un paquet XP, après les fichiers et la fiche : met en place le squelette Unity décrit par le storyboard.
    /// <list type="bullet">
    /// <item><c>board/board.json</c> → dans la maquette de la fiche, un objet <c>Anchor_…</c> par entité, à sa place
    /// (mètres, origine = centre du dessus de table, y = 0 sur la table), son orientation et son échelle de plateau ;
    /// dessous, le prefab de l'asset s'il existe dans l'XP, sinon un blocking <c>PF_BLK_…</c> à la taille réelle
    /// (pivot au sol), avec un enfant par morceau d'état (<c>…_Murs</c>, <c>…_Toit</c>…).</item>
    /// <item><c>xp.json</c> → couleurs d'interface de la fiche (ui_principale, ui_accent, ui_fond ; jamais la palette de DA), modules demandés,
    /// description.</item>
    /// <item>groupe Addressables <c>&lt;Id&gt;-Data</c> de l'XP.</item>
    /// </list>
    /// Règle : le storyboard fait foi pour ce qu'il a lui-même posé (ancrages rangés sous « Ancrages (storyboard) »,
    /// blockings générés, réglages appliqués au dernier import, notés dans <c>Storyboard/.mrkit-board.json</c>) ; ce
    /// qu'on a posé ou changé à la main dans Unity n'est jamais déplacé ni écrasé, seulement signalé.
    /// </summary>
    public sealed class XpBoardImport : IXpImportHook
    {
        public int Order => 5;

        public const string BoardFile = "board/board.json";
        internal const string StateFile = ".mrkit-board.json";
        internal const string Container = "Ancrages (storyboard)";
        const string BlockingFolder = "Art/Prefabs/Blocking";

        public void OnXpImported(XpImportContext ctx)
        {
            var def = XpCatalog.Find(ctx.XpId);
            if (def == null) { ctx.Log.Add($"ATTENTION fiche de {ctx.XpId} introuvable : squelette non posé."); return; }
            var state = LoadState(ctx);
            try { Fiche(def, ctx, state); }
            catch (Exception e) { ctx.Log.Add("ATTENTION fiche : " + e.Message); }
            try { Group(ctx); }
            catch (Exception e) { ctx.Log.Add("ATTENTION Addressables : " + e.Message); }
            try { Board(def, ctx); }
            catch (Exception e) { ctx.Log.Add("ATTENTION maquette : " + e.Message); }
            try { Media(ctx); }
            catch (Exception e) { ctx.Log.Add("ATTENTION médias : " + e.Message); }
            SaveState(ctx, state);
        }

        // ------------------------------------------------------------------------------------------------ fiche
        static void Fiche(ExperienceDefinition def, XpImportContext ctx, Dictionary<string, object> state)
        {
            var path = ctx.PackagePath("xp.json");
            if (!File.Exists(path) || !(MiniJson.Parse(File.ReadAllText(path)) is Dictionary<string, object> xp)) return;

            // Couleurs de l'interface MRKit (principale, accent, fond) : champs à part dans le storyboard, distincts de la
            // palette de direction artistique (qui reste un document pour l'art et n'est jamais appliquée ici).
            var ui = new[] { MiniJson.Str(xp, "ui_principale"), MiniJson.Str(xp, "ui_accent"), MiniJson.Str(xp, "ui_fond") };
            if (ui.All(c => c != null && ColorUtility.TryParseHtmlString(c, out _)))
            {
                var key = string.Join(",", ui);
                if (MiniJson.Str(state, "uiColors") != key)
                {
                    var r = XpCatalog.SetColors(def.Id, ui[0], ui[1], ui[2]);
                    ctx.Log.Add(r.StartsWith("OK") ? $"Fiche : couleurs d'interface {ui[0]} / {ui[1]} / {ui[2]}." : "ATTENTION couleurs : " + r);
                    if (r.StartsWith("OK")) state["uiColors"] = key;
                }
            }
            else if (ui.Any(c => !string.IsNullOrEmpty(c)))
                ctx.Log.Add("ATTENTION couleurs d'interface incomplètes dans le storyboard (principale, accent et fond) : fiche inchangée.");

            // Modules demandés par le storyboard : ajoutés, jamais retirés.
            foreach (var module in Modules(xp))
            {
                var r = XpModules.Add(def, module);
                if (!r.StartsWith("OK")) ctx.Log.Add($"ATTENTION module {module} : {r}");
                else if (!r.StartsWith("OK déjà")) ctx.Log.Add($"Fiche : {r}");
            }

            // Description : le pitch, tant que personne n'en a écrit une autre dans Unity.
            var pitch = MiniJson.Str(xp, "pitch");
            if (!string.IsNullOrWhiteSpace(pitch))
            {
                var so = new SerializedObject(def);
                var d = so.FindProperty("m_Description");
                if (d != null && (d.stringValue.Length == 0 || d.stringValue == MiniJson.Str(state, "description")))
                {
                    if (d.stringValue != pitch)
                    {
                        d.stringValue = pitch;
                        so.ApplyModifiedPropertiesWithoutUndo();
                        EditorUtility.SetDirty(def);
                        AssetDatabase.SaveAssetIfDirty(def);
                        ctx.Log.Add("Fiche : description = pitch du storyboard.");
                    }
                    state["description"] = pitch;
                }
            }
        }

        public static List<string> Palette(string text) =>
            (text ?? "").Split(new[] { ',', ';', ' ', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim()).Where(x => x.Length >= 4 && x[0] == '#' && ColorUtility.TryParseHtmlString(x, out _)).ToList();

        public static List<string> Modules(Dictionary<string, object> xp)
        {
            if (MiniJson.Arr(xp, "modules") is List<object> list) return list.OfType<string>().Select(m => m.Trim()).Where(m => m.Length > 0).Distinct().ToList();
            return (MiniJson.Str(xp, "modules") ?? "").Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(m => m.Trim()).Where(m => m.Length > 0).Distinct().ToList();
        }

        // ------------------------------------------------------------------------------------------- Addressables
        static void Group(XpImportContext ctx)
        {
            var settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
            if (settings == null) return;
            var name = ctx.XpId + "-Data";
            if (settings.FindGroup(name) != null) return;
            var g = settings.CreateGroup(name, false, false, true, null, typeof(BundledAssetGroupSchema), typeof(ContentUpdateGroupSchema));
            var schema = g.GetSchema<BundledAssetGroupSchema>();
            schema.Compression = BundledAssetGroupSchema.BundleCompressionMode.Uncompressed;
            schema.BundleMode = BundledAssetGroupSchema.BundlePackingMode.PackSeparately;
            ctx.Log.Add($"Addressables : groupe {name} créé (local, non compressé).");
        }

        /// <summary>
        /// Médias du paquet (<c>Storyboard/media/…</c> : vidéos, 360, sons, images de panel) et voix de l'XP
        /// (<c>VO_*</c> rangées n'importe où dans son dossier) → groupe <c>&lt;Id&gt;-Data</c>. L'adresse est le nom du
        /// fichier sans extension : celle que le storyboard a écrite dans <c>media.clip</c>, <c>panel.image</c>,
        /// <c>voice</c>.
        /// </summary>
        static void Media(XpImportContext ctx)
        {
            var group = ctx.XpId + "-Data";
            var paths = new List<string>();
            var media = ctx.PackagePath("media");
            if (AssetDatabase.IsValidFolder(media))
                paths.AddRange(AssetDatabase.FindAssets("", new[] { media }).Select(AssetDatabase.GUIDToAssetPath).Where(p => !AssetDatabase.IsValidFolder(p)));
            paths.AddRange(AssetDatabase.FindAssets("VO_ t:AudioClip", new[] { ctx.XpFolder }).Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => Path.GetFileName(p).StartsWith("VO_")));
            var n = 0;
            foreach (var p in paths.Distinct())
            {
                var asset = AssetDatabase.LoadMainAssetAtPath(p);
                if (asset != null && ContentAddressables.Register(asset, group) != null) n++;
            }
            if (n > 0) ctx.Log.Add($"Addressables : {n} média(s) et voix inscrits dans {group} (adresse = nom du fichier).");
        }

        // ------------------------------------------------------------------------------------------------ maquette
        public sealed class AnchorSpec
        {
            public string Id, Anchor, Prefab, Blocking, Kind;
            public Vector3 Position, Size = Vector3.one * 0.1f;
            public float Rotation, Scale = 1f;
            public List<string> Pieces = new List<string>();
        }

        public static List<AnchorSpec> ReadAnchors(string json, List<string> notes)
        {
            var list = new List<AnchorSpec>();
            if (!(MiniJson.Parse(json) is Dictionary<string, object> o)) return list;
            foreach (var item in MiniJson.Arr(o, "anchors") ?? new List<object>())
            {
                if (!(item is Dictionary<string, object> a) || !(MiniJson.Str(a, "anchor") is string anchor) || anchor.Length == 0) continue;
                var s = new AnchorSpec
                {
                    Id = MiniJson.Str(a, "id") ?? anchor, Anchor = anchor, Prefab = MiniJson.Str(a, "prefab"),
                    Blocking = MiniJson.Str(a, "blocking") ?? "PF_BLK_" + anchor.Replace("Anchor_", ""), Kind = MiniJson.Str(a, "kind") ?? "objet",
                };
                if (Vec(a, "position") is Vector3 p) s.Position = p;
                if (Vec(a, "size") is Vector3 z && z.x > 0 && z.y > 0 && z.z > 0) s.Size = z;
                if (MiniJson.Num(a, "rotation") is double r) s.Rotation = (float)r;
                if (MiniJson.Num(a, "scale") is double k && k > 0) s.Scale = (float)k;
                foreach (var p2 in MiniJson.Arr(a, "pieces") ?? new List<object>())
                    if (p2 is string piece && piece.Trim().Length > 0) s.Pieces.Add(Clean(piece));
                if (list.Any(x => x.Anchor == s.Anchor)) { notes.Add($"ATTENTION ancrage {s.Anchor} en double dans {BoardFile} : le premier compte."); continue; }
                list.Add(s);
            }
            return list;
        }

        static Vector3? Vec(Dictionary<string, object> o, string key)
        {
            if (!(MiniJson.Arr(o, key) is List<object> l) || l.Count < 3) return null;
            float F(object v) => v is double d ? (float)d : float.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : 0f;
            return new Vector3(F(l[0]), F(l[1]), F(l[2]));
        }

        static string Clean(string s) => new string(s.Trim().Select(c => char.IsLetterOrDigit(c) || c == '_' ? c : '_').ToArray());

        static void Board(ExperienceDefinition def, XpImportContext ctx)
        {
            var path = ctx.PackagePath(BoardFile);
            if (!File.Exists(path)) return;
            var specs = ReadAnchors(File.ReadAllText(path), ctx.Log);
            if (specs.Count == 0) return;
            var boardPath = def.Board != null ? AssetDatabase.GetAssetPath(def.Board) : null;
            if (string.IsNullOrEmpty(boardPath)) { ctx.Log.Add("ATTENTION la fiche n'a pas de maquette : ancrages non posés."); return; }

            var root = PrefabUtility.LoadPrefabContents(boardPath);
            int created = 0, moved = 0, kept = 0, visuals = 0;
            try
            {
                var container = root.transform.Find(Container);
                if (container == null)
                {
                    container = new GameObject(Container).transform;
                    container.SetParent(root.transform, false);
                }
                foreach (var s in specs)
                {
                    var t = FindDeep(root.transform, s.Anchor);
                    if (t != null && !t.IsChildOf(container))
                    {
                        kept++;   // posé à la main : on ne le déplace pas
                        continue;
                    }
                    if (t == null)
                    {
                        t = new GameObject(s.Anchor).transform;
                        t.SetParent(container, false);
                        created++;
                    }
                    else if (t.localPosition != s.Position || Mathf.Abs(Mathf.DeltaAngle(t.localEulerAngles.y, s.Rotation)) > 0.01f || t.localScale != Vector3.one * s.Scale) moved++;
                    t.localPosition = s.Position;
                    t.localRotation = Quaternion.Euler(0, s.Rotation, 0);
                    t.localScale = Vector3.one * s.Scale;
                    if (Visual(ctx, t, s)) visuals++;
                }
                PrefabUtility.SaveAsPrefabAsset(root, boardPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            ctx.Log.Add($"Maquette {Path.GetFileName(boardPath)} : {created} ancrage(s) créé(s), {moved} replacé(s), {visuals} visuel(s) posé(s)" +
                        (kept > 0 ? $", {kept} déjà posé(s) à la main (non déplacé(s))." : "."));
        }

        /// <summary>Sous l'ancrage : le prefab final s'il existe dans l'XP, sinon le blocking. Vrai si un objet a été posé.</summary>
        static bool Visual(XpImportContext ctx, Transform anchor, AnchorSpec s)
        {
            if (!string.IsNullOrEmpty(s.Prefab) && anchor.Find(s.Prefab) != null) return false;
            var final = string.IsNullOrEmpty(s.Prefab) ? null : FindPrefab(ctx.XpFolder, s.Prefab);
            if (final != null)
            {
                var old = anchor.Find(s.Blocking);
                if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);   // le vrai asset remplace le blocking
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(final, anchor);
                inst.name = s.Prefab;
                ctx.Log.Add($"Maquette : {s.Prefab} posé sur {s.Anchor} (remplace le blocking).");
                return true;
            }
            if (anchor.childCount > 0) return false;   // déjà un visuel (blocking ou objet posé à la main)
            var blocking = EnsureBlocking(ctx.XpFolder, s);
            var b = (GameObject)PrefabUtility.InstantiatePrefab(blocking, anchor);
            b.name = s.Blocking;
            return true;
        }

        static GameObject FindPrefab(string folder, string name) =>
            AssetDatabase.FindAssets($"{name} t:Prefab", new[] { folder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => Path.GetFileNameWithoutExtension(p) == name)
                .Select(AssetDatabase.LoadAssetAtPath<GameObject>).FirstOrDefault(g => g != null);

        /// <summary>
        /// <c>Art/Prefabs/Blocking/PF_BLK_….prefab</c> : boîte à la taille réelle, pivot au sol ; un morceau d'état = une
        /// tranche horizontale nommée <c>&lt;Nom&gt;_&lt;Morceau&gt;</c>, de bas en haut. Régénéré à chaque import tant
        /// qu'il garde le repère <c>BlockingGenerated</c> ; le retirer pour garder une retouche.
        /// </summary>
        internal static GameObject EnsureBlocking(string xpFolder, AnchorSpec s)
        {
            var folder = $"{xpFolder}/{BlockingFolder}";
            if (!AssetDatabase.IsValidFolder(folder))
            {
                Directory.CreateDirectory(folder);
                AssetDatabase.Refresh();
            }
            var path = $"{folder}/{s.Blocking}.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null && existing.transform.Find("BlockingGenerated") == null) return existing;   // retouché : intouchable

            var root = new GameObject(s.Blocking);
            try
            {
                new GameObject("BlockingGenerated").transform.SetParent(root.transform, false);
                var name = s.Blocking.StartsWith("PF_BLK_") ? s.Blocking.Substring(7) : s.Blocking;
                var parts = s.Pieces.Count > 0 ? s.Pieces : new List<string> { null };
                var h = s.Size.y / parts.Count;
                for (var i = 0; i < parts.Count; i++)
                {
                    var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    UnityEngine.Object.DestroyImmediate(part.GetComponent<Collider>());
                    part.name = parts[i] == null ? name : $"{name}_{parts[i]}";
                    part.transform.SetParent(root.transform, false);
                    part.transform.localScale = new Vector3(s.Size.x, h, s.Size.z);
                    part.transform.localPosition = new Vector3(0, h * (i + 0.5f), 0);
                }
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform c in root)
            {
                var f = FindDeep(c, name);
                if (f != null) return f;
            }
            return null;
        }

        // -------------------------------------------------------------------------------------------------- état
        static Dictionary<string, object> LoadState(XpImportContext ctx)
        {
            var p = ctx.PackagePath(StateFile);
            try { return File.Exists(p) && MiniJson.Parse(File.ReadAllText(p)) is Dictionary<string, object> d ? d : new Dictionary<string, object>(); }
            catch (FormatException) { return new Dictionary<string, object>(); }
        }

        static void SaveState(XpImportContext ctx, Dictionary<string, object> state) =>
            File.WriteAllText(ctx.PackagePath(StateFile), MiniJsonWriter.Write(state));
    }
}
