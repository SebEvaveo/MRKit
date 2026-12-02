using System;
using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// Étape « permissions » : demande l'accès à la pièce scannée. Oui ou non, l'étape finit sans clic (refus = plateau
    /// devant le joueur, décidé par l'étape « table ») ; dialogue jamais répondu : sorties <c>retry</c> (redemande) et
    /// <c>skip</c> (continue sans scan). Une réponse arrivée après la fin de l'étape est ignorée.
    /// </summary>
    public sealed class PermissionStep : IStartupStep
    {
        public const string StepId = "permissions";
        public const string ExitRetry = "retry";
        public const string ExitSkip = "skip";

        readonly TableStartup m_State;
        readonly Action<Action<bool>> m_Request;
        readonly Func<string, string> m_Text;
        StepHandle m_Handle;
        bool m_Running;

        public PermissionStep(TableStartup state, Action<Action<bool>> request, Func<string, string> text = null)
        {
            m_State = state ?? throw new ArgumentNullException(nameof(state));
            m_Request = request ?? throw new ArgumentNullException(nameof(request));
            m_Text = text ?? (key => key);
        }

        public string Id => StepId;

        public StartupPhase Phase => StartupPhase.Permissions;

        /// <summary>Libellés lus à chaque accès : la table de traduction peut arriver après la construction.</summary>
        public IReadOnlyList<StepExit> Exits => new[]
        {
            new StepExit(ExitRetry, m_Text("anchor.retry")),
            new StepExit(ExitSkip, m_Text("kit.exit.skip")),
        };

        public void Begin(StepHandle handle)
        {
            m_Handle = handle;
            m_Running = true;
            m_Handle.Status(m_Text("kit.welcome.permission"));
            Ask();
        }

        public void Tick(float dt) { }

        public void TakeExit(string exitId)
        {
            if (!m_Running)
                return;
            switch (exitId)
            {
                case ExitRetry:
                    m_Handle.Status(m_Text("kit.welcome.permission"));
                    Ask();
                    break;
                case ExitSkip:
                    Finish(false);
                    break;
            }
        }

        void Ask() => m_Request(Finish);

        void Finish(bool granted)
        {
            if (!m_Running)
                return;
            m_Running = false;
            m_State.SceneGranted = granted;
            m_Handle.Done();
        }
    }
}
