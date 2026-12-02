using System.Collections.Generic;
using System.Linq;

namespace Evaveo.MRKit.Localization.Editor
{
    /// <summary>The Langues tab's spreadsheet, pure: rows key × languages, what is missing, how complete each language is.</summary>
    public sealed class LocGrid
    {
        public sealed class Row
        {
            public readonly string Key;
            public readonly string Table;
            /// <summary>Row of the Kit table, shared by every XP.</summary>
            public readonly bool Shared;
            public readonly Dictionary<string, string> Values;

            public Row(string key, string table, bool shared, Dictionary<string, string> values)
            {
                Key = key;
                Table = table;
                Shared = shared;
                Values = values ?? new Dictionary<string, string>();
            }

            public string Get(string code) => Values.TryGetValue(code, out var v) ? v : null;

            public bool IsMissing(string code) => string.IsNullOrEmpty(Get(code));
        }

        public readonly IReadOnlyList<string> Codes;
        public readonly IReadOnlyList<Row> Rows;

        public LocGrid(IReadOnlyList<string> codes, IEnumerable<Row> rows)
        {
            Codes = codes;
            Rows = rows.ToList();
        }

        public int Missing(string code) => Rows.Count(r => r.IsMissing(code));

        /// <summary>Share of filled cells, 0 to 1 (1 when there is no row).</summary>
        public float Completion(string code) => Rows.Count == 0 ? 1f : 1f - (float)Missing(code) / Rows.Count;

        /// <summary>Rows missing a text in <paramref name="missingIn"/>; all rows when it is null or empty.</summary>
        public IEnumerable<Row> Filter(string missingIn) =>
            string.IsNullOrEmpty(missingIn) ? Rows : Rows.Where(r => r.IsMissing(missingIn));
    }
}
