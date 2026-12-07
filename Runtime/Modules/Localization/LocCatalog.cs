using System.Collections.Generic;

namespace Evaveo.MRKit.Localization
{
    /// <summary>
    /// The loaded texts, per language and table. A text is looked up along a fallback chain (<see cref="LocRules.Chain"/>):
    /// the first language of the chain that has it wins, else the key. Nothing implicit: a language outside the chain is
    /// never used (before 2026-12-07 any loaded language was tried, in no fixed order).
    /// </summary>
    public sealed class LocCatalog
    {
        readonly Dictionary<(string lang, string table), Dictionary<string, string>> m_Tables = new();

        public void Set(string lang, string table, Dictionary<string, string> entries) => m_Tables[(lang, table)] = entries;

        public bool Has(string lang, string table) => m_Tables.ContainsKey((lang, table));

        /// <summary>The table is loaded for every language of the chain: its texts are final.</summary>
        public bool Ready(IReadOnlyList<string> chain, string table)
        {
            foreach (var lang in chain)
                if (!Has(lang, table))
                    return false;
            return true;
        }

        public void Clear() => m_Tables.Clear();

        /// <summary>Text of <paramref name="key"/>: first non-empty one along <paramref name="chain"/>, else the key.</summary>
        public string Lookup(IReadOnlyList<string> chain, string table, string key) =>
            Find(chain, table, key, out _) ?? key;

        /// <summary>Text along the chain and the language it came from; null (and no language) when none has it.</summary>
        public string Find(IReadOnlyList<string> chain, string table, string key, out string language)
        {
            language = null;
            if (chain == null || key == null)
                return null;
            foreach (var lang in chain)
                if (m_Tables.TryGetValue((lang, table), out var t) && t.TryGetValue(key, out var text) && !string.IsNullOrEmpty(text))
                {
                    language = lang;
                    return text;
                }
            return null;
        }
    }
}
