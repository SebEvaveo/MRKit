using System;
using System.Collections.Generic;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>
    /// Une étape du démarrage d'une expérience, apportée par un module. Elle déclare ses sorties ; l'XP choisit
    /// lesquelles sont autorisées (ExitPolicy).
    /// </summary>
    public interface IStartupStep
    {
        string Id { get; }

        StartupPhase Phase { get; }

        IReadOnlyList<StepExit> Exits { get; }

        void Begin(StepHandle handle);

        void Tick(float dt);

        void TakeExit(string exitId);
    }

    /// <summary>Ce qu'une étape peut dire au pipeline qui l'exécute.</summary>
    public sealed class StepHandle
    {
        readonly Action<string> m_Status;
        readonly Action m_Done;
        readonly Action<string> m_Fail;

        internal StepHandle(Action<string> status, Action done, Action<string> fail)
        {
            m_Status = status;
            m_Done = done;
            m_Fail = fail;
        }

        public void Status(string text) => m_Status(text);

        public void Done() => m_Done();

        public void Fail(string reason) => m_Fail(reason);
    }
}
