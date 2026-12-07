using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Editor;
using UnityEditor.Localization;

namespace Evaveo.MRKit.Localization.Editor
{
    /// <summary>
    /// Missing texts of an XP, per language it offers: which cells are empty, which language the fallback chain shows
    /// instead, and which keys have no text anywhere in the chain (shown as their key). Pure (<see cref="Build"/>), plus
    /// the Editor reading of an XP's sheet and tables (<see cref="Of"/>). Replaces the run-time warning per key.
    /// </summary>
    public sealed class LocReport
    {
        public sealed class Language
        {
            public string Code;
            public IReadOnlyList<string> Chain;
            /// <summary>Empty cells, each with the language shown instead (null = the key itself).</summary>
            public readonly List<(string table, string key, string shownFrom)> Missing = new();
            public int Total;
            public IEnumerable<(string table, string key)> ShownAsKey =>
                Missing.Where(m => m.shownFrom == null).Select(m => (m.table, m.key));
        }

        public readonly List<Language> Languages = new();

        /// <summary>Keys shown as their key in at least one offered language (a real hole: no text in the chain).</summary>
        public IEnumerable<(string table, string key)> ShownAsKey => Languages.SelectMany(l => l.ShownAsKey).Distinct();

        /// <summary>Report over <paramref name="rows"/> for each offered language, along the chain <paramref name="chainOf"/> gives.</summary>
        public static LocReport Build(IEnumerable<string> offered, Func<string, IReadOnlyList<string>> chainOf, IEnumerable<LocGrid.Row> rows)
        {
            var report = new LocReport();
            var list = rows.ToList();
            foreach (var code in offered)
            {
                var chain = chainOf(code);
                var lang = new Language { Code = code, Chain = chain, Total = list.Count };
                foreach (var row in list)
                {
                    if (!row.IsMissing(code))
                        continue;
                    var from = chain.FirstOrDefault(c => c != code && !row.IsMissing(c));
                    lang.Missing.Add((row.Table, row.Key, from));
                }
                report.Languages.Add(lang);
            }
            return report;
        }

        /// <summary>« fr : complet · en : 125 manquants (repli fr 125) · … » then the keys shown as their key.</summary>
        public string Describe(int maxKeys = 20)
        {
            var sb = new StringBuilder();
            foreach (var l in Languages)
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(l.Code).Append(" (").Append(string.Join(" → ", l.Chain)).Append(" → clé) : ");
                if (l.Missing.Count == 0) { sb.Append($"complet ({l.Total} clés)"); continue; }
                sb.Append($"{l.Missing.Count}/{l.Total} manquants");
                var by = l.Missing.GroupBy(m => m.shownFrom ?? "clé").Select(g => $"{g.Key} {g.Count()}");
                sb.Append(" — affichés en : ").Append(string.Join(", ", by));
            }
            var holes = ShownAsKey.ToList();
            if (holes.Count > 0)
            {
                sb.Append($"\n{holes.Count} clé(s) sans aucun texte dans la chaîne (affichées par leur clé) : ");
                sb.Append(string.Join(", ", holes.Take(maxKeys).Select(h => $"{h.table}/{h.key}")));
                if (holes.Count > maxKeys) sb.Append(", …");
            }
            return sb.ToString();
        }

        // ---------- Editor ----------

        /// <summary>The Localization settings of an XP's sheet (null if the module is absent).</summary>
        public static LocalizationConfig ConfigOf(ExperienceDefinition def) =>
            def?.Modules.OfType<LocalizationConfig>().FirstOrDefault();

        /// <summary>The XP's profile: languages offered (in the project's order) and fallback chain of each.</summary>
        public static (List<string> offered, Func<string, IReadOnlyList<string>> chainOf) ProfileOf(ExperienceDefinition def)
        {
            var config = ConfigOf(def);
            var project = LocLanguages.Codes;
            var offered = LocRules.Offered(project, config?.Languages.ToList());
            var source = LocLanguages.Source;
            IReadOnlyList<string> ChainOf(string code) =>
                LocRules.Chain(code, config?.Fallback, config?.AuthoredLanguage, source).Where(project.Contains).ToList();
            return (offered, ChainOf);
        }

        /// <summary>Report of the XP's own tables (« Id » and « Id … », plus those its sheet names).</summary>
        public static LocReport Of(ExperienceDefinition def)
        {
            var (offered, chainOf) = ProfileOf(def);
            var tables = LocTables.XpTables(def?.Id);
            var config = ConfigOf(def);
            if (config != null)
                foreach (var name in config.Tables)
                {
                    var c = LocalizationEditorSettings.GetStringTableCollection(name);
                    if (c != null && !tables.Contains(c)) tables.Add(c);
                }
            return Build(offered, chainOf, tables.SelectMany(t => LocTables.Rows(t, false)));
        }
    }

    /// <summary>Doctor : keys of the XP with no text anywhere in their fallback chain, and offered languages the project lacks.</summary>
    public sealed class LocDiagnostic : IModuleDiagnostic
    {
        public string ModuleId => LocalizationConfig.Id;

        public IEnumerable<ModuleIssue> Diagnose(ExperienceDefinition def)
        {
            var config = LocReport.ConfigOf(def);
            if (config == null)
                yield break;
            var project = LocLanguages.Codes;
            var unknown = config.Languages.Where(c => !project.Contains(c)).ToList();
            if (unknown.Count > 0)
                yield return new ModuleIssue(ModuleId, ModuleIssueKind.MissingSetting,
                    $"langue(s) proposée(s) absente(s) du projet : {string.Join(", ", unknown)} (XpLang.AddLanguage)");
            if (!string.IsNullOrEmpty(config.AuthoredLanguage) && !project.Contains(config.AuthoredLanguage))
                yield return new ModuleIssue(ModuleId, ModuleIssueKind.MissingSetting,
                    $"langue d'écriture « {config.AuthoredLanguage} » absente du projet");
            var holes = LocReport.Of(def).ShownAsKey.ToList();
            if (holes.Count > 0)
                yield return new ModuleIssue(ModuleId, ModuleIssueKind.MissingSetting,
                    $"{holes.Count} texte(s) sans aucune traduction dans la chaîne de repli (affichés par leur clé) : " +
                    string.Join(", ", holes.Take(8).Select(h => h.key)) + (holes.Count > 8 ? ", …" : "") + " — XpLang.MissingKeys");
        }
    }
}
