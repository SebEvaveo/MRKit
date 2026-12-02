using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// The sheet's settings read by the Studio tools (build, window, tabs), from its modules. <see cref="Studio"/> is
    /// null on a sheet without the Studio module (not migrated): the build refuses it (<c>BuildChecks.ModulesCheck</c>);
    /// the <c>…Read</c> forms give the default settings instead, for display.
    /// </summary>
    public static class XpSheet
    {
        static readonly BuildConfig s_DefaultBuild = new();

        /// <summary>Enabled Studio config (version, packaging, budgets), null when the sheet has none.</summary>
        public static BuildConfig Studio(this ExperienceDefinition def) => def != null ? def.GetModule<BuildConfig>() : null;

        /// <summary>Studio settings for display: the sheet's, else the defaults (never written).</summary>
        public static BuildConfig StudioRead(this ExperienceDefinition def) => def.Studio() ?? s_DefaultBuild;

        /// <summary>Pipeline de rendu imposé par un module activé de la fiche (Lighting), null sinon.</summary>
        public static UnityEngine.Rendering.RenderPipelineAsset RenderPipelineOf(this ExperienceDefinition def)
        {
            if (def == null) return null;
            foreach (var m in def.Modules)
                if (m != null && m.Enabled && m is IRenderPipelineSource source && source.RenderPipeline != null)
                    return source.RenderPipeline;
            return null;
        }

        /// <summary>« ERREUR … » when the sheet cannot be built for lack of a Studio module, else null.</summary>
        public static string MissingStudio(ExperienceDefinition def) =>
            def.Studio() == null ? $"ERREUR fiche {def.Id} sans module Studio (version, paquet) : l'ajouter à la fiche" : null;
    }
}
