using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Evaveo.MRKit.Localization
{
    /// <summary>Pure language rules: direction, which locale to use, fallback, named holes ({food}).</summary>
    public static class LocRules
    {
        /// <summary>Source language and fallback of every table.</summary>
        public const string Source = "en";

        static readonly HashSet<string> k_Rtl = new() { "ar", "he", "fa", "ur" };
        static readonly Regex k_Hole = new(@"\{([A-Za-z_][A-Za-z0-9_]*)\}", RegexOptions.Compiled);

        static readonly Dictionary<string, string> k_Native = new()
        {
            ["en"] = "English", ["fr"] = "Français", ["el"] = "Ελληνικά", ["mt"] = "Malti", ["ar"] = "العربية",
        };

        public static bool IsRtl(string code) => code != null && k_Rtl.Contains(code);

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

        /// <summary>The language's name in itself (shown in the language picker), else the code.</summary>
        public static string NativeName(string code) => code != null && k_Native.TryGetValue(code, out var n) ? n : code;

        /// <summary>The stored code when it is available, else English.</summary>
        public static string Resolve(string stored, IReadOnlyList<string> available)
        {
            if (!string.IsNullOrEmpty(stored) && available != null)
                foreach (var code in available)
                    if (code == stored)
                        return stored;
            return Source;
        }

        /// <summary>The translation, else the English text, else the key itself (never empty).</summary>
        public static string Pick(string value, string english, string key) =>
            !string.IsNullOrEmpty(value) ? value : !string.IsNullOrEmpty(english) ? english : key;

        /// <summary>Replaces each {name} found in <paramref name="args"/>; unknown holes stay as they are.</summary>
        public static string Fill(string pattern, IReadOnlyDictionary<string, object> args)
        {
            if (string.IsNullOrEmpty(pattern) || args == null || args.Count == 0)
                return pattern;
            return k_Hole.Replace(pattern, m => args.TryGetValue(m.Groups[1].Value, out var v) ? v?.ToString() ?? "" : m.Value);
        }
    }
}
