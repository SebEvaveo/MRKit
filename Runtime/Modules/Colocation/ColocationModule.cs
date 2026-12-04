using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;
using Evaveo.MRKit.Net;
using Evaveo.MRKit.Table;
using UnityEngine;

namespace Evaveo.MRKit.Colocation
{
    /// <summary>
    /// Module « Colocation » : étape <see cref="ColocStep"/> (phase Placement, donc après « table » et « role ») et
    /// plateau partagé (<see cref="ColocationRunner"/>, posé sur <see cref="MRHost.Root"/>). Lit les services des
    /// modules Placement.Table (table scannée, placement partagé) et Net (rôle choisi, session) ; ceux-ci peuvent être
    /// installés après lui, ils ne sont lus qu'au démarrage de l'étape et du runner.
    /// </summary>
    public sealed class ColocationModule : IMRModule
    {
        public const string ModuleId = "Colocation";

        readonly ColocationConfig m_Config;

        public ColocationModule() { }

        /// <summary>Module créé depuis la fiche : réglages pris dans <paramref name="config"/>.</summary>
        public ColocationModule(ColocationConfig config) => m_Config = config;

        public string Id => ModuleId;

        public void Install(MRContext ctx, ICollection<IStartupStep> steps)
        {
            var host = ctx.Get<MRHost>();
            var color = ctx.TryGet<Evaveo.MRKit.Core.ExperienceDefinition>(out var def) ? def.Primary : UnityEngine.Color.white;
            var settings = ctx.TryGet<ColocationSettings>(out var s) ? s
                : m_Config != null ? m_Config.ToSettings(color) : new ColocationSettings { CornerColor = color };

            var runner = host.Ensure<ColocationRunner>();
            var step = new ColocStep(
                // Lus au Begin (Net et Placement.Table peuvent être installés après) ; absents = erreur, pas Solo.
                () => ctx.Get<RoleStep>().Chosen,
                () => ctx.Get<TablePlacementDriver>().OnTable,
                host.Text,
                runner.Reorient);
            runner.Bind(ctx, step, settings, host.Text);

            ctx.Register(step);
            ctx.Register<ICornerPicking>(runner);
            ctx.Register(runner);
            steps.Add(step);
        }
    }
}
