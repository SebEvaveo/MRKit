using System;
using System.Collections.Generic;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using Evaveo.MRKit.Desktop;

namespace Evaveo.MRKit.Net
{

    /// <summary>
    /// Module « Net » : étape <see cref="RoleStep"/> et session réseau (<see cref="NetSession"/>, enregistrée comme
    /// <see cref="ISession"/>). La session démarre quand le rôle choisi n'est pas Solo ; elle est animée par un
    /// <see cref="NetSessionRunner"/> posé sur <see cref="MRHost.Root"/>.
    /// </summary>
    public sealed class NetModule : IMRModule
    {
        public const string ModuleId = "Net";

        readonly string m_XpId;
        readonly NetConfig m_Config;

        public NetModule(string xpId)
        {
            m_XpId = xpId;
        }

        /// <summary>
        /// Module créé depuis la fiche : délais pris dans <paramref name="config"/>, id d'XP lu dans le contexte
        /// (<see cref="ExperienceDefinition"/> enregistrée par le point d'entrée).
        /// </summary>
        public NetModule(NetConfig config)
        {
            m_Config = config;
        }

        public string Id => ModuleId;

        public void Install(MRContext ctx, ICollection<IStartupStep> steps)
        {
            var host = ctx.Get<MRHost>();
            var settings = ctx.TryGet<NetSettings>(out var s) ? s : new NetSettings();
            ctx.TryGet<SessionHooks>(out var hooks);
            var xpId = m_XpId;
            if (m_Config != null)
            {
                settings.HostLostSeconds = m_Config.HostLostSeconds;
                settings.HostSilenceSeconds = m_Config.HostSilenceSeconds;
                settings.Transport = m_Config.Transport;
                settings.MinTakeover = m_Config.MinTakeover;
                settings.MaxTakeover = m_Config.MaxTakeover;
                if (xpId == null && ctx.TryGet<ExperienceDefinition>(out var def)) xpId = def.Id;
            }

            var session = new NetSession(xpId, settings, host.Root, hooks?.Validate, hooks?.Extra);
            var step = new RoleStep(host.Text, soloAtOnce: DesktopMode.Active);
            step.Chose += role =>
            {
                if (role != NetRole.Solo)
                    session.Start(role);
            };

            ctx.Register<ISession>(session);
            ctx.Register<ISharedSession>(session.Shared);
            ctx.Register(session);
            ctx.Register(step);
            var labels = ctx.TryGet<ExperienceDefinition>(out var sheet) ? NetConfig.Of(sheet) : m_Config;
            ctx.Register<IRoleChoice>(new RoleChoice(step, labels));
            steps.Add(step);

            host.Ensure<NetSessionRunner>().Bind(session);
        }
    }

    /// <summary><see cref="IRoleChoice"/> : libellés de la fiche (module Net, même désactivé), choix par l'étape « role ».</summary>
    sealed class RoleChoice : IRoleChoice
    {
        readonly RoleStep m_Step;
        readonly NetConfig m_Config;

        public RoleChoice(RoleStep step, NetConfig config)
        {
            m_Step = step;
            m_Config = config;
        }

        // Libellé de la fiche : une clé de la table du Kit (kit.role.presenter…) est traduite, un texte reste tel quel.
        public string HostLabel => Tr(m_Config?.AdminRole.Label);
        public string ParticipantLabel => Tr(m_Config?.ParticipantRole.Label);
        static string Tr(string label) => string.IsNullOrEmpty(label) ? label : TextSources.Current.Get("Kit", label, label);
        public bool SingleRole => m_Config != null && m_Config.SingleRole;
        public void Choose(NetRole role) => m_Step.Choose(role);
    }
}
