using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Evaveo.MRKit.Localization
{
    /// <summary>What the project says about one language: its code, its name in itself, its direction.</summary>
    public readonly struct LanguageInfo
    {
        public readonly string Code;
        public readonly string NativeName;
        public readonly bool Rtl;

        public LanguageInfo(string code, string nativeName, bool rtl)
        {
            Code = code;
            NativeName = nativeName;
            Rtl = rtl;
        }
    }

    /// <summary>
    /// Pure language rules: which languages the project knows (registered from its locales, nothing written here),
    /// direction, which language to start in, the fallback chain, named holes ({food}).
    /// </summary>
    public static class LocRules
    {
        /// <summary>Source language when the project declares none (Unity Localization's project locale).</summary>
        public const string DefaultSource = "en";

        static readonly Regex k_Hole = new(@"\{([A-Za-z_][A-Za-z0-9_]*)\}", RegexOptions.Compiled);
        static readonly Dictionary<string, LanguageInfo> s_Known = new();

        /// <summary>Source language of the project: last language of every fallback chain, language of the Kit's texts.</summary>
        public static string Source { get; private set; } = DefaultSource;

        /// <summary>Declares the project's languages (from its locales and their <c>KitLanguage</c> metadata) and its source.</summary>
        public static void Register(IEnumerable<LanguageInfo> languages, string source)
        {
            s_Known.Clear();
            if (languages != null)
                foreach (var l in languages)
                    if (!string.IsNullOrEmpty(l.Code))
                        s_Known[l.Code] = l;
            Source = string.IsNullOrEmpty(source) ? DefaultSource : source;
        }

        /// <summary>Right to left: what the project declares, else what the culture says.</summary>
        public static bool IsRtl(string code)
        {
            if (string.IsNullOrEmpty(code))
                return false;
            if (s_Known.TryGetValue(code, out var l))
                return l.Rtl;
            return Culture(code)?.TextInfo.IsRightToLeft ?? false;
        }

        /// <summary>The language's name in itself (shown in the language picker): declared, else the culture's, else the code.</summary>
        public static string NativeName(string code)
        {
            if (string.IsNullOrEmpty(code))
                return code;
            if (s_Known.TryGetValue(code, out var l) && !string.IsNullOrEmpty(l.NativeName))
                return l.NativeName;
            return CultureName(code) ?? code;
        }

        /// <summary>The culture's own name, first letter capitalised (« Français », « Ελληνικά »); null if unknown.</summary>
        public static string CultureName(string code)
        {
            var c = Culture(code);
            if (c == null || string.IsNullOrEmpty(c.NativeName) || c.Name.Length == 0)
                return null;
            var n = c.NativeName;
            return char.ToUpper(n[0], c) + n.Substring(1);
        }

        static CultureInfo Culture(string code)
        {
            try { return CultureInfo.GetCultureInfo(code); }
            catch (Exception) { return null; }
        }

        /// <summary>A text key: not empty, no whitespace (a sheet's section title in the key column is not one).</summary>
        public static bool IsKey(string key)
        {
            if (string.IsNullOrEmpty(key))
                return false;
            foreach (var c in key)
                if (char.IsWhiteSpace(c))
                    return false;
            return true;
        }

        /// <summary>Codes of a list written « fr, en ; ar » (comma, semicolon or space), trimmed, in order, no duplicate.</summary>
        public static List<string> ParseCodes(string list)
        {
            var codes = new List<string>();
            if (string.IsNullOrWhiteSpace(list))
                return codes;
            foreach (var part in list.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var c = part.Trim();
                if (c.Length > 0 && !codes.Contains(c))
                    codes.Add(c);
            }
            return codes;
        }

        /// <summary>
        /// Languages an XP offers: those of <paramref name="offered"/> the project has, in the project's order; all the
        /// project's when <paramref name="offered"/> is empty or names none of them.
        /// </summary>
        public static List<string> Offered(IReadOnlyList<string> project, IReadOnlyCollection<string> offered)
        {
            var result = new List<string>();
            if (project == null)
                return result;
            foreach (var code in project)
                if (offered == null || offered.Count == 0 || Contains(offered, code))
                    result.Add(code);
            if (result.Count == 0)
                result.AddRange(project);
            return result;
        }

        /// <summary>
        /// Fallback chain, without duplicates nor empty codes: the current language, the XP's fallbacks in order, the
        /// language the XP is written in, the project's source. The key comes after (never an empty text).
        /// </summary>
        public static List<string> Chain(string current, IEnumerable<string> fallbacks, string authored, string source)
        {
            var chain = new List<string>();
            void Add(string c)
            {
                if (!string.IsNullOrEmpty(c) && !chain.Contains(c))
                    chain.Add(c);
            }
            Add(current);
            if (fallbacks != null)
                foreach (var f in fallbacks)
                    Add(f);
            Add(authored);
            Add(source);
            return chain;
        }

        /// <summary>
        /// Language to start in. Forced: the default, else the authored language. System: the device's language, then as
        /// Choice. Choice: the player's saved choice, the default, the device's language, the authored language. Each
        /// only if offered; last resort the first offered language (the source if none).
        /// </summary>
        public static string StartLanguage(LanguageMode mode, string saved, string defaultLanguage, string system,
            string authored, IReadOnlyList<string> offered)
        {
            string Ok(string c) => !string.IsNullOrEmpty(c) && offered != null && Contains(offered, c) ? c : null;
            var first = offered != null && offered.Count > 0 ? offered[0] : Source;
            return mode switch
            {
                LanguageMode.Forced => Ok(defaultLanguage) ?? Ok(authored) ?? first,
                LanguageMode.System => Ok(system) ?? Ok(saved) ?? Ok(defaultLanguage) ?? Ok(authored) ?? first,
                _ => Ok(saved) ?? Ok(defaultLanguage) ?? Ok(system) ?? Ok(authored) ?? first,
            };
        }

        /// <summary>The stored code when it is available, else the source.</summary>
        public static string Resolve(string stored, IReadOnlyList<string> available) =>
            StartLanguage(LanguageMode.Choice, stored, null, null, null, available);

        /// <summary>First non-empty text of <paramref name="texts"/>, else the key itself (never empty).</summary>
        public static string Pick(IEnumerable<string> texts, string key)
        {
            if (texts != null)
                foreach (var t in texts)
                    if (!string.IsNullOrEmpty(t))
                        return t;
            return key;
        }

        /// <summary>The translation, else the fallback text, else the key itself (never empty).</summary>
        public static string Pick(string value, string fallback, string key) =>
            !string.IsNullOrEmpty(value) ? value : !string.IsNullOrEmpty(fallback) ? fallback : key;

        /// <summary>Replaces each {name} found in <paramref name="args"/>; unknown holes stay as they are.</summary>
        public static string Fill(string pattern, IReadOnlyDictionary<string, object> args)
        {
            if (string.IsNullOrEmpty(pattern) || args == null || args.Count == 0)
                return pattern;
            return k_Hole.Replace(pattern, m => args.TryGetValue(m.Groups[1].Value, out var v) ? v?.ToString() ?? "" : m.Value);
        }

        static bool Contains(IEnumerable<string> list, string code)
        {
            foreach (var c in list)
                if (c == code)
                    return true;
            return false;
        }
    }

    /// <summary>How an XP picks its language at start.</summary>
    public enum LanguageMode
    {
        /// <summary>The player chooses (kept on the device); first launch: the XP's default language.</summary>
        Choice,
        /// <summary>Always the XP's default language; no language picker.</summary>
        Forced,
        /// <summary>The device's language when the XP offers it, else as Choice.</summary>
        System,
    }
}
