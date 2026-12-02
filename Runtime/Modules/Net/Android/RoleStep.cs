using System;
using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Net
{
    /// <summary>
    /// Étape « role » : le joueur choisit présentateur ou participant (panneau d'accueil), ou continue seul. Sur
    /// navigateur (<c>soloAtOnce</c>), seul tout de suite. Le choix n'est pris qu'une fois, et seulement pendant l'étape.
    /// </summary>
    public sealed class RoleStep : IStartupStep
    {
        public const string StepId = "role";
        public const string ExitSolo = "solo";
        public const string ExitRetry = "retry";

        readonly Func<string, string> m_Text;
        readonly bool m_SoloAtOnce;
        StepHandle m_Handle;
        bool m_Running;

        public RoleStep(Func<string, string> text, bool soloAtOnce)
        {
            m_Text = text ?? (key => key);
            m_SoloAtOnce = soloAtOnce;
        }

        public string Id => StepId;

        public StartupPhase Phase => StartupPhase.Session;

        /// <summary>Libellés lus à chaque accès : la table de traduction peut arriver après la construction.</summary>
        public IReadOnlyList<StepExit> Exits => new[]
        {
            new StepExit(ExitSolo, m_Text("kit.exit.solo")),
            new StepExit(ExitRetry, m_Text("anchor.retry")),
        };

        public NetRole Chosen { get; private set; } = NetRole.Solo;

        public event Action<NetRole> Chose;

        public void Begin(StepHandle handle)
        {
            m_Handle = handle;
            m_Running = true;
            if (m_SoloAtOnce)
            {
                Choose(NetRole.Solo);
                return;
            }
            m_Handle.Status(m_Text("kit.welcome.role"));
        }

        public void Tick(float dt) { }

        public void Choose(NetRole role)
        {
            if (!m_Running)
                return;
            m_Running = false;
            Chosen = role;
            Chose?.Invoke(role);
            m_Handle.Done();
        }

        public void TakeExit(string exitId)
        {
            switch (exitId)
            {
                case ExitSolo:
                    Choose(NetRole.Solo);
                    break;
                case ExitRetry:
                    if (m_Running)
                        m_Handle.Status(m_Text("kit.welcome.role"));
                    break;
            }
        }
    }
}
