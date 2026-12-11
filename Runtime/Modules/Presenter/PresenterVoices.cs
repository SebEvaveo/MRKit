using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using Evabox;

namespace Evaveo.MRKit.Presenter
{
    /// <summary>
    /// Norme des données de voix d'un personnage (logique pure, testée). Dans <c>Art/Characters/&lt;…&gt;/&lt;Perso&gt;/Voice/</c> :
    /// <list type="bullet">
    /// <item><c>VO_&lt;Perso&gt;_&lt;NN&gt;_&lt;langue&gt;.wav|mp3|ogg</c> : l'audio ;</item>
    /// <item>même nom en <c>.txt</c> (le texte dit, UTF-8) ou <c>.json</c> (visèmes datés : Evabox, Rhubarb, horodatage ElevenLabs) ;</item>
    /// <item>même nom + <c>_Visemes.asset</c> : la piste Evabox calculée (<see cref="EvaboxVisemeTrack"/>), c'est elle que le script référence.</item>
    /// </list>
    /// </summary>
    public static class PresenterVoices
    {
        static readonly Regex s_Normalized = new Regex(@"^VO_([A-Za-z0-9]+)_(\d{2})_([a-z]{2})$");
        static readonly Regex s_SapiLine = new Regex(@"^\s*\d+\s*;\s*\d+\s*(;\s*\d+\s*)?$");

        /// <summary>Nom normé, ex. <c>VO_Notable_01_fr</c>.</summary>
        public static string Name(string character, int index, string language) =>
            "VO_" + Clean(character) + "_" + index.ToString("00", CultureInfo.InvariantCulture) + "_" + Lang(language);

        public static bool IsNormalized(string stem) => s_Normalized.IsMatch(stem ?? "");

        /// <summary>Langue d'un nom normé, sinon null.</summary>
        public static string LanguageOf(string stem)
        {
            var m = s_Normalized.Match(stem ?? "");
            return m.Success ? m.Groups[3].Value : null;
        }

        /// <summary>Identifiant sans espace ni accent ni ponctuation (« Le notable » → « LeNotable »).</summary>
        public static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "Perso";
            var d = s.Normalize(System.Text.NormalizationForm.FormD);
            var sb = new System.Text.StringBuilder();
            bool up = true;
            foreach (char c in d)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
                if (c < 128 && char.IsLetterOrDigit(c)) { sb.Append(up ? char.ToUpperInvariant(c) : c); up = false; }
                else up = true;
            }
            return sb.Length > 0 ? sb.ToString() : "Perso";
        }

        static string Lang(string l) => string.IsNullOrEmpty(l) || l.Length < 2 ? "fr" : l.Substring(0, 2).ToLowerInvariant();

        /// <summary>Ancien fichier de visèmes SAPI (« ms;visème;durée » par ligne, GauloisParle) ?</summary>
        public static bool IsSapi(string content)
        {
            if (string.IsNullOrWhiteSpace(content)) return false;
            int n = 0;
            foreach (var line in content.Split('\n'))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                if (!s_SapiLine.IsMatch(line)) return false;
                n++;
            }
            return n > 0;
        }

        /// <summary>
        /// Clés Evabox depuis une piste SAPI. SAPI date sur une horloge qui ne suit pas la fréquence du wav : la piste
        /// est recalée sur <paramref name="clipLength"/> (s) quand on la connaît (&gt; 0), comme le faisait GauloisParle.
        /// </summary>
        public static List<EvaboxVisemeKey> FromSapi(string content, float clipLength)
        {
            var keys = new List<EvaboxVisemeKey>();
            float end = 0f;
            foreach (var line in content.Split('\n'))
            {
                var p = line.Trim().Split(';');
                if (p.Length < 2 || !int.TryParse(p[0], out int ms) || !int.TryParse(p[1], out int v)) continue;
                int d = 0;
                if (p.Length > 2) int.TryParse(p[2], out d);
                int vis = PresenterLayout.SapiToOculus[v < 0 ? 0 : v > 21 ? 21 : v];
                keys.Add(new EvaboxVisemeKey(ms / 1000f, vis, vis == EvaboxViseme.Sil ? 0f : 1f));
                end = System.Math.Max(end, (ms + d) / 1000f);
            }
            keys.Sort((a, b) => a.time.CompareTo(b.time));
            if (clipLength > 0f && end > 0.1f)
            {
                float k = clipLength / end;
                for (int i = 0; i < keys.Count; i++) { var e = keys[i]; e.time *= k; keys[i] = e; }
            }
            if (keys.Count > 0 && keys[keys.Count - 1].viseme != EvaboxViseme.Sil)
                keys.Add(new EvaboxVisemeKey(clipLength > 0f ? clipLength : end, EvaboxViseme.Sil, 0f));
            return keys;
        }
    }
}
