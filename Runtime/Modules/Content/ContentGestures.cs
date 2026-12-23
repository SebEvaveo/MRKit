using System;
using System.Collections.Generic;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Gestes d'un participant **sans présentateur** (spec §6, mode autonome) : il n'a pas la main, son toucher, son bouton
    /// ou sa réponse partent en une ligne vers l'hôte, qui les joue dans le scénario. Format <c>XG|kind|a|b</c>
    /// (« | » et « \\ » échappés). Logique pure.
    /// </summary>
    public static class ContentGestures
    {
        public const string Tag = "XG|";
        public const string KindSelect = "select";
        public const string KindButton = "button";
        public const string KindQuiz = "quiz";
        public const string KindSkip = "skip";

        public static string Select(string entity) => Encode(KindSelect, entity, null);
        public static string Button(string id, string entity) => Encode(KindButton, id, entity);
        /// <summary>Réplique passée : la ligne dit laquelle, deux casques qui la passent ensemble n'en sautent qu'une.</summary>
        public static string Skip(string guide, string line) => Encode(KindSkip, guide, line);
        /// <summary>Réponse au quiz : « true » / « false », suivi de « :n » (index de la réponse choisie) si connu.</summary>
        public static string Quiz(string entity, bool right, int answer = -1) =>
            Encode(KindQuiz, entity, (right ? "true" : "false") + (answer >= 0 ? ":" + answer : ""));

        public static string Encode(string kind, string a, string b) => Tag + kind + "|" + Esc(a) + "|" + Esc(b);

        /// <summary>Lit une ligne ; faux si ce n'est pas un geste (autre protocole) ou s'il est mal formé.</summary>
        public static bool TryDecode(string line, out string kind, out string a, out string b)
        {
            kind = a = b = null;
            if (line == null || !line.StartsWith(Tag)) return false;
            var parts = Split(line.Substring(Tag.Length));
            if (parts.Count != 3 || string.IsNullOrEmpty(parts[0])) return false;
            kind = parts[0];
            a = parts[1].Length == 0 ? null : parts[1];
            b = parts[2].Length == 0 ? null : parts[2];
            return kind == KindSelect || kind == KindButton || kind == KindQuiz || kind == KindSkip;
        }

        static string Esc(string s) => string.IsNullOrEmpty(s) ? "" : s.Replace("\\", "\\\\").Replace("|", "\\p");

        static List<string> Split(string s)
        {
            var parts = new List<string>();
            var cur = new System.Text.StringBuilder();
            for (var i = 0; i < s.Length; i++)
            {
                var c = s[i];
                if (c == '\\' && i + 1 < s.Length)
                {
                    var n = s[++i];
                    cur.Append(n == 'p' ? '|' : n);
                }
                else if (c == '|') { parts.Add(cur.ToString()); cur.Clear(); }
                else cur.Append(c);
            }
            parts.Add(cur.ToString());
            return parts;
        }
    }
}
