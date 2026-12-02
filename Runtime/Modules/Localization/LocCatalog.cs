using System.Collections.Generic;

namespace Evaveo.MRKit.Localization
{
    /// <summary>The loaded texts, per language and table: lookup with English fallback, then the key.</summary>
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
            return LocRules.Pick(value, english, key);
        }

        /// <summary>The key exists in the English (source) table.</summary>
        public bool Contains(string table, string key) =>
            m_Tables.TryGetValue((LocRules.Source, table), out var en) && en.ContainsKey(key);
    }
}
