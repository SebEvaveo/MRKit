using System;
using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;

namespace Evaveo.MRKit.Editor
{
    /// <summary>Une étape du déroulé du démarrage, telle que le pipeline l'exécutera.</summary>
    internal readonly struct StepPreview
    {
        public StepPreview(string stepId, string moduleId, StartupPhase phase, IReadOnlyList<StepExit> exits,
            IReadOnlyList<string> allowed, bool faulty)
        {
            StepId = stepId;
            ModuleId = moduleId;
            Phase = phase;
            Exits = exits;
            Allowed = allowed;
            Faulty = faulty;
        }

        public string StepId { get; }
        public string ModuleId { get; }
        public StartupPhase Phase { get; }
        public IReadOnlyList<StepExit> Exits { get; }
        /// <summary>Sorties autorisées par la fiche (première = proposée en premier) ; vide = toutes.</summary>
        public IReadOnlyList<string> Allowed { get; }
        /// <summary>Une ligne « ERREUR » de <c>StartupPipeline.Validate</c> touche cette étape.</summary>
        public bool Faulty { get; }
    }

    /// <summary>Déroulé du démarrage d'une fiche, calculé en Editor sans scène (Install sur un contexte neuf).</summary>
    internal static class StartupPreview
    {
        /// <summary>
        /// Installe à blanc ces configs (dans l'ordre) et rend leurs étapes avec l'id du module. Les modules de table,
        /// réseau et colocation posent leurs runners sur MRHost.Root dès Install : ils reçoivent un objet caché, hors
        /// scène, détruit à la fin ; leurs logs sont coupés (ex. « no board prefab », le vrai démarrage passe le plateau).
        /// </summary>
        internal static List<(IStartupStep step, string module)> Install(ExperienceDefinition def, IEnumerable<ModuleConfig> configs,
            IDictionary<string, string> failures)
        {
            var owned = new List<(IStartupStep, string)>();
            var root = new GameObject("StartupPreview") { hideFlags = HideFlags.HideAndDontSave };
            var logs = Debug.unityLogger.logEnabled;
            Debug.unityLogger.logEnabled = false;
            try
            {
                var ctx = new MRContext();
                if (def != null) ctx.Register(def);
                ctx.Register(new MRHost { Root = root, Text = key => key });
                foreach (var config in configs)
                {
                    var steps = new List<IStartupStep>();
                    try { config.CreateModule()?.Install(ctx, steps); }
                    catch (Exception e)
                    {
                        if (failures != null) failures[config.ModuleId] = $"Install a échoué : {e.Message}";
                        continue;
                    }
                    owned.AddRange(steps.Where(s => s != null).Select(s => (s, config.ModuleId)));
                }
            }
            finally
            {
                Debug.unityLogger.logEnabled = logs;
                UnityEngine.Object.DestroyImmediate(root);
            }
            return owned;
        }

        public static IReadOnlyList<StepPreview> Of(ExperienceDefinition def) => Of(def, out _, out _);

        /// <param name="failures">Modules dont Install a levé : id → message.</param>
        /// <param name="errors">Lignes « ERREUR » de <c>StartupPipeline.Validate</c>.</param>
        public static IReadOnlyList<StepPreview> Of(ExperienceDefinition def, out IReadOnlyDictionary<string, string> failures,
            out IReadOnlyList<string> errors)
        {
            var failed = new Dictionary<string, string>();
            var owned = new List<(IStartupStep step, string module)>();
            failures = failed;
            errors = Array.Empty<string>();
            if (def == null) return Array.Empty<StepPreview>();
            owned.AddRange(Install(def, def.Modules.Where(c => c != null && c.Enabled), failed));
            var policy = ExitRule.ToPolicy(def.ExitRules);
            var ordered = owned.Select((o, i) => (o, i)).OrderBy(x => x.o.step.Phase).ThenBy(x => x.i).Select(x => x.o).ToList();
            errors = StartupPipeline.Validate(ordered.Select(o => o.step), policy);
            var list = errors;
            return ordered.Select(o => new StepPreview(o.step.Id, o.module, o.step.Phase,
                o.step.Exits ?? Array.Empty<StepExit>(), policy.AllowedFor(o.step.Id),
                list.Any(e => e.Contains($"« {o.step.Id} »")))).ToList();
        }
    }
}
