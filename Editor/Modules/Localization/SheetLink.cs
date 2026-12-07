using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Google.Apis.Sheets.v4.Data;
using UnityEditor;
using UnityEditor.Localization;
using UnityEditor.Localization.Plugins.Google;
using UnityEditor.Localization.Plugins.Google.Columns;
using UnityEngine;

namespace Evaveo.MRKit.Localization.Editor
{
    /// <summary>
    /// A table's Google Sheet: which spreadsheet and tab (versioned, <see cref="LinksPath"/>), the OAuth client of this
    /// computer (never versioned, <see cref="CredentialsPath"/>), and Tirer / Pousser. Answers « OK … » / « ERREUR … ».
    /// The Sheet has a header row « key | en | fr | el | mt | ar ».
    /// </summary>
    public static class SheetLink
    {
        public const string LinksPath = "Packages/com.evaveo.mrkit/Runtime/Modules/Localization/LocSheets.json";
        public const string CredentialsPath = "UserSettings/GodModeSheets.json";
        const string k_BaseDir = "UserSettings/GodModeSheets";

        [Serializable]
        public sealed class Link
        {
            public string table;
            public string spreadsheetId;
            public string tab;
        }

        [Serializable]
        sealed class Links { public List<Link> links = new(); }

        [Serializable]
        public sealed class Credentials
        {
            public string clientId;
            public string clientSecret;
        }

        [Serializable]
        sealed class Cell { public string key, code, value; }

        [Serializable]
        sealed class Cells { public List<Cell> cells = new(); }

        // ---------- Settings ----------

        public static Link Get(string table)
        {
            var l = LoadLinks().links.FirstOrDefault(x => x.table == table);
            return l ?? new Link { table = table, spreadsheetId = "", tab = table };
        }

        public static void Set(Link link)
        {
            var all = LoadLinks();
            all.links.RemoveAll(x => x.table == link.table);
            all.links.Add(link);
            File.WriteAllText(LinksPath, JsonUtility.ToJson(all, true));
            AssetDatabase.ImportAsset(LinksPath);
        }

        /// <summary>Accepts a full URL (…/spreadsheets/d/&lt;id&gt;/edit) or the bare id.</summary>
        public static string ParseSpreadsheetId(string urlOrId)
        {
            if (string.IsNullOrWhiteSpace(urlOrId))
                return "";
            var s = urlOrId.Trim();
            const string marker = "/spreadsheets/d/";
            var i = s.IndexOf(marker, StringComparison.Ordinal);
            if (i < 0)
                return s;
            s = s.Substring(i + marker.Length);
            var end = s.IndexOf('/');
            return end < 0 ? s : s.Substring(0, end);
        }

        public static Credentials LoadCredentials() =>
            File.Exists(CredentialsPath) ? JsonUtility.FromJson<Credentials>(File.ReadAllText(CredentialsPath)) ?? new Credentials() : new Credentials();

