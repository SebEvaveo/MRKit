using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Evaveo.MRKit.Editor;
using Evaveo.MRKit.Json;
using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.Content.Import
{
    /// <summary>Une réplique à dire : clé (sans langue), texte, langue, voix voulue (nom ou identifiant du moteur).</summary>
    public sealed class VoiceLine
    {
        public string Key, Text, Language, Voice;
        public string OutPath;
    }

    /// <summary>
    /// Moteur de synthèse vocale. Le Kit livre <see cref="SapiVoiceProvider"/> (Windows, hors ligne) ; un autre moteur
    /// (ElevenLabs…) s'ajoute en implémentant cette interface dans n'importe quel assembly Editor : il est trouvé par son
    /// <see cref="Id"/> (champ « Moteur de voix » de la fiche du storyboard).
    /// </summary>
    public interface IVoiceProvider
    {
        string Id { get; }
        /// <summary>Null si le moteur peut dire cette langue, sinon pourquoi pas.</summary>
        string CannotSpeak(string language);
        /// <summary>Écrit un WAV par ligne (<see cref="VoiceLine.OutPath"/>) ; rend les erreurs, une par ligne ratée.</summary>
        List<string> Generate(IReadOnlyList<VoiceLine> lines);
    }

    public static class VoiceProviders
    {
        public static IVoiceProvider Get(string id)
        {
            id = string.IsNullOrWhiteSpace(id) ? SapiVoiceProvider.Name : id.Trim().ToLowerInvariant();
            foreach (var t in TypeCache.GetTypesDerivedFrom<IVoiceProvider>())
            {
                if (t.IsAbstract || t.GetConstructor(Type.EmptyTypes) == null) continue;
                var p = (IVoiceProvider)Activator.CreateInstance(t);
                if (p.Id == id) return p;
            }
            return null;
        }
    }

    /// <summary>
    /// SAPI (System.Speech, voix « Desktop » installées dans Windows) via PowerShell : un seul processus pour toutes les
    /// lignes, WAV 22 050 Hz 16 bits mono. Voix : celle dont le nom contient <see cref="VoiceLine.Voice"/>, sinon la
    /// première de la langue. Une langue sans voix s'installe dans Windows (Paramètres › Heure et langue › Voix).
    /// </summary>
    public sealed class SapiVoiceProvider : IVoiceProvider
    {
        public const string Name = "sapi";
        public string Id => Name;
        List<(string name, string culture)> m_Voices;

        List<(string name, string culture)> Voices()
        {
            if (m_Voices != null) return m_Voices;
            m_Voices = new List<(string, string)>();
            if (Application.platform != RuntimePlatform.WindowsEditor) return m_Voices;
            var r = Run("Add-Type -AssemblyName System.Speech; $s=New-Object System.Speech.Synthesis.SpeechSynthesizer; " +
                        "$s.GetInstalledVoices() | ForEach-Object { $_.VoiceInfo.Name + '|' + $_.VoiceInfo.Culture.Name }");
            foreach (var l in r.Split('\n').Select(x => x.Trim()).Where(x => x.Contains('|')))
            {
                var p = l.Split('|');
                m_Voices.Add((p[0], p[1]));
            }
            return m_Voices;
        }

        public string CannotSpeak(string language)
        {
            if (Application.platform != RuntimePlatform.WindowsEditor) return "SAPI n'existe que sous Windows";
            return Voices().Any(v => v.culture.StartsWith(language, StringComparison.OrdinalIgnoreCase))
                ? null : $"aucune voix Windows en « {language} » (installées : {string.Join(", ", Voices().Select(v => v.name))})";
        }

        string Pick(VoiceLine l)
        {
            var lang = Voices().Where(v => v.culture.StartsWith(l.Language, StringComparison.OrdinalIgnoreCase)).ToList();
            if (!string.IsNullOrWhiteSpace(l.Voice))
            {
                var named = lang.FirstOrDefault(v => v.name.IndexOf(l.Voice, StringComparison.OrdinalIgnoreCase) >= 0);
                if (named.name != null) return named.name;
            }
            return lang.FirstOrDefault().name;
        }

        public List<string> Generate(IReadOnlyList<VoiceLine> lines)
        {
            var errors = new List<string>();
            if (lines.Count == 0) return errors;
            var jobs = Path.Combine(Path.GetTempPath(), $"mrkit_tts_{Guid.NewGuid():N}.tsv");
            var sb = new StringBuilder();
            foreach (var l in lines)
            {
                var voice = Pick(l);
                if (voice == null) { errors.Add($"{l.Key} ({l.Language}) : {CannotSpeak(l.Language)}"); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(l.OutPath))!);
                sb.Append(voice).Append('\t').Append(Path.GetFullPath(l.OutPath)).Append('\t')
                  .Append(l.Text.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ')).Append('\n');
            }
            File.WriteAllText(jobs, sb.ToString(), new UTF8Encoding(false));
            try
            {
                var outp = Run("Add-Type -AssemblyName System.Speech; $s=New-Object System.Speech.Synthesis.SpeechSynthesizer; " +
                               "$f=New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(22050,[System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen,[System.Speech.AudioFormat.AudioChannel]::Mono); " +
                               $"Get-Content -Encoding UTF8 '{jobs.Replace("'", "''")}' | ForEach-Object {{ $p=$_ -split \"`t\",3; " +
                               "try { $s.SelectVoice($p[0]); $s.SetOutputToWaveFile($p[1],$f); $s.Speak($p[2]); $s.SetOutputToNull() } catch { 'ERR|'+$p[1]+'|'+$_.Exception.Message } }");
                errors.AddRange(outp.Split('\n').Where(x => x.StartsWith("ERR|")).Select(x => x.Substring(4).Trim()));
            }
            finally { File.Delete(jobs); }
            return errors;
        }

        static string Run(string script)
        {
            var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command -")
            {
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                UseShellExecute = false, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8,
            };
            using var p = Process.Start(psi)!;
            p.StandardInput.WriteLine("[Console]::OutputEncoding=[Text.Encoding]::UTF8; " + script);
            p.StandardInput.Close();
            var o = p.StandardOutput.ReadToEnd();
            p.WaitForExit(600000);
            return o;
        }
    }

    /// <summary>WAV PCM : lecture du format, assemblage de pistes de même format avec des silences.</summary>
    public static class Wav
    {
        public sealed class Pcm { public int Rate, Channels, Bits; public byte[] Data; }

        public static Pcm Read(string path) => File.Exists(path) ? Parse(File.ReadAllBytes(path)) : null;

        public static Pcm Parse(byte[] b)
        {
            if (b.Length < 44 || Encoding.ASCII.GetString(b, 0, 4) != "RIFF" || Encoding.ASCII.GetString(b, 8, 4) != "WAVE") return null;
            Pcm pcm = null;
            var i = 12;
            while (i + 8 <= b.Length)
            {
                var id = Encoding.ASCII.GetString(b, i, 4);
                var size = BitConverter.ToInt32(b, i + 4);
                if (id == "fmt " && BitConverter.ToInt16(b, i + 8) == 1)
                    pcm = new Pcm { Channels = BitConverter.ToInt16(b, i + 10), Rate = BitConverter.ToInt32(b, i + 12), Bits = BitConverter.ToInt16(b, i + 22) };
                else if (id == "data" && pcm != null)
                {
                    pcm.Data = new byte[Math.Max(0, Math.Min(size, b.Length - i - 8))];
                    Buffer.BlockCopy(b, i + 8, pcm.Data, 0, pcm.Data.Length);
                    return pcm;
                }
                i += 8 + size + (size & 1);
            }
            return null;
        }

        /// <summary>Assemble les pistes (même format exigé) séparées de <paramref name="gap"/> s. Null si formats différents.</summary>
        public static byte[] Concat(IReadOnlyList<Pcm> parts, float gap)
        {
            if (parts.Count == 0 || parts.Any(p => p == null || p.Data == null)) return null;
            var f = parts[0];
            if (parts.Any(p => p.Rate != f.Rate || p.Channels != f.Channels || p.Bits != f.Bits)) return null;
            var block = f.Channels * f.Bits / 8;
            var silence = new byte[(int)(gap * f.Rate) * block];
            using var data = new MemoryStream();
            for (var i = 0; i < parts.Count; i++)
            {
                if (i > 0) data.Write(silence, 0, silence.Length);
                data.Write(parts[i].Data, 0, parts[i].Data.Length);
            }
            using var o = new MemoryStream();
            using var w = new BinaryWriter(o);
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write((int)(36 + data.Length)); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16); w.Write((short)1); w.Write((short)f.Channels); w.Write(f.Rate); w.Write(f.Rate * block); w.Write((short)block); w.Write((short)f.Bits);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write((int)data.Length); w.Write(data.ToArray());
            w.Flush();
            return o.ToArray();
        }
    }

    /// <summary>
    /// Import d'un paquet XP : voix de l'XP depuis <c>voices/voices.json</c>, une piste par réplique et par langue
    /// (<c>Art/Audio/Voix/&lt;langue&gt;/VO_SC01_ARI_01_&lt;langue&gt;.wav</c> + son texte <c>.txt</c> pour la synchro
    /// labiale), puis une piste par scène qui les enchaîne (<c>VO_SC01_&lt;langue&gt;</c>, celle que joue le contenu) et
    /// les voix des cartes (<c>VO_ACCUEIL_…</c>), inscrites dans le groupe <c>&lt;Id&gt;-Data</c>.
    /// <para>Remplacement : un fichier généré porte une marque dans <c>.tts/</c> (moteur, voix, texte) et n'est refait
    /// que si son texte ou sa voix change. Un fichier déposé à la main (enregistrement, export ElevenLabs…) sous le même
    /// nom n'a pas de marque : il n'est jamais écrasé, et la piste de scène l'utilise.</para>
    /// </summary>
    public sealed class XpImportVoices : IXpImportHook
    {
        public int Order => 20;
        const float Gap = 0.45f;

        public void OnXpImported(XpImportContext ctx)
        {
            var path = ctx.PackagePath("voices/voices.json");
            if (!File.Exists(path) || !(MiniJson.Parse(File.ReadAllText(path)) is Dictionary<string, object> doc)) return;
            var providerId = MiniJson.Str(doc, "tts");
            if (providerId == "aucun" || providerId == "none") return;
            var provider = VoiceProviders.Get(providerId);
            if (provider == null) { ctx.Log.Add($"ATTENTION voix : moteur « {providerId} » inconnu (livré : {SapiVoiceProvider.Name})."); return; }

            var root = $"{ctx.XpFolder}/Art/Audio/Voix";
            var langs = ctx.Languages.Count > 0 ? ctx.Languages : new List<string> { "fr" };
            var todo = new List<VoiceLine>();
            var signs = new Dictionary<VoiceLine, string>();
            int kept = 0, same = 0;
            var skipLang = new Dictionary<string, string>();
            foreach (var lang in langs)
            {
                var why = provider.CannotSpeak(lang);
                if (why != null) skipLang[lang] = why;
                Directory.CreateDirectory($"{root}/{lang}");
            }

            void Want(string key, string text, string lang, string voice)
            {
                if (string.IsNullOrEmpty(key) || string.IsNullOrWhiteSpace(text)) return;
                var file = $"{root}/{lang}/{key}_{lang}.wav";
                File.WriteAllText(Path.ChangeExtension(file, ".txt"), text, new UTF8Encoding(false));
                var sign = Sign(provider.Id, voice, text);
                var mark = Mark(file);
                if (File.Exists(file) && !File.Exists(mark)) { kept++; return; }   // enregistrement : intouchable
                if (File.Exists(file) && File.ReadAllText(mark) == sign) { same++; return; }
                if (skipLang.ContainsKey(lang)) return;
                var l = new VoiceLine { Key = key, Text = text, Language = lang, Voice = voice, OutPath = file };
                todo.Add(l);
                signs[l] = sign;
            }

            foreach (var item in (MiniJson.Arr(doc, "lines") ?? new List<object>()).OfType<Dictionary<string, object>>())
                if (MiniJson.Obj(item, "texts") is Dictionary<string, object> texts)
                    foreach (var lang in langs) Want(MiniJson.Str(item, "key"), MiniJson.Str(texts, lang), lang, MiniJson.Str(item, "voice"));
            var tracks = (MiniJson.Arr(doc, "tracks") ?? new List<object>()).OfType<Dictionary<string, object>>().ToList();
            foreach (var t in tracks)   // voix seules (cartes) : un texte, pas de répliques
                if (MiniJson.Obj(t, "texts") is Dictionary<string, object> texts)
                    foreach (var lang in langs) Want(MiniJson.Str(t, "key"), MiniJson.Str(texts, lang), lang, MiniJson.Str(t, "voice"));

            var errors = provider.Generate(todo);
            foreach (var l in todo.Where(l => File.Exists(l.OutPath)))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Mark(l.OutPath))!);
                File.WriteAllText(Mark(l.OutPath), signs[l]);
            }

            // Pistes de scène : les répliques dans l'ordre, séparées d'un court silence.
            int scenes = 0;
            var missing = new List<string>();
            foreach (var t in tracks)
            {
                var key = MiniJson.Str(t, "key");
                var parts = MiniJson.Arr(t, "lines");
                if (key == null || parts == null || parts.Count == 0) continue;
                foreach (var lang in langs)
                {
                    var file = $"{root}/{lang}/{key}_{lang}.wav";
                    if (File.Exists(file) && !File.Exists(Mark(file))) { kept++; continue; }
                    var srcs = parts.OfType<string>().Select(k => $"{root}/{lang}/{k}_{lang}.wav").ToList();
                    if (!srcs.All(File.Exists)) { if (!skipLang.ContainsKey(lang)) missing.Add($"{key}_{lang}"); continue; }
                    var sign = Sign("concat", "", string.Join("|", srcs.Select(s => s + ":" + new FileInfo(s).Length + ":" + File.GetLastWriteTimeUtc(s).Ticks)));
                    if (File.Exists(file) && File.ReadAllText(Mark(file)) == sign) continue;
                    var wav = Wav.Concat(srcs.Select(Wav.Read).ToList(), Gap);
                    if (wav == null)
                    {
                        ctx.Log.Add($"ATTENTION voix : {key}_{lang} non assemblée, répliques de formats différents (même échantillonnage, WAV 16 bits).");
                        continue;
                    }
                    File.WriteAllBytes(file, wav);
                    Directory.CreateDirectory(Path.GetDirectoryName(Mark(file))!);
                    File.WriteAllText(Mark(file), sign);
                    scenes++;
                }
            }

            AssetDatabase.Refresh();
            var group = ctx.XpId + "-Data";
            var registered = AssetDatabase.FindAssets("VO_ t:AudioClip", new[] { root }).Select(AssetDatabase.GUIDToAssetPath)
                .Count(p => ContentAddressables.Register(AssetDatabase.LoadMainAssetAtPath(p), group) != null);

            ctx.Log.Add($"Voix ({provider.Id}) : {todo.Count - errors.Count} réplique(s) générée(s), {same} à jour, {kept} enregistrement(s) gardé(s), " +
                        $"{scenes} piste(s) de scène assemblée(s), {registered} voix dans {group}.");
            foreach (var kv in skipLang) ctx.Log.Add($"ATTENTION voix en « {kv.Key} » non générées : {kv.Value}.");
            foreach (var e in errors.Take(20)) ctx.Log.Add("ATTENTION voix : " + e);
            if (missing.Count > 0) ctx.Log.Add($"ATTENTION pistes de scène incomplètes (répliques manquantes) : {string.Join(", ", missing.Take(20))}.");
        }

        /// <summary>Marque d'un fichier généré : <c>&lt;dossier&gt;/.tts/&lt;nom&gt;.sig</c> (dossier caché, ignoré par Unity).</summary>
        public static string Mark(string wav) =>
            Path.Combine(Path.GetDirectoryName(wav)!, ".tts", Path.GetFileNameWithoutExtension(wav) + ".sig").Replace('\\', '/');

        public static string Sign(string provider, string voice, string text)
        {
            using var sha = SHA256.Create();
            var h = sha.ComputeHash(Encoding.UTF8.GetBytes(provider + "\n" + (voice ?? "") + "\n" + text));
            return provider + ":" + string.Concat(h.Take(12).Select(x => x.ToString("x2")));
        }
    }
}
