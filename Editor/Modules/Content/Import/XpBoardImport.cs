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
    /// <item><c>xp.json</c> → thème des panels (<c>&lt;Id&gt;Theme.uss</c>, jetons --mr-* ; jamais la palette de DA ni un thème fait à la main), modules demandés,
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

            // Thème des panels (jetons --mr-* de <Id>Theme.uss) : champs « Panel » du storyboard, distincts de la palette
            // de direction artistique (un document pour l'art, jamais appliqué ici).
            var tokens = MrTheme(xp);
            if (tokens != null)
            {
                var key = string.Join(";", tokens.Select(kv => kv.Key + "=" + kv.Value));
                if (MiniJson.Str(state, "theme") != key)
                {
                    var r = WriteTheme(def, tokens, MiniJson.Str(xp, "ui_fond").Trim());
                    ctx.Log.Add(r.StartsWith("OK") ? "Fiche : " + r.Substring(3) : "ATTENTION thème : " + r);
                    if (r.StartsWith("OK")) state["theme"] = key;
                }
            }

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

        // ------------------------------------------------------------------------------------------------ thème
        internal const string ThemeHeader = "/* Généré par l'import du storyboard";

        /// <summary>
        /// Les 11 jetons <c>--mr-*</c> d'un thème de panel depuis les champs du storyboard (<c>ui_fond</c>,
        /// <c>ui_fond_opacite</c>, <c>ui_texte</c>, <c>ui_texte_doux</c>, <c>ui_accent</c>, <c>ui_texte_accent</c>,
        /// <c>ui_contour</c>) ; null sans fond, texte et accent. Même règle que l'aperçu du storyboard.
        /// </summary>
        public static SortedDictionary<string, string> MrTheme(Dictionary<string, object> xp)
        {
            string Hex(string k) { var v = (MiniJson.Str(xp, k) ?? "").Trim().ToUpperInvariant(); return System.Text.RegularExpressions.Regex.IsMatch(v, "^#[0-9A-F]{6}$") ? v : null; }
            var fond = Hex("ui_fond"); var texte = Hex("ui_texte"); var accent = Hex("ui_accent");
            if (fond == null || texte == null || accent == null) return null;
            var opText = MiniJson.Str(xp, "ui_fond_opacite");
            var op = MiniJson.Num(xp, "ui_fond_opacite") ?? (double.TryParse(opText, NumberStyles.Float, CultureInfo.InvariantCulture, out var o) ? o : 100);
            op = op > 0 && op <= 100 ? op / 100 : 1;
            string Rgba(string h, double al) { ColorUtility.TryParseHtmlString(h, out var c); return $"rgba({Mathf.RoundToInt(c.r * 255)}, {Mathf.RoundToInt(c.g * 255)}, {Mathf.RoundToInt(c.b * 255)}, {Math.Round(al, 2).ToString(CultureInfo.InvariantCulture)})"; }
            string Darken(string h, float k) { ColorUtility.TryParseHtmlString(h, out var c); return "#" + ColorUtility.ToHtmlStringRGB(new Color(c.r * (1 - k), c.g * (1 - k), c.b * (1 - k))); }
            ColorUtility.TryParseHtmlString(accent, out var ac);
            float Lin(float v) => v <= 0.03928f ? v / 12.92f : Mathf.Pow((v + 0.055f) / 1.055f, 2.4f);
            var lum = 0.2126f * Lin(ac.r) + 0.7152f * Lin(ac.g) + 0.0722f * Lin(ac.b);
            return new SortedDictionary<string, string>(StringComparer.Ordinal)
            {
                ["--mr-base"] = op < 1 ? Rgba(fond, op) : fond,
                ["--mr-base-edge"] = Hex("ui_contour") ?? Rgba(texte, 0.18),
                ["--mr-text"] = texte,
                ["--mr-text-soft"] = Hex("ui_texte_doux") ?? Rgba(texte, 0.72),
                ["--mr-accent"] = accent,
                ["--mr-accent-edge"] = Darken(accent, 0.25f),
                ["--mr-accent-text"] = Hex("ui_texte_accent") ?? (lum > 0.4f ? "#1A1A1A" : "#FFFFFF"),
                ["--mr-secondary"] = Rgba(texte, 0.08),
                ["--mr-secondary-edge"] = Rgba(texte, 0.18),
                ["--mr-disabled"] = "rgba(255, 255, 255, 0.06)",
                ["--mr-disabled-text"] = Rgba(texte, 0.35),
            };
        }

        /// <summary>
        /// <c>Dev/UI/&lt;Id&gt;Theme.uss</c> avec les jetons, importé par le .tss de l'XP après le thème du Kit. Un thème
        /// fait à la main (sans l'en-tête généré) n'est jamais écrasé : rend « ATTENTION … » à la place.
        /// </summary>
        static string WriteTheme(ExperienceDefinition def, SortedDictionary<string, string> tokens, string fond)
        {
            // Fiche : couleurs principales alignées sur le thème (accent, bord d'accent, fond opaque) ; crée le .tss au besoin.
            var colors = XpCatalog.SetColors(def.Id, tokens["--mr-accent"], tokens["--mr-accent-edge"], fond);
            if (!colors.StartsWith("OK")) return colors;
            var ui = Path.GetDirectoryName(AssetDatabase.GetAssetPath(def))!.Replace('\\', '/') + "/Dev/UI";
            var path = $"{ui}/{def.Id}Theme.uss";
            if (File.Exists(path) && !File.ReadAllText(path).StartsWith(ThemeHeader))
                return $"thème fait à la main gardé ({path}) : les couleurs du storyboard n'y sont pas appliquées.";
            File.WriteAllText(path, ThemeHeader + " : ne pas modifier à la main, le storyboard le réécrit. */\n:root {\n" +
                string.Concat(tokens.Select(kv => $"    {kv.Key}: {kv.Value};\n")) + "}\n", new System.Text.UTF8Encoding(false));
            AssetDatabase.ImportAsset(path);
            var tssPath = def.Theme != null ? AssetDatabase.GetAssetPath(def.Theme) : null;
            if (!string.IsNullOrEmpty(tssPath) && File.Exists(tssPath))
            {
                var text = File.ReadAllText(tssPath);
                if (!text.Contains($"{def.Id}Theme.uss"))
                {
                    File.WriteAllText(tssPath, text.TrimEnd() + $"\n@import url(\"{def.Id}Theme.uss\");\n", new System.Text.UTF8Encoding(false));
                    AssetDatabase.ImportAsset(tssPath);
                }
            }
            return $"OK thème des panels {path} ({tokens["--mr-base"]}, texte {tokens["--mr-text"]}, accent {tokens["--mr-accent"]}).";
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
            /// <summary>Le storyboard donne une place : sinon l'ancrage se place dans Unity et l'import ne le bouge pas.</summary>
            public bool HasPosition;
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
                if (Vec(a, "position") is Vector3 p) { s.Position = p; s.HasPosition = true; }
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
            var toPlace = new List<string>();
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
                        if (!s.HasPosition) toPlace.Add(s.Anchor);
                    }
                    else if (!s.HasPosition) { if (Visual(ctx, t, s)) visuals++; continue; }   // placé dans Unity : on ne le bouge pas
                    else if (t.localPosition != s.Position || Mathf.Abs(Mathf.DeltaAngle(t.localEulerAngles.y, s.Rotation)) > 0.01f || t.localScale != Vector3.one * s.Scale) moved++;
                    if (s.HasPosition)
                    {
                        t.localPosition = s.Position;
                        t.localRotation = Quaternion.Euler(0, s.Rotation, 0);
                        t.localScale = Vector3.one * s.Scale;
                    }
                    if (Visual(ctx, t, s)) visuals++;
                }
                PrefabUtility.SaveAsPrefabAsset(root, boardPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            ctx.Log.Add($"Maquette {Path.GetFileName(boardPath)} : {created} ancrage(s) créé(s), {moved} replacé(s), {visuals} visuel(s) posé(s)" +
                        (kept > 0 ? $", {kept} déjà posé(s) à la main (non déplacé(s))." : "."));
            if (toPlace.Count > 0)
                ctx.Log.Add($"ATTENTION ancrage(s) créé(s) au centre de la maquette, à placer dans Unity : {string.Join(", ", toPlace)}.");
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
