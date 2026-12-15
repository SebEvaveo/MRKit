using System;
using System.Collections.Generic;
using System.Linq;

namespace Evaveo.MRKit.Core.Modules
{
    public enum StepState
    {
        Running,
        Failed,
        Done,
    }

    /// <summary>
    /// Exécute les étapes de démarrage dans l'ordre de leur phase. Une étape qui échoue, ou qui tourne depuis plus de
    /// <c>stallSeconds</c>, propose ses sorties autorisées : le démarrage n'a jamais d'impasse.
    /// </summary>
    public sealed class StartupPipeline
    {
        readonly List<IStartupStep> m_Steps;
        readonly ExitPolicy m_Policy;
        readonly float m_StallSeconds;
        IReadOnlyList<StepExit> m_Offered = Array.Empty<StepExit>();
        int m_Index = -1;
        float m_Elapsed;

        public StartupPipeline(IEnumerable<IStartupStep> steps, ExitPolicy policy, float stallSeconds)
        {
            m_Steps = (steps ?? Enumerable.Empty<IStartupStep>())
                .Select((step, order) => (step, order))
                .OrderBy(s => s.step.Phase).ThenBy(s => s.order)
                .Select(s => s.step).ToList();
            m_Policy = policy ?? new ExitPolicy();
            m_StallSeconds = stallSeconds;

            // Erreurs de module (id en double, étape sans sortie) ou de réglage de l'XP (sortie autorisée inconnue) :
            // refusées tout de suite. Une faute de frappe dans la fiche ne doit pas passer pour un réglage valide.
            var errors = Validate(m_Steps, m_Policy);
            if (errors.Count > 0)
                throw new InvalidOperationException(string.Join(Environment.NewLine, errors));
        }

        public event Action Changed;

        /// <summary>Une étape a appelé <c>Fail</c> : l'étape et le motif (pour le log, même sans barre d'état).</summary>
        public event Action<IStartupStep, string> StepFailed;

        public IStartupStep Current => m_Index >= 0 && m_Index < m_Steps.Count ? m_Steps[m_Index] : null;

        public StepState CurrentState { get; private set; } = StepState.Running;

        public string StatusText { get; private set; } = string.Empty;

        public IReadOnlyList<StepExit> OfferedExits => m_Offered;

        public bool Finished => m_Index >= m_Steps.Count;

        public void Start()
        {
            BeginAt(0);
            Raise();
        }

        public void Tick(float dt)
        {
            var step = Current;
            if (step == null) return;
            var index = m_Index;
            step.Tick(dt);
            if (index != m_Index || CurrentState != StepState.Running || m_Offered.Count > 0) return;
            // Une étape qui attend un geste de l'utilisateur (ex. poser la maquette au téléphone) n'est pas bloquée :
            // pas de sorties proposées au bout du délai.
            if (step is IWaitsForUser { WaitsForUser: true } || m_Policy.OffersNone(step.Id)) return;
            m_Elapsed += dt;
            if (m_Elapsed < m_StallSeconds) return;
            m_Offered = AllowedExits(step);
            Raise();
        }

        public void ChooseExit(string exitId)
        {
            var step = Current;
            if (step == null || m_Offered.All(e => e.Id != exitId)) return;
            m_Offered = Array.Empty<StepExit>();
            m_Elapsed = 0f;
            CurrentState = StepState.Running;
            // « back » : l'étape précédente recommence (choix du rôle avant la colocalisation…), sans recharger la scène.
            if (exitId == StepExit.Back && m_Index > 0)
            {
                step.TakeExit(exitId);
                BeginAt(m_Index - 1);
                Raise();
                return;
            }
            step.TakeExit(exitId);
            Raise();
        }

        public static IReadOnlyList<string> Validate(IEnumerable<IStartupStep> steps, ExitPolicy policy)
        {
            var list = (steps ?? Enumerable.Empty<IStartupStep>()).ToList();
            policy ??= new ExitPolicy();
            var errors = new List<string>();
            foreach (var group in list.GroupBy(s => s.Id).Where(g => g.Count() > 1))
                errors.Add($"ERREUR étape « {group.Key} » : déclarée {group.Count()} fois (deux modules donnent le même id).");
            foreach (var step in list.GroupBy(s => s.Id).Select(g => g.First()))
            {
                if (step.Exits == null || step.Exits.Count == 0)
                {
                    errors.Add($"ERREUR étape « {step.Id} » : aucune sortie déclarée.");
                    continue;
                }
                foreach (var id in policy.AllowedFor(step.Id).Where(id => step.Exits.All(e => e.Id != id)))
                    errors.Add($"ERREUR étape « {step.Id} » : sortie autorisée « {id} » non déclarée " +
                               $"(déclarées : {string.Join(", ", step.Exits.Select(e => e.Id))}).");
            }
            return errors;
        }

        void BeginAt(int index)
        {
            m_Index = index;
            m_Elapsed = 0f;
            m_Offered = Array.Empty<StepExit>();
            CurrentState = StepState.Running;
            StatusText = string.Empty;
            if (index >= m_Steps.Count) return;
            m_Steps[index].Begin(new StepHandle(
                text => OnStatus(index, text),
                () => OnDone(index),
                reason => OnFail(index, reason)));
        }

        /// <summary>Langue changée : les sorties proposées reprennent leurs libellés (relus sur l'étape).</summary>
        public void Relabel()
        {
            if (CurrentState != StepState.Failed || Current == null) return;
            m_Offered = AllowedExits(Current);
            Raise();
        }

        void OnStatus(int index, string text)
        {
            if (index != m_Index) return;
            StatusText = text ?? string.Empty;
            Raise();
        }

        void OnDone(int index)
        {
            // Un Done après un Fail est voulu : l'étape s'est rétablie seule (table enfin trouvée, correspondance
            // obtenue), les sorties proposées disparaissent. Un Done d'une étape déjà quittée est ignoré (index).
            if (index != m_Index) return;
            BeginAt(index + 1);
            Raise();
        }

        void OnFail(int index, string reason)
        {
            if (index != m_Index) return;
            CurrentState = StepState.Failed;
            StatusText = reason ?? string.Empty;
            m_Offered = AllowedExits(m_Steps[index]);
            StepFailed?.Invoke(m_Steps[index], StatusText);
            Raise();
        }

        IReadOnlyList<StepExit> AllowedExits(IStartupStep step)
        {
            if (m_Policy.OffersNone(step.Id)) return Array.Empty<StepExit>();
            var declared = step.Exits ?? Array.Empty<StepExit>();
            var allowed = m_Policy.AllowedFor(step.Id);
            var offered = allowed.SelectMany(id => declared.Where(e => e.Id == id).Take(1)).ToList();
            return offered.Count > 0 ? offered : declared.ToList();
        }

        void Raise() => Changed?.Invoke();
    }
}
