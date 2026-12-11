using System.IO;
using System.Linq;
using Evaveo.MRKit.Editor;
using Evaveo.MRKit.Json;
using UnityEditor;

namespace Evaveo.MRKit.Localization.Editor
{
    /// <summary>
    /// Import d'un paquet XP : <c>texts/&lt;langue&gt;.json</c> → table de l'XP (même nom que son id), langues du paquet
    /// sur la fiche (module Localization). Une cellule vide du paquet n'efface jamais une traduction ; une langue absente
    /// du projet est signalée (l'ajouter : onglet Langues ou <c>XpLang.AddLanguage</c>, puis réimporter).
    /// </summary>
    sealed class XpImportTexts : IXpImportHook
    {
        public int Order => 10;

        public void OnXpImported(XpImportContext ctx)
        {
            var project = LocTables.Codes.ToList();
            var langs = ctx.Languages.Where(l => File.Exists(ctx.PackagePath($"texts/{l}.json"))).ToList();
            if (langs.Count == 0) return;
            var table = LocTables.XpTable(ctx.XpId) ?? LocTables.CreateXpTable(ctx.XpId);
            int cells = 0;
            foreach (var lang in langs)
            {
                if (!project.Contains(lang))
                {
                    ctx.Log.Add($"ATTENTION langue « {lang} » absente du projet : ses textes ne sont pas importés.");
                    continue;
                }
                if (!(MiniJson.Parse(File.ReadAllText(ctx.PackagePath($"texts/{lang}.json"))) is System.Collections.Generic.Dictionary<string, object> map)) continue;
                foreach (var kv in map)
                {
                    var value = kv.Value as string;
                    if (string.IsNullOrEmpty(value))
                    {
                        if (!table.SharedData.Contains(kv.Key)) LocTables.AddKey(table, kv.Key);
                        continue;
                    }
                    if (LocTables.Get(table, kv.Key, lang) == value) continue;
                    LocTables.SetCell(table, kv.Key, lang, value);
                    cells++;
                }
            }
            AssetDatabase.SaveAssets();
            KitLoc.Reload();
            ctx.Log.Add($"Textes : table « {ctx.XpId} », {cells} cellule(s) écrite(s) ({string.Join(", ", langs.Where(project.Contains))}).");

            var def = XpCatalog.Find(ctx.XpId);
            if (def == null) return;
            var kept = langs.Where(project.Contains).ToList();
            if (kept.Count > 0) XpModules.Set(def, LocalizationConfig.Id, "m_Languages", string.Join(", ", kept));
            if (ctx.DefaultLanguage != null && project.Contains(ctx.DefaultLanguage))
                XpModules.Set(def, LocalizationConfig.Id, "m_AuthoredLanguage", ctx.DefaultLanguage);
        }
    }
}