        public static void SaveCredentials(Credentials c)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(CredentialsPath)!);
            File.WriteAllText(CredentialsPath, JsonUtility.ToJson(c, true));
        }

        static Links LoadLinks() =>
            File.Exists(LinksPath) ? JsonUtility.FromJson<Links>(File.ReadAllText(LinksPath)) ?? new Links() : new Links();

        // ---------- Actions ----------

        public static string Test(string table)
        {
            try
            {
                var (sheets, sheetId, err) = Open(table);
                if (err != null)
                    return err;
                var titles = sheets.GetColumnTitles(sheetId);
                var cols = SheetMerge.ReadColumns(titles.ToList(), LocTables.Codes);
                return cols.KeyColumn < 0
                    ? $"ERREUR connexion OK mais pas de colonne « key » dans l'onglet « {Get(table).tab} »."
                    : $"OK connexion : onglet « {Get(table).tab} », langues {string.Join(", ", cols.Languages.Keys)}" + Notes(cols);
            }
            catch (Exception e) { return "ERREUR " + e.Message; }
        }

        /// <summary>Sheet → table (adds keys, overwrites cells), then remembers the Sheet as the new base.</summary>
        public static string Pull(string table)
        {
            try
            {
                var collection = LocalizationEditorSettings.GetStringTableCollection(table);
                if (collection == null)
                    return $"ERREUR pas de table « {table} ».";
                var (sheets, sheetId, err) = Open(table);
                if (err != null)
                    return err;
                var titles = sheets.GetColumnTitles(sheetId).ToList();
                var cols = SheetMerge.ReadColumns(titles, LocTables.Codes);
                if (cols.KeyColumn < 0)
                    return $"ERREUR pas de colonne « key » dans l'onglet « {Get(table).tab} ».";
                var mapping = Mapping(cols);
                sheets.PullIntoStringTableCollection(sheetId, collection, mapping);
                // A section title in the key column (« Langues (sélecteur, …) ») is not a key: a key has no space.
                foreach (var e in collection.SharedData.Entries.ToList())
                    if (!LocRules.IsKey(e.Key))
                        collection.RemoveEntry(e.Key);
                var remote = ReadRemote(sheets, table, cols);
                SaveBase(table, remote);
                AssetDatabase.SaveAssets();
                KitLoc.Reload();
                return $"OK tiré : {remote.Select(c => c.Key.key).Distinct().Count()} clés depuis « {Get(table).tab} »" + Notes(cols);
            }
            catch (Exception e) { return "ERREUR " + e.Message; }
        }

        /// <summary>Sends the cells changed in Unity since the last pull; cells also changed in the Sheet are left out and listed.</summary>
        public static string Push(string table, List<SheetMerge.Conflict> conflicts)
        {
            try
            {
                var collection = LocalizationEditorSettings.GetStringTableCollection(table);
                if (collection == null)
                    return $"ERREUR pas de table « {table} ».";
                if (!File.Exists(BasePath(table)))
                    return "ERREUR tirer d'abord : sans dernier tirage, impossible de savoir ce qui a changé dans le Sheet.";
                var (sheets, sheetId, err) = Open(table);
                if (err != null)
                    return err;
                var link = Get(table);
                var titles = sheets.GetColumnTitles(sheetId).ToList();
                var cols = SheetMerge.ReadColumns(titles, LocTables.Codes);
                if (cols.KeyColumn < 0)
                    return $"ERREUR pas de colonne « key » dans l'onglet « {link.tab} ».";

                var rows = ReadRows(sheets, link);
                var remote = ToSnapshot(rows, cols);
                // A project language without a column gets one (header = its code): the Sheet follows the project.
                var newColumns = SheetMerge.AddMissing(cols, titles.Count);
                var result = SheetMerge.Push(LoadBase(table), LocTables.Snapshot(collection), remote);
                conflicts?.AddRange(result.Conflicts);

                var rowOf = new Dictionary<string, int>();
                for (var r = 1; r < rows.Count; r++)
                {
                    var k = CellAt(rows[r], cols.KeyColumn);
                    if (k.Length > 0 && !rowOf.ContainsKey(k))
                        rowOf[k] = r;
                }

                var updates = newColumns.Select(nc => new ValueRange
                {
                    Range = $"'{link.tab}'!{A1(nc.column, 0)}", Values = new List<IList<object>> { new List<object> { nc.code } },
                }).ToList();
                var appended = new List<IList<object>>();
                var skipped = 0;
                var written = new List<(string key, string code)>();
                foreach (var group in result.ToPush.GroupBy(p => p.Key.key))
                {
                    if (rowOf.TryGetValue(group.Key, out var r))
                    {
                        foreach (var pair in group)
                        {
                            if (!cols.Languages.TryGetValue(pair.Key.code, out var c)) { skipped++; continue; }
                            written.Add(pair.Key);
                            updates.Add(new ValueRange { Range = $"'{link.tab}'!{A1(c, r)}", Values = new List<IList<object>> { new List<object> { pair.Value } } });
                        }
                    }
                    else
                    {
                        var width = Math.Max(cols.KeyColumn, cols.Languages.Values.DefaultIfEmpty(0).Max()) + 1;
                        var line = Enumerable.Repeat((object)"", width).ToList();
                        line[cols.KeyColumn] = group.Key;
                        foreach (var pair in group)
                            if (cols.Languages.TryGetValue(pair.Key.code, out var c)) { line[c] = pair.Value; written.Add(pair.Key); } else skipped++;
                        appended.Add(line);
                    }
                }

                var service = sheets.SheetsService.Service;
                if (updates.Count > 0)
                {
                    var body = new BatchUpdateValuesRequest { ValueInputOption = "RAW", Data = updates };
                    service.Spreadsheets.Values.BatchUpdate(body, link.spreadsheetId).Execute();
                }
                if (appended.Count > 0)
                {
                    var req = service.Spreadsheets.Values.Append(new ValueRange { Values = appended }, link.spreadsheetId, $"'{link.tab}'!A1");
                    req.ValueInputOption = Google.Apis.Sheets.v4.SpreadsheetsResource.ValuesResource.AppendRequest.ValueInputOptionEnum.RAW;
                    req.Execute();
                }

                // The new base = what the Sheet holds now.
                foreach (var cell in written)
                    remote[cell] = result.ToPush[cell];
                SaveBase(table, remote);

                var msg = $"OK poussé : {updates.Count - newColumns.Count} cellule(s) mises à jour, {appended.Count} clé(s) ajoutée(s)";
                if (newColumns.Count > 0)
                    msg += $" ; colonne(s) ajoutée(s) : {string.Join(", ", newColumns.Select(nc => nc.code))}";
                if (result.Conflicts.Count > 0)
                    msg += $" ; {result.Conflicts.Count} conflit(s) NON poussé(s) (modifiés aussi dans le Sheet) — tirer puis corriger";
                if (skipped > 0)
                    msg += $" ; {skipped} cellule(s) sans colonne de langue dans le Sheet";
                return msg + ".";
            }
            catch (Exception e) { return "ERREUR " + e.Message; }
        }

        // ---------- Google ----------

        static (GoogleSheets sheets, int sheetId, string error) Open(string table)
        {
            var link = Get(table);
            if (string.IsNullOrEmpty(link.spreadsheetId))
                return (null, 0, $"ERREUR pas de Google Sheet pour « {table} » (section Connexion).");
            var cred = LoadCredentials();
            if (string.IsNullOrEmpty(cred.clientId) || string.IsNullOrEmpty(cred.clientSecret))
                return (null, 0, "ERREUR identifiants OAuth absents sur ce poste (section Connexion).");
            var provider = ScriptableObject.CreateInstance<SheetsServiceProvider>();
            provider.name = "GodModeSheets";
            provider.ApplicationName = "GodMode";
            provider.SetOAuthCredentials(cred.clientId, cred.clientSecret);
            var sheets = new GoogleSheets(provider) { SpreadSheetId = link.spreadsheetId };
            var tab = sheets.GetSheets().FirstOrDefault(s => s.name == link.tab);
            if (tab.name == null)
                return (null, 0, $"ERREUR onglet « {link.tab} » introuvable dans le Sheet.");
            return (sheets, tab.id, null);
        }

        /// <summary>Key and language columns as the package's puller wants them (headers « Clé », « EN (source) »… included).</summary>
        static List<SheetColumn> Mapping(SheetMerge.Columns cols)
        {
            var list = new List<SheetColumn> { new KeyColumn { ColumnIndex = cols.KeyColumn } };
            foreach (var lang in cols.Languages)
                list.Add(new LocaleColumn { LocaleIdentifier = new UnityEngine.Localization.LocaleIdentifier(lang.Key), ColumnIndex = lang.Value });
            return list;
        }

        static IList<IList<object>> ReadRows(GoogleSheets sheets, Link link) =>
            sheets.SheetsService.Service.Spreadsheets.Values.Get(link.spreadsheetId, $"'{link.tab}'").Execute().Values
            ?? new List<IList<object>>();

        static SheetMerge.Snapshot ReadRemote(GoogleSheets sheets, string table, SheetMerge.Columns cols) =>
            ToSnapshot(ReadRows(sheets, Get(table)), cols);

        static SheetMerge.Snapshot ToSnapshot(IList<IList<object>> rows, SheetMerge.Columns cols)
        {
            var s = new SheetMerge.Snapshot();
            for (var r = 1; r < rows.Count; r++)
            {
                var key = CellAt(rows[r], cols.KeyColumn);
                if (key.Length == 0)
                    continue;
                foreach (var lang in cols.Languages)
                {
                    var v = CellAt(rows[r], lang.Value);
                    if (v.Length > 0)
                        s[(key, lang.Key)] = v;
                }
            }
            return s;
        }

        static string CellAt(IList<object> row, int c) => row != null && c >= 0 && c < row.Count ? row[c]?.ToString() ?? "" : "";

        /// <summary>Column index and row index (0-based) → « C5 ».</summary>
        public static string A1(int column, int row)
        {
            var name = "";
            for (var c = column + 1; c > 0; c = (c - 1) / 26)
                name = (char)('A' + (c - 1) % 26) + name;
            return name + (row + 1);
        }

        static string Notes(SheetMerge.Columns cols)
        {
            var n = "";
            if (cols.Absent.Count > 0) n += $" ; colonnes absentes du Sheet : {string.Join(", ", cols.Absent)}";
            if (cols.Ignored.Count > 0) n += $" ; colonnes ignorées : {string.Join(", ", cols.Ignored)}";
            return n + ".";
        }

        // ---------- Base (last pull) ----------

        static string BasePath(string table) => $"{k_BaseDir}/{table}.json";

        static void SaveBase(string table, SheetMerge.Snapshot s)
        {
            Directory.CreateDirectory(k_BaseDir);
            var cells = new Cells { cells = s.Select(p => new Cell { key = p.Key.key, code = p.Key.code, value = p.Value }).ToList() };
            File.WriteAllText(BasePath(table), JsonUtility.ToJson(cells));
        }

        static SheetMerge.Snapshot LoadBase(string table)
        {
            var s = new SheetMerge.Snapshot();
            if (!File.Exists(BasePath(table)))
                return s;
            foreach (var c in JsonUtility.FromJson<Cells>(File.ReadAllText(BasePath(table)))?.cells ?? new List<Cell>())
                s[(c.key, c.code)] = c.value;
            return s;
        }
    }
}
