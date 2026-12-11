using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Evabox;
using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.Presenter.Editor
{
    /// <summary>
    /// Range les voix d'un personnage selon la norme <see cref="PresenterVoices"/> : renomme audio + texte en
    /// <c>VO_&lt;Perso&gt;_&lt;NN&gt;_&lt;langue&gt;</c> (GUID gardés), réécrit les .txt en UTF-8, convertit les anciennes pistes SAPI
    /// en JSON Evabox, puis calcule une piste <c>_Visemes.asset</c> par audio. CLI : <c>PresenterVoiceTools.Normalize(dossier)</c>.
    /// </summary>
    public static class PresenterVoiceTools
    {
        static readonly string[] s_Audio = { ".wav", ".mp3", ".ogg" };

        [MenuItem("Assets/MRKit/Personnage/Normaliser les voix du dossier", true)]
        static bool CanNormalize() => Selection.assetGUIDs.Any(g => AssetDatabase.IsValidFolder(AssetDatabase.GUIDToAssetPath(g)));

        [MenuItem("Assets/MRKit/Personnage/Normaliser les voix du dossier", false, 500)]
        static void NormalizeSelection()
        {
            foreach (var g in Selection.assetGUIDs)
            {
                var p = AssetDatabase.GUIDToAssetPath(g);
                if (AssetDatabase.IsValidFolder(p)) Debug.Log(Normalize(p));
            }
        }

        /// <summary>
        /// Normalise les audios de <paramref name="folder"/> (non récursif). Le personnage = nom du dossier, ou de son
        /// parent si le dossier s'appelle <c>Voice</c>. Renvoie « OK … » ou « ERREUR … ».
        /// </summary>
        public static string Normalize(string folder, string character = null, string language = null)
        {
            folder = folder.Replace('\\', '/').TrimEnd('/');
            if (!AssetDatabase.IsValidFolder(folder)) return "ERREUR dossier introuvable : " + folder;
            if (string.IsNullOrEmpty(character))
            {
                var name = Path.GetFileName(folder);
                character = name == "Voice" ? Path.GetFileName(Path.GetDirectoryName(folder)) : name;
            }
            character = PresenterVoices.Clean(character);

            var clips = Directory.GetFiles(folder)
                .Where(f => s_Audio.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .Select(f => f.Replace('\\', '/')).OrderBy(f => f).ToList();
            if (clips.Count == 0) return "ERREUR aucun audio dans " + folder;

            var used = new HashSet<int>(clips.Select(c => Path.GetFileNameWithoutExtension(c))
                .Where(PresenterVoices.IsNormalized).Select(s => int.Parse(s.Split('_')[2])));
            int next = 1, renamed = 0, tracks = 0;
            var report = new StringBuilder();
            foreach (var clipPath in clips)
            {
                string stem = Path.GetFileNameWithoutExtension(clipPath);
                string text = Companion(folder, stem);
                string track = folder + "/" + stem + "_Visemes.asset";
                if (!PresenterVoices.IsNormalized(stem))
                {
                    while (used.Contains(next)) next++;
                    used.Add(next);
                    string lang = language ?? AssetDatabase.LoadAssetAtPath<EvaboxVisemeTrack>(track)?.language ?? "fr";
                    string target = PresenterVoices.Name(character, next, lang);
                    Rename(clipPath, target, report);
                    if (text != null) { Rename(text, target, report); text = folder + "/" + target + Path.GetExtension(text); }
                    if (AssetDatabase.LoadAssetAtPath<EvaboxVisemeTrack>(track) != null) Rename(track, target + "_Visemes", report);
                    stem = target;
                    renamed++;
                }
                if (text != null && text.EndsWith(".txt")) text = FixText(text, folder + "/" + stem, report);
                if (Bake(folder, stem, text, report)) tracks++;
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return "OK " + clips.Count + " audio(s), " + renamed + " renommé(s), " + tracks + " piste(s) calculée(s) — " + character + "\n" + report;
        }

        static string Companion(string folder, string stem)
        {
            foreach (var ext in new[] { ".json", ".txt" })
                if (File.Exists(folder + "/" + stem + ext)) return folder + "/" + stem + ext;
            return null;
        }

        static void Rename(string path, string newStem, StringBuilder report)
        {
            if (Path.GetFileNameWithoutExtension(path) == newStem) return;
            string err = AssetDatabase.RenameAsset(path, newStem);
            report.AppendLine(string.IsNullOrEmpty(err) ? "  " + Path.GetFileName(path) + " → " + newStem + Path.GetExtension(path) : "  ERREUR " + err);
        }

        /// <summary>Texte en UTF-8 ; ancienne piste SAPI convertie en .json Evabox (la piste SAPI est retirée).</summary>
        static string FixText(string txt, string stemPath, StringBuilder report)
        {
            var bytes = File.ReadAllBytes(txt);
            string content;
            try { content = new UTF8Encoding(false, true).GetString(bytes); }
            catch (DecoderFallbackException)
            {
                content = Encoding.GetEncoding(1252).GetString(bytes);
                File.WriteAllText(txt, content, new UTF8Encoding(false));
                report.AppendLine("  " + Path.GetFileName(txt) + " réécrit en UTF-8");
            }
            if (!PresenterVoices.IsSapi(content)) return txt;

            var clip = LoadClip(stemPath);
            var keys = PresenterVoices.FromSapi(content, clip != null ? clip.length : 0f);
            string json = stemPath + ".json";
            File.WriteAllText(json, EvaboxVisemeFile.ToJson("", "fr", keys), new UTF8Encoding(false));
            AssetDatabase.ImportAsset(json);
            AssetDatabase.DeleteAsset(txt);
            report.AppendLine("  " + Path.GetFileName(txt) + " (visèmes SAPI) → " + Path.GetFileName(json));
            return json;
        }

        static AudioClip LoadClip(string stemPath)
        {
            foreach (var ext in s_Audio)
            {
                var c = AssetDatabase.LoadAssetAtPath<AudioClip>(stemPath + ext);
                if (c != null) return c;
            }
            return null;
        }

        static bool Bake(string folder, string stem, string script, StringBuilder report)
        {
            var clip = LoadClip(folder + "/" + stem);
            if (clip == null) return false;
            string path = folder + "/" + stem + "_Visemes.asset";
            var track = AssetDatabase.LoadAssetAtPath<EvaboxVisemeTrack>(path);
            if (track == null)
            {
                track = ScriptableObject.CreateInstance<EvaboxVisemeTrack>();
                AssetDatabase.CreateAsset(track, path);
            }
            track.clip = clip;
            if (script != null) track.script = AssetDatabase.LoadAssetAtPath<TextAsset>(script);
            track.language = PresenterVoices.LanguageOf(stem) ?? track.language;
            if (track.script == null && string.IsNullOrWhiteSpace(track.text))
            {
                report.AppendLine("  " + stem + " : ni texte ni JSON, piste non calculée (ajouter " + stem + ".txt)");
                EditorUtility.SetDirty(track);
                return false;
            }
            string err = EvaboxVisemeBake.Bake(track);
            if (err != null) { report.AppendLine("  " + stem + " : " + err); return false; }
            EditorUtility.SetDirty(track);
            return true;
        }
    }
}
