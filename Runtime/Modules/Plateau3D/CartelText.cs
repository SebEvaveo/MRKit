using System;
using System.Collections.Generic;
using System.Text;

namespace Evaveo.MRKit.Plateau3D
{
    /// <summary>
    /// Texte d'un cartel de point d'intérêt (Kit Plateau3D, 2026-12-04). Le guide UI des XP Plateau 3D limite un cartel à
    /// 350 caractères par page et proscrit le défilement en VR : un texte plus long se découpe en pages (1/2, 2/2), à une
    /// fin de phrase si possible, sinon entre deux mots. Logique pure, testée.
    /// </summary>
    public static class CartelText
    {
        public const int DefaultMax = 350;

        /// <summary>Page courte : en dessous de cette longueur, la phrase suivante s'ajoute (« Ici, pas de comédiens. »).</summary>
        public const int BriefMin = 30;

        /// <summary>Découpe <paramref name="text"/> en pages d'au plus <paramref name="max"/> caractères (au moins une page).</summary>
        public static List<string> Paginate(string text, int max = DefaultMax)
        {
            var pages = new List<string>();
            max = Math.Max(20, max);
            var clean = Normalise(text);
            if (clean.Length == 0)
            {
                pages.Add("");
                return pages;
            }
            var page = new StringBuilder();
            foreach (var sentence in Sentences(clean))
            {
                if (Fits(page, sentence, max))
                {
                    Append(page, sentence);
                    continue;
                }
                if (page.Length > 0)
                {
                    pages.Add(page.ToString());
                    page.Clear();
                }
                if (sentence.Length <= max)
                {
                    page.Append(sentence);
                    continue;
                }
                // phrase plus longue qu'une page : entre deux mots
                foreach (var word in sentence.Split(' '))
                {
                    if (!Fits(page, word, max) && page.Length > 0)
                    {
                        pages.Add(page.ToString());
                        page.Clear();
                    }
                    if (word.Length > max)
                    {
                        for (var i = 0; i < word.Length; i += max)
                            pages.Add(word.Substring(i, Math.Min(max, word.Length - i)));
                        continue;
                    }
                    Append(page, word);
                }
            }
            if (page.Length > 0)
                pages.Add(page.ToString());
            return pages;
        }

        /// <summary>
        /// Comme <see cref="Paginate"/>, mais la première page ne porte que la première phrase (et la suivante si elle est
        /// trop courte pour dire quelque chose seule, <see cref="BriefMin"/>) : à lire d'un coup d'œil pendant la voix off. Le reste suit aux pages suivantes, rien n'est perdu.
        /// </summary>
        public static List<string> PaginateBrief(string text, int max = DefaultMax)
        {
            var first = new StringBuilder();
            var rest = new StringBuilder();
            foreach (var sentence in Sentences(Normalise(text)))
            {
                Append(rest.Length == 0 && first.Length < BriefMin ? first : rest, sentence);
            }
            var pages = Paginate(first.ToString(), max);
            if (rest.Length > 0) pages.AddRange(Paginate(rest.ToString(), max));
            return pages;
        }

        /// <summary>Faits cités par un point : ceux de son texte, puis celui de son chiffre clé (sans doublon).</summary>
        public static List<string> CitedFacts(Pack.Point point)
        {
            var ids = new List<string>();
            if (point == null) return ids;
            foreach (var id in point.Facts)
                if (!string.IsNullOrEmpty(id) && !ids.Contains(id)) ids.Add(id);
            if (!string.IsNullOrEmpty(point.KeyFigureFact) && !ids.Contains(point.KeyFigureFact))
                ids.Add(point.KeyFigureFact);
            return ids;
        }

        /// <summary>Titres des sources des faits cités, dans l'ordre, sans doublon (faits inconnus ignorés).</summary>
        public static List<string> Sources(Pack.Point point, Facts facts)
        {
            var titles = new List<string>();
            if (facts == null) return titles;
            foreach (var id in CitedFacts(point))
                if (facts.ById.TryGetValue(id, out var f) && !string.IsNullOrEmpty(f.SourceTitle) && !titles.Contains(f.SourceTitle))
                    titles.Add(f.SourceTitle);
            return titles;
        }

        /// <summary>
        /// Vrai tant qu'un fait cité n'est pas relu par l'expert (ou inconnu, ou sans base de faits) : l'interface
        /// affiche alors « Version de travail ».
        /// </summary>
        public static bool IsWorkingVersion(Pack.Point point, Facts facts)
        {
            var ids = CitedFacts(point);
            return facts == null || !facts.AllReady(ids);
        }

        static string Normalise(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            return string.Join(" ", text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
        }

        /// <summary>Phrases : coupure après . ! ? … suivi d'une espace (le signe reste avec sa phrase).</summary>
        static IEnumerable<string> Sentences(string text)
        {
            var start = 0;
            for (var i = 0; i < text.Length - 1; i++)
            {
                var c = text[i];
                if ((c == '.' || c == '!' || c == '?' || c == '…') && text[i + 1] == ' ')
                {
                    yield return text.Substring(start, i + 1 - start);
                    start = i + 2;
                }
            }
            if (start < text.Length)
                yield return text.Substring(start);
        }

        static bool Fits(StringBuilder page, string part, int max) =>
            page.Length + (page.Length > 0 ? 1 : 0) + part.Length <= max;

        static void Append(StringBuilder page, string part)
        {
            if (page.Length > 0) page.Append(' ');
            page.Append(part);
        }
    }
}
