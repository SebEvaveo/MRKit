using System;
using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Editor
{
    public static partial class XpModules
    {
        /// <summary>
        /// Constats sur les modules actifs, dans l'ordre de la fiche : paquet manquant, mise à niveau des réglages,
        /// sortie à choisir, réglage manquant ; un seul <c>Ready</c> pour un module sans problème.
        /// </summary>
        public static IReadOnlyList<ModuleIssue> Diagnose(ExperienceDefinition def)
        {
            var issues = new List<ModuleIssue>();
            if (def == null) return issues;
            var steps = StartupPreview.Of(def, out var failures, out var errors);
            foreach (var config in def.Modules)
            {
                if (config == null || !config.Enabled) continue;
                var id = config.ModuleId;
                var mine = new List<ModuleIssue>();
                var d = Find(id);
                if (d != null)
                {
                    foreach (var p in MissingPackages(new[] { d }))
                        mine.Add(new ModuleIssue(id, ModuleIssueKind.MissingPackage, "Installera : " + p));
                    if (ModuleCatalog.ConfigTypeOf(d) == null)
                        mine.Add(new ModuleIssue(id, ModuleIssueKind.MissingPackage, $"type de config introuvable ({d.ConfigType})"));
                }
                if (config.Version < config.CurrentVersion)
                    mine.Add(new ModuleIssue(id, ModuleIssueKind.UpgradeAvailable, $"réglages v{config.Version} → v{config.CurrentVersion}"));
                if (failures.TryGetValue(id, out var failure))
                    mine.Add(new ModuleIssue(id, ModuleIssueKind.ExitToChoose, failure));
                foreach (var s in steps.Where(s => s.ModuleId == id))
                foreach (var e in errors.Where(e => e.Contains($"« {s.StepId} »")))
                    mine.Add(new ModuleIssue(id, ModuleIssueKind.ExitToChoose, e));
                string setting;
                try { setting = config.Validate(); }
                catch (Exception e) { setting = e.Message; }
                if (!string.IsNullOrEmpty(setting))
                    mine.Add(new ModuleIssue(id, ModuleIssueKind.MissingSetting, setting));
                issues.AddRange(mine.Count > 0 ? mine : new List<ModuleIssue> { new(id, ModuleIssueKind.Ready, "prêt") });
            }
            return issues;
        }

        /// <summary>Pire constat d'un module pour sa pastille : paquet &gt; sortie &gt; réglage &gt; mise à niveau &gt; prêt.</summary>
        internal static ModuleIssueKind Worst(IEnumerable<ModuleIssue> issues)
        {
            int Rank(ModuleIssueKind k) => k switch
            {
                ModuleIssueKind.MissingPackage => 4,
                ModuleIssueKind.ExitToChoose => 3,
                ModuleIssueKind.MissingSetting => 2,
                ModuleIssueKind.UpgradeAvailable => 1,
                _ => 0,
            };
            var worst = ModuleIssueKind.Ready;
            foreach (var i in issues ?? Enumerable.Empty<ModuleIssue>())
                if (Rank(i.Kind) > Rank(worst)) worst = i.Kind;
            return worst;
        }
    }
}
