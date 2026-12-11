using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Presenter
{
    /// <summary>
    /// Module « Presenter » : un personnage qui parle à l'utilisateur et se présente autour de la table. Sans étape de
    /// démarrage : pose <see cref="PresenterDirector"/> sur l'hôte, qui attend le plateau puis joue le script.
    /// </summary>
    public sealed class PresenterModule : IMRModule
    {
        public const string ModuleId = "Presenter";

        readonly PresenterConfig m_Config;

        public PresenterModule() { }

        public PresenterModule(PresenterConfig config) => m_Config = config;

        public string Id => ModuleId;

        public void Install(MRContext ctx, ICollection<IStartupStep> steps)
        {
            if (m_Config == null || m_Config.Validate() != null) return;
            if (!ctx.TryGet<MRHost>(out var host)) return;
            var director = host.Ensure<PresenterDirector>();
            ctx.Register(director);
            director.Begin(m_Config, ctx);
        }
    }
}
