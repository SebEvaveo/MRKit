using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;

namespace Evaveo.MRKit.Localization.Editor
{
    /// <summary>Reads and writes the String Table Collections for the Langues tab: rows, cells, snapshots.</summary>
    public static class LocTables
    {
        /// <summary>The project's languages (<see cref="LocLanguages.Codes"/>): source first.</summary>
        public static IReadOnlyList<string> Codes => LocLanguages.Codes;

        /// <summary>The table of an XP: same name as its id, in Assets/XPs/&lt;Id&gt;/Dev/Localization.</summary>
        public static StringTableCollection XpTable(string xpId) =>
            string.IsNullOrEmpty(xpId) ? null : LocalizationEditorSettings.GetStringTableCollection(xpId);

        /// <summary>The XP's table and its companions named « &lt;Id&gt; Something » (e.g. « BuildYourPlate Aliments »).</summary>
        public static List<StringTableCollection> XpTables(string xpId) =>
            string.IsNullOrEmpty(xpId) ? new List<StringTableCollection>() :
            LocalizationEditorSettings.GetStringTableCollections()
                .Where(c => c.TableCollectionName == xpId || c.TableCollectionName.StartsWith(xpId + " "))
                .OrderBy(c => c.TableCollectionName == xpId ? 0 : 1).ThenBy(c => c.TableCollectionName).ToList();

        public static string XpTableDir(string xpId) => $"{Evaveo.MRKit.Editor.StudioSettings.instance.XpRoot}/{xpId}/Dev/Localization";

        public static StringTableCollection CreateXpTable(string xpId) => KitLocSetup.EnsureTable(xpId, XpTableDir(xpId));

        public static StringTableCollection KitTable => LocalizationEditorSettings.GetStringTableCollection(KitLoc.KitTable);

        public static IEnumerable<LocGrid.Row> Rows(StringTableCollection collection, bool shared)
        {
            if (collection == null)
                yield break;
            var codes = Codes;
            foreach (var entry in collection.SharedData.Entries)
            {
                var values = new Dictionary<string, string>();
                foreach (var code in codes)
                    values[code] = Table(collection, code)?.GetEntry(entry.Id)?.Value;
                yield return new LocGrid.Row(entry.Key, collection.TableCollectionName, shared, values);
            }
        }

        public static string Get(StringTableCollection collection, string key, string code) =>
            Table(collection, code)?.GetEntry(key)?.Value;

        /// <summary>Writes one cell (adds the key if needed), marked dirty.</summary>
        public static void SetCell(StringTableCollection collection, string key, string code, string value)
        {
            if (!collection.SharedData.Contains(key))
            {
                collection.SharedData.AddKey(key);
                EditorUtility.SetDirty(collection.SharedData);
            }
            var table = Table(collection, code);
            if (table == null)
                return;
            table.AddEntry(key, value ?? "");
            EditorUtility.SetDirty(table);
        }

        /// <summary>Adds an empty key to the table; returns "OK …" / "ERREUR …" (empty or already there).</summary>
        public static string AddKey(StringTableCollection collection, string key)
        {
            key = (key ?? "").Trim();
            if (key.Length == 0)
                return "ERREUR taper la clé à ajouter (ex. « exp.titre »).";
            if (collection.SharedData.Contains(key))
                return $"ERREUR la clé « {key} » existe déjà dans {collection.TableCollectionName}.";
            collection.SharedData.AddKey(key);
            EditorUtility.SetDirty(collection.SharedData);
            return $"OK clé « {key} » ajoutée à {collection.TableCollectionName} : la remplir dans la grille (sélectionnée).";
        }

        /// <summary>Every non-empty cell of the table.</summary>
        public static SheetMerge.Snapshot Snapshot(StringTableCollection collection)
        {
            var s = new SheetMerge.Snapshot();
            foreach (var row in Rows(collection, false))
                foreach (var (code, value) in row.Values)
                    if (!string.IsNullOrEmpty(value))
                        s[(row.Key, code)] = value;
            return s;
        }

        static StringTable Table(StringTableCollection collection, string code) =>
            collection.GetTable(new LocaleIdentifier(code)) as StringTable;
    }
}
