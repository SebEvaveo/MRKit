using System.Collections.Generic;
using System.Text;

namespace Evaveo.MRKit.Localization
{
    /// <summary>
    /// Arabic for TextMeshPro, which neither joins letters nor lays text right to left: each letter becomes its
    /// presentation form (isolated, initial, medial, final; lam-alef ligatures), then the line is put in visual order
    /// (right-to-left runs reversed, Latin words and numbers kept as they read). UI Toolkit with the advanced text
    /// generator does all this itself: use this only for TextMeshPro texts (the 3D keys, labels in the scene), with a
    /// font that has the presentation forms (Noto Sans Arabic, fallback of the Kit's TMP font).
    /// Text without Arabic is returned unchanged. One line: TextMeshPro wraps after this, so keep such texts short.
    /// </summary>
    public static class ArabicShaper
    {
        // Letter → isolated form; dual-joining letters have 4 forms in a row (iso, fin, ini, med), right-joining 2 (iso, fin).
        static readonly Dictionary<char, (char iso, bool dual)> k_Forms = new()
        {
            ['ء'] = ('ﺀ', false), ['آ'] = ('ﺁ', false), ['أ'] = ('ﺃ', false),
            ['ؤ'] = ('ﺅ', false), ['إ'] = ('ﺇ', false), ['ئ'] = ('ﺉ', true),
            ['ا'] = ('ﺍ', false), ['ب'] = ('ﺏ', true), ['ة'] = ('ﺓ', false),
            ['ت'] = ('ﺕ', true), ['ث'] = ('ﺙ', true), ['ج'] = ('ﺝ', true),
            ['ح'] = ('ﺡ', true), ['خ'] = ('ﺥ', true), ['د'] = ('ﺩ', false),
            ['ذ'] = ('ﺫ', false), ['ر'] = ('ﺭ', false), ['ز'] = ('ﺯ', false),
            ['س'] = ('ﺱ', true), ['ش'] = ('ﺵ', true), ['ص'] = ('ﺹ', true),
            ['ض'] = ('ﺽ', true), ['ط'] = ('ﻁ', true), ['ظ'] = ('ﻅ', true),
            ['ع'] = ('ﻉ', true), ['غ'] = ('ﻍ', true), ['ف'] = ('ﻑ', true),
            ['ق'] = ('ﻕ', true), ['ك'] = ('ﻙ', true), ['ل'] = ('ﻝ', true),
            ['م'] = ('ﻡ', true), ['ن'] = ('ﻥ', true), ['ه'] = ('ﻩ', true),
            ['و'] = ('ﻭ', false), ['ى'] = ('ﻯ', false), ['ي'] = ('ﻱ', true),
        };

        // Lam + alef variant → isolated ligature (final = +1).
        static readonly Dictionary<char, char> k_LamAlef = new()
        {
            ['آ'] = 'ﻵ', ['أ'] = 'ﻷ', ['إ'] = 'ﻹ', ['ا'] = 'ﻻ',
        };

        const char k_Tatweel = 'ـ';

        public static bool HasArabic(string s)
        {
            if (string.IsNullOrEmpty(s))
                return false;
            foreach (var c in s)
                if (c >= '؀' && c <= 'ۿ')
                    return true;
            return false;
        }

        /// <summary>The text ready for TextMeshPro: joined and in visual order. Unchanged when it has no Arabic.</summary>
        public static string ForTmp(string s)
        {
            if (!HasArabic(s))
                return s;
            var lines = s.Split('\n');
            for (var i = 0; i < lines.Length; i++)
                lines[i] = Visual(Join(lines[i]));
            return string.Join("\n", lines);
        }

        /// <summary>Marks (harakat): no shape of their own, do not break a join.</summary>
        static bool Transparent(char c) => (c >= 'ً' && c <= 'ٟ') || c == 'ٰ';

        static bool JoinsForward(char c) => c == k_Tatweel || (k_Forms.TryGetValue(c, out var f) && f.dual);

        static bool Joinable(char c) => c == k_Tatweel || k_Forms.ContainsKey(c);

        /// <summary>Letters → presentation forms (logical order kept).</summary>
        public static string Join(string s)
        {
            var sb = new StringBuilder(s.Length);
            for (var i = 0; i < s.Length; i++)
            {
                var c = s[i];
                if (!k_Forms.TryGetValue(c, out var form))
                {
                    sb.Append(c);
                    continue;
                }
                var prev = Neighbour(s, i, -1);
                var next = Neighbour(s, i, +1);
                var joinPrev = prev >= 0 && JoinsForward(s[prev]);

                // Lam-alef: one ligature for both letters.
                if (c == 'ل' && next >= 0 && k_LamAlef.TryGetValue(s[next], out var lig))
                {
                    sb.Append((char)(lig + (joinPrev ? 1 : 0)));
                    for (var k = i + 1; k < next; k++)
                        sb.Append(s[k]);   // Marks between them stay.
                    i = next;
                    continue;
                }

                var joinNext = form.dual && next >= 0 && Joinable(s[next]);
                int offset;
                if (!form.dual)
                    offset = joinPrev ? 1 : 0;
                else if (joinPrev && joinNext)
                    offset = 3;
                else if (joinNext)
                    offset = 2;
                else
                    offset = joinPrev ? 1 : 0;
                sb.Append((char)(form.iso + offset));
            }
            return sb.ToString();
        }

        static int Neighbour(string s, int i, int step)
        {
            for (var k = i + step; k >= 0 && k < s.Length; k += step)
                if (!Transparent(s[k]))
                    return k;
            return -1;
        }

        static bool IsLtr(char c) => (c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') ||
                                     (c >= 'À' && c <= 'ɏ') || (c >= 'Ͱ' && c <= 'Ͽ');

        static char Mirror(char c) => c switch
        {
            '(' => ')', ')' => '(', '[' => ']', ']' => '[', '«' => '»', '»' => '«', '<' => '>', '>' => '<',
            _ => c,
        };

        /// <summary>
        /// Logical → visual for a right-to-left line: runs of left-to-right characters (Latin, Greek, digits, with
        /// « . , : - / % » between them as in « 12.5 ») keep their order, everything else is reversed and mirrored.
        /// </summary>
        public static string Visual(string s)
        {
            var runs = new List<(bool ltr, string text)>();
            var i = 0;
            while (i < s.Length)
            {
                var start = i;
                if (IsLtr(s[i]))
                {
                    var end = i;
                    while (i < s.Length)
                    {
                        if (IsLtr(s[i]))
                        {
                            i++;
                            end = i;
                        }
                        else if (i + 1 < s.Length && IsLtr(s[i + 1]) && ".,:-/%".IndexOf(s[i]) >= 0)
                            i++;
                        else
                            break;
                    }
                    i = end;
                    runs.Add((true, s.Substring(start, end - start)));
                }
                else
                {
                    while (i < s.Length && !IsLtr(s[i]))
                        i++;
                    runs.Add((false, s.Substring(start, i - start)));
                }
            }
            var sb = new StringBuilder(s.Length);
            for (var r = runs.Count - 1; r >= 0; r--)
            {
                if (runs[r].ltr)
                {
                    sb.Append(runs[r].text);
                    continue;
                }
                var t = runs[r].text;
                for (var k = t.Length - 1; k >= 0; k--)
                    sb.Append(Mirror(t[k]));
            }
            return sb.ToString();
        }
    }
}
