using System;
using System.Collections.Generic;
using System.Linq;

namespace Evaveo.MRKit.Localization.Editor
{
    /// <summary>
    /// Pure rules between a table and its Google Sheet. A push sends only the cells changed in Unity since the last
    /// pull (the base); a cell also changed in the Sheet since then is a conflict and is never sent — the partners'
    /// translations are never overwritten silently.
    /// </summary>
    public static class SheetMerge
    {
        /// <summary>Cells (key, language code) → text.</summary>
        public sealed class Snapshot : Dictionary<(string key, string code), string>
        {
            public string Of(string key, string code) => TryGetValue((key, code), out var v) ? v ?? "" : "";
        }

        public sealed class Conflict
        {
            public string Key, Code, Base, Local, Remote;
        }

        public sealed class Result
        {
            public readonly Dictionary<(string key, string code), string> ToPush = new();
            public readonly List<Conflict> Conflicts = new();
        }

        public sealed class Columns
        {
            public int KeyColumn = -1;
            public readonly Dictionary<string, int> Languages = new();
            /// <summary>Header cells that are neither « key » nor a project language.</summary>
            public readonly List<string> Ignored = new();
            /// <summary>Project languages with no column in the Sheet.</summary>
            public readonly List<string> Absent = new();
        }

        public static Result Push(Snapshot @base, Snapshot local, Snapshot remote)
        {
            var result = new Result();
            foreach (var cell in local.Keys)
            {
                var b = @base.Of(cell.key, cell.code);
                var l = local.Of(cell.key, cell.code);
                var r = remote.Of(cell.key, cell.code);
                if (l == b || l == r)
                    continue;
                if (r != b)
                    result.Conflicts.Add(new Conflict { Key = cell.key, Code = cell.code, Base = b, Local = l, Remote = r });
                else
                    result.ToPush[cell] = l;
            }
            return result;
        }

        /// <summary>
        /// A header cell as the module reads it: « key » for Key / Clé / Cle, else its first word in lower case
        /// without a note in brackets (« EN (source) » → « en »).
        /// </summary>
        public static string Normalize(string header)
        {
            var h = (header ?? "").Trim();
            var cut = h.IndexOfAny(new[] { ' ', '(' });
            if (cut > 0)
                h = h.Substring(0, cut);
            h = h.ToLowerInvariant();
            return h is "key" or "clé" or "cle" or "clef" ? "key" : h;
        }

        /// <summary>Reads the Sheet's header row: where « key » and each project language are.</summary>
        public static Columns ReadColumns(IReadOnlyList<string> header, IEnumerable<string> codes)
        {
            var known = codes.ToList();
            var c = new Columns();
            for (var i = 0; i < header.Count; i++)
            {
                var h = header[i]?.Trim() ?? "";
                if (h.Length == 0)
                    continue;
                var n = Normalize(h);
                if (n == "key")
                {
                    if (c.KeyColumn < 0)
                        c.KeyColumn = i;
                }
                else if (known.Contains(n) && !c.Languages.ContainsKey(n))
                    c.Languages[n] = i;
                else
                    c.Ignored.Add(h);
            }
            c.Absent.AddRange(known.Where(k => !c.Languages.ContainsKey(k)));
            return c;
        }
    }
}
