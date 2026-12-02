using System.IO;
using System.Linq;
using UnityEditor;

namespace Evaveo.MRKit.Localization.Editor
{
    /// <summary>
    /// Imports a sheet tab saved as tab-separated text (or copied from the browser) into a table: same header rules as
    /// the Google Sheets pull (« key » / « Clé », « EN (source) », « EL – grec »…, other columns ignored). Non-empty
    /// cells overwrite the table (the sheet is the reference); empty cells never erase a translation.
    /// For a sheet the API cannot read (an .xlsx on Drive) or without OAuth on this computer.
    /// </summary>
    public static class LocTsvImport
    {
        public static string Import(string table, string dir, string path)
        {
            if (!File.Exists(path))
                return $"ERREUR fichier introuvable : {path}";
            var lines = File.ReadAllLines(path).Where(l => l.Trim().Length > 0).ToList();
            if (lines.Count == 0)
                return "ERREUR fichier vide.";
            var cols = SheetMerge.ReadColumns(lines[0].Split('\t'), LocTables.Codes);
            if (cols.KeyColumn < 0)
                return "ERREUR pas de colonne « key » / « Clé » dans l'en-tête.";
            var collection = KitLocSetup.EnsureTable(table, dir);
            int keys = 0, cells = 0;
            foreach (var line in lines.Skip(1))
            {
                var row = line.Split('\t');
                var key = cols.KeyColumn < row.Length ? row[cols.KeyColumn].Trim() : "";
                if (!LocRules.IsKey(key))
                    continue;   // Empty, or a section title (a key has no space).
                LocTables.AddKey(collection, key);
                keys++;
                foreach (var lang in cols.Languages)
                {
                    var value = lang.Value < row.Length ? row[lang.Value].Trim() : "";
                    if (value.Length == 0)
                        continue;
                    LocTables.SetCell(collection, key, lang.Key, value);
                    cells++;
                }
            }
            AssetDatabase.SaveAssets();
            KitLoc.Reload();
            return $"OK import « {table} » : {keys} clés, {cells} cellules.";
        }
    }
}
