using System;
using System.Collections.Generic;

namespace Evaveo.MRKit.Core.Modules
{
    public enum StatusLevel
    {
        Info,
        Waiting,
        Warning,
        Error,
    }

    /// <summary>
    /// Ce que la barre d'état du casque affiche : un niveau, un texte et des sorties cliquables. Lié à un
    /// <see cref="StartupPipeline"/>, il suit l'étape en cours ; un module peut aussi y écrire directement.
    /// </summary>
    public sealed class StatusModel
    {
        StartupPipeline m_Pipeline;

        public event Action Changed;

        public event Action<string> ExitChosen;

        StatusLevel m_Level = StatusLevel.Info;
        string m_Message = string.Empty;
        readonly List<string> m_Notice = new List<string>();

        /// <summary>Niveau affiché : celui du message, sinon Error si une notice persiste.</summary>
        public StatusLevel Level => HasMessage ? m_Level : m_Notice.Count > 0 ? StatusLevel.Error : m_Level;

        /// <summary>Texte affiché : la notice persistante en tête, puis le message (étape en cours ou module).</summary>
        public string Text
        {
            get
            {
                if (m_Notice.Count == 0) return m_Message;
                return HasMessage && m_Message.Length > 0 ? Notice + "\n" + m_Message : Notice;
            }
        }

        public IReadOnlyList<StepExit> Exits { get; private set; } = Array.Empty<StepExit>();

        /// <summary>La barre a quelque chose à montrer : un message ou une notice persistante.</summary>
        public bool Visible => HasMessage || m_Notice.Count > 0;

        /// <summary>Un message est montré (étape en cours, ou écrit par un module), notice exclue.</summary>
        public bool HasMessage { get; private set; }

        /// <summary>Lignes persistantes (erreurs de réglage) : survivent aux changements du pipeline et à sa fin.</summary>
        public IReadOnlyList<string> NoticeLines => m_Notice;

        public string Notice => string.Join("\n", m_Notice);

        /// <summary>Remplace la notice persistante ; lignes vides retirées, doublons ignorés.</summary>
        public void SetNotice(IEnumerable<string> lines)
        {
            m_Notice.Clear();
            if (lines != null)
                foreach (var line in lines)
                    if (!string.IsNullOrEmpty(line) && !m_Notice.Contains(line))
                        m_Notice.Add(line);
            Changed?.Invoke();
        }

        public void Show(StatusLevel level, string text, IReadOnlyList<StepExit> exits)
        {
            m_Level = level;
            m_Message = text ?? string.Empty;
            Exits = exits ?? Array.Empty<StepExit>();
            HasMessage = true;
            Changed?.Invoke();
        }

        /// <summary>Efface le message ; la notice persistante reste.</summary>
        public void Clear()
        {
            m_Message = string.Empty;
            Exits = Array.Empty<StepExit>();
            HasMessage = false;
            Changed?.Invoke();
        }

        public void Bind(StartupPipeline pipeline)
        {
            if (m_Pipeline != null) m_Pipeline.Changed -= Follow;
            m_Pipeline = pipeline;
            if (m_Pipeline == null) return;
            m_Pipeline.Changed += Follow;
        }

        public void Choose(string exitId)
        {
            ExitChosen?.Invoke(exitId);
            m_Pipeline?.ChooseExit(exitId);
        }

        void Follow()
        {
            var p = m_Pipeline;
            if (p.Finished) Clear();
            else if (p.OfferedExits.Count > 0)
                Show(p.CurrentState == StepState.Failed ? StatusLevel.Error : StatusLevel.Warning, p.StatusText, p.OfferedExits);
            else Show(StatusLevel.Waiting, p.StatusText, null);
        }
    }
}
