using System;
using System.Collections.Generic;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Texte de la bulle d'un guide, au rythme de sa voix : la réplique est coupée en pages courtes (fin de phrase de
    /// préférence, sinon entre deux mots), chaque page dure au prorata de sa longueur, et ses mots apparaissent au fil de
    /// la lecture. Logique pure : la vue lui donne le temps lu et la durée de la voix.
    /// </summary>
    public sealed class GuideCaption
    {
        /// <summary>Débit de lecture supposé quand la réplique n'a pas de voix (caractères par seconde).</summary>
        public const float ReadingCharsPerSecond = 14f;

        /// <summary>Durée minimale d'une réplique sans voix (s).</summary>
        public const float MinSilentSeconds = 2.5f;

        readonly List<string> m_Pages = new List<string>();
        readonly List<float> m_Starts = new List<float>();   // fraction (0..1) où commence chaque page
        int m_Total;

        public IReadOnlyList<string> Pages => m_Pages;

        public GuideCaption(string text, int maxChars = 140)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            Split(text.Trim(), Math.Max(20, maxChars), m_Pages);
            foreach (var p in m_Pages) m_Total += p.Length;
            var acc = 0;
            foreach (var p in m_Pages)
            {
                m_Starts.Add(m_Total == 0 ? 0f : (float)acc / m_Total);
                acc += p.Length;
            }
        }

        public bool IsEmpty => m_Pages.Count == 0;

        /// <summary>Durée d'une lecture silencieuse de tout le texte (s).</summary>
        public float SilentSeconds => Math.Max(MinSilentSeconds, m_Total / ReadingCharsPerSecond);

        /// <summary>
        /// Ce que montre la bulle à la fraction <paramref name="progress"/> (0..1) de la voix : la page et le nombre de
        /// caractères déjà apparus (coupé en fin de mot). <paramref name="lead"/> : avance du texte sur la voix (fraction
        /// d'une page), pour que l'œil ne soit jamais en retard sur l'oreille.
        /// </summary>
        public (int page, int visible) At(float progress, float lead = 0.15f)
        {
            if (IsEmpty) return (-1, 0);
            if (float.IsNaN(progress) || progress < 0f) progress = 0f;
            if (progress >= 1f) return (m_Pages.Count - 1, m_Pages[m_Pages.Count - 1].Length);
            var page = 0;
            for (var i = 1; i < m_Starts.Count; i++)
                if (progress >= m_Starts[i]) page = i;
            var start = m_Starts[page];
            var end = page + 1 < m_Starts.Count ? m_Starts[page + 1] : 1f;
            var local = end > start ? (progress - start) / (end - start) : 1f;
            local = Math.Min(1f, local + lead);
            var text = m_Pages[page];
            var n = (int)Math.Ceiling(local * text.Length);
            return (page, WordEnd(text, n));
        }

        // Fin du mot entamé : on ne montre jamais un mot à moitié.
        static int WordEnd(string text, int n)
        {
            if (n <= 0) return 0;
            if (n >= text.Length) return text.Length;
            while (n < text.Length && !char.IsWhiteSpace(text[n])) n++;
            return n;
        }

        static void Split(string text, int max, List<string> pages)
        {
            var rest = text;
            while (rest.Length > max)
            {
                var cut = LastSentenceEnd(rest, max);
                if (cut < max / 3) cut = rest.LastIndexOf(' ', max);
                if (cut <= 0) cut = max;
                pages.Add(rest.Substring(0, cut).Trim());
                rest = rest.Substring(cut).Trim();
            }
            if (rest.Length > 0) pages.Add(rest);
        }

        // Index juste après la dernière fin de phrase (. ! ? … ؟ ;) qui tient dans max, 0 sinon.
        static int LastSentenceEnd(string text, int max)
        {
            for (var i = Math.Min(max, text.Length) - 1; i > 0; i--)
            {
                var c = text[i];
                if ((c == '.' || c == '!' || c == '?' || c == '…' || c == '؟' || c == ';') &&
                    (i + 1 >= text.Length || char.IsWhiteSpace(text[i + 1])))
                    return i + 1;
            }
            return 0;
        }
    }
}
