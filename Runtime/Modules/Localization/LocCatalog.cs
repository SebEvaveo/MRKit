using System.Collections.Generic;

namespace Evaveo.MRKit.Localization
{
    /// <summary>
    /// The loaded texts, per language and table: lookup in the language asked, then English, then any other loaded
    /// language that has the text (an XP written in one language only, e.g. Experis in French: on a headset in English or
    /// Chinese its texts were all empty, labels of points included — PICO, 2026-12-04), then the key.
    /// </summary>
    public sealed class LocCatalog
    {
        readonly Dictionary<(string lang, string table), Dictionary<string, string>> m_Tables = new();

        public void Set(string lang, string table, Dictionary<string, string> entries) => m_Tables[(lang, table)] = entries;

        public bool Has(string lang, string table) => m_Tables.ContainsKey((lang, table));

        /// <summary>The table is loaded for <paramref name="lang"/> and for the source language: texts are final.</summary>
        public bool Ready(string lang, string table) => Has(LocRules.Source, table) && Has(lang, table);

        public void Clear() => m_Tables.Clear();

        public string Lookup(string lang, string table, string key)
        {
            string value = null, english = null;
            if (m_Tables.TryGetValue((lang, table), out var t))
                t.TryGetValue(key, out value);
            if (m_Tables.TryGetValue((LocRules.Source, table), out var en))
                en.TryGetValue(key, out english);
            if (string.IsNullOrEmpty(value) && string.IsNullOrEmpty(english))
                english = Any(table, key);
            return LocRules.Pick(value, english, key);
        }

        /// <summary>First non-empty text of <paramref name="key"/> in any loaded language of <paramref name="table"/>.</summary>
        string Any(string table, string key)
        {
            foreach (var pair in m_Tables)
                if (pair.Key.table == table && pair.Value.TryGetValue(key, out var text) && !string.IsNullOrEmpty(text))
                    return text;
            return null;
        }

        /// <summary>The key has a text in at least one loaded language of the table (English first).</summary>
        public bool Contains(string table, string key) =>
            m_Tables.TryGetValue((LocRules.Source, table), out var en) && en.ContainsKey(key) || Any(table, key) != null;

        /// <summary>The table is loaded for <paramref name="lang"/> with no text at all (nothing translated there).</summary>
        public bool IsEmpty(string lang, string table) => m_Tables.TryGetValue((lang, table), out var t) && t.Count == 0;
    }
}
