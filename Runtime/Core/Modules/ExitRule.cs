using System;
using System.Collections.Generic;
using System.Linq;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>
    /// Réglage d'une XP : les sorties qu'elle autorise pour une étape de démarrage, la première étant proposée en
    /// premier (ex. <c>coloc : solo, retry</c>). Sérialisé dans l'Inspector.
    /// </summary>
    [Serializable]
    public sealed class ExitRule
    {
        public string StepId;
        public string[] ExitIds;

        public static ExitPolicy ToPolicy(IEnumerable<ExitRule> rules)
        {
            var policy = new ExitPolicy();
            foreach (var rule in rules ?? Enumerable.Empty<ExitRule>())
            {
                if (rule == null || string.IsNullOrEmpty(rule.StepId)) continue;
                var ids = (rule.ExitIds ?? Array.Empty<string>()).Where(id => !string.IsNullOrEmpty(id)).ToArray();
                if (ids.Length > 0) policy.Allow(rule.StepId, ids);
                else policy.AllowNone(rule.StepId);   // règle sans sortie = ne jamais rien proposer pour cette étape
            }
            return policy;
        }

        /// <summary>Une ligne « ERREUR … » par règle qui vise une étape absente ou une sortie que l'étape ne déclare pas.</summary>
        public static IReadOnlyList<string> Unknown(IEnumerable<ExitRule> rules, IEnumerable<IStartupStep> steps)
        {
            var byId = (steps ?? Enumerable.Empty<IStartupStep>()).GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.First());
            var errors = new List<string>();
            foreach (var rule in rules ?? Enumerable.Empty<ExitRule>())
            {
                if (rule == null || string.IsNullOrEmpty(rule.StepId)) continue;
                if (!byId.TryGetValue(rule.StepId, out var step))
                {
                    errors.Add($"ERREUR règle de sortie {rule.StepId} : étape absente (aucun module activé ne l'apporte).");
                    continue;
                }
                foreach (var id in rule.ExitIds ?? Array.Empty<string>())
                    if (!string.IsNullOrEmpty(id) && step.Exits.All(e => e.Id != id))
                        errors.Add($"ERREUR règle de sortie {rule.StepId}.{id} : sortie non déclarée " +
                                   $"({string.Join(", ", step.Exits.Select(e => e.Id))}).");
            }
            return errors;
        }
    }
}
