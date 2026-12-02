using System;
using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Flow
{
    /// <summary>
    /// Dernière étape du démarrage : lance le contenu de l'XP. Sans <see cref="IXpContent"/> branché, l'étape échoue
    /// avec un message visible au casque et la sortie « Relancer » (au lieu d'un simple log).
    /// </summary>
    public sealed class ContentStep : IStartupStep
    {
        static readonly IReadOnlyList<StepExit> k_Exits = new[] { new StepExit("reload", "Relancer") };

        readonly Func<IXpContent> m_Resolve;
        readonly Action<IXpContent> m_Begin;
        readonly Action m_Reload;

        public ContentStep(Func<IXpContent> resolve, Action<IXpContent> begin, Action reload)
        {
            m_Resolve = resolve ?? throw new ArgumentNullException(nameof(resolve));
            m_Begin = begin ?? throw new ArgumentNullException(nameof(begin));
            m_Reload = reload ?? throw new ArgumentNullException(nameof(reload));
        }

        public string Id => "content";

        public StartupPhase Phase => StartupPhase.Content;

        public IReadOnlyList<StepExit> Exits => k_Exits;

        public void Begin(StepHandle handle)
        {
            var content = m_Resolve();
            if (content == null)
            {
                handle.Fail("Contenu non branché : aucun IXpContent sur l'XpBootstrap");
                return;
            }
            m_Begin(content);
            handle.Done();
        }

        public void Tick(float dt) { }

        public void TakeExit(string exitId)
        {
            if (exitId == "reload") m_Reload();
        }
    }
}
