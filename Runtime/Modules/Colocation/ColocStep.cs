using System;
using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;
using Evaveo.MRKit.Net;
using Evaveo.MRKit.Table;
using Evaveo.MRKit.VR;

namespace Evaveo.MRKit.Colocation
{
    /// <summary>
    /// Étape « coloc » (phase Placement, après « table » et « role ») : le plateau partagé posé sur la table de l'hôte.
    /// Sautée en solo, sans table scannée (plateau devant) et en VR complète. Hôte : finie quand il a pincé les deux
    /// coins (ou que le cap de cette table est connu) ; un rapport de correspondance ne le fait jamais échouer.
    /// Participant : finie seulement quand la table de l'hôte est retrouvée (<c>Resolved</c>) ; introuvable ou
    /// ambiguë = échec, sorties <c>solo</c> (continuer seul, plateau non aligné), <c>retry</c> (réorienter),
    /// <c>back</c> (recharger la scène). Jamais de plateau partagé deviné : <see cref="ShowSharedBoard"/> ne suit que
    /// le dernier rapport. Porté de l'ancien flux d'accueil (AfterRole, ColocalisationReported, JoinUnaligned).
    /// </summary>
    public sealed class ColocStep : IStartupStep
    {
        public const string StepId = "coloc";
        public const string ExitRetry = "retry";
        public const string ExitSolo = "solo";
        public const string ExitBack = StepExit.Back;

        readonly Func<NetRole> m_Role;
        readonly Func<bool> m_OnScannedTable;
        readonly Func<string, string> m_Text;
        readonly Action m_Reorient;
        StepHandle m_Handle;
        bool m_Running;
        ColocalisationStatus m_Acted = ColocalisationStatus.Waiting;   // Dernier rapport traité pendant l'étape.

        public ColocStep(Func<NetRole> role, Func<bool> onScannedTable, Func<string, string> text, Action reorient)
        {
            m_Role = role ?? throw new ArgumentNullException(nameof(role));
            m_OnScannedTable = onScannedTable ?? throw new ArgumentNullException(nameof(onScannedTable));
            m_Text = text ?? (key => key);
            m_Reorient = reorient;
        }

        public string Id => StepId;

        public StartupPhase Phase => StartupPhase.Placement;

        /// <summary>Libellés lus à chaque accès : la table de traduction peut arriver après la construction.</summary>
        public IReadOnlyList<StepExit> Exits => new[]
        {
            new StepExit(ExitRetry, m_Text("anchor.retry")),
            new StepExit(ExitSolo, m_Text("kit.exit.solo")),
            new StepExit(ExitBack, m_Text("kit.exit.back")),
        };

        /// <summary>Dernier résultat de la correspondance avec la table de l'hôte (Waiting tant qu'aucun).</summary>
        public ColocalisationStatus LastStatus { get; private set; } = ColocalisationStatus.Waiting;

        /// <summary>Participant parti seul : son plateau est sur sa propre table, pas aligné sur celui des autres.</summary>
        public bool Unaligned { get; private set; }

        /// <summary>Le plateau placé d'après la référence de l'hôte peut être montré : seulement sur une correspondance.</summary>
        public bool ShowSharedBoard => LastStatus == ColocalisationStatus.Resolved;

        /// <summary>L'étape est en cours (le pipeline l'a commencée et elle n'est pas finie).</summary>
        public bool Running => m_Running;

        /// <summary><see cref="Unaligned"/> a changé.</summary>
        public event Action UnalignedChanged;

        public void Begin(StepHandle handle)
        {
            m_Handle = handle;
            m_Running = true;
            // Plateau devant (« Devant moi », « Table virtuelle », autorisation refusée) : pas de table dont pincer les
            // coins, l'étape attendait sans bouton. Elle passe ; une table trouvée plus tard demande encore les coins.
            if (m_Role() == NetRole.Solo || !m_OnScannedTable() || VrMode.Active)
            {
                Finish();
                return;
            }
            if (LastStatus == ColocalisationStatus.Resolved)
            {
                Finish();
                return;
            }
            m_Handle.Status(m_Text("anchor.look"));
        }

        public void Tick(float dt) { }

        /// <summary>Résultat de la correspondance (ou plateau posé) : reçu pendant l'étape et après.</summary>
        public void Reported(ColocalisationStatus status)
        {
            LastStatus = status;
            if (status == ColocalisationStatus.Resolved)
            {
                SetUnaligned(false);
                if (m_Running)
                    Finish();
                return;
            }
            if (!m_Running || status == m_Acted)
                return;   // Le même rapport revient à chaque lecture du scan : traité une fois.
            m_Acted = status;
            if (status == ColocalisationStatus.Waiting || m_Role() != NetRole.Participant)
            {
                m_Handle.Status(m_Text("anchor.look"));
                return;
            }
            m_Handle.Fail(m_Text("anchor.notfound"));
        }

        public void TakeExit(string exitId)
        {
            switch (exitId)
            {
                case ExitSolo:
                    if (!m_Running)
                        return;
                    SetUnaligned(true);
                    Finish();
                    break;
                case ExitRetry:
                    if (!m_Running)
                        return;
                    m_Acted = ColocalisationStatus.Waiting;   // Un nouvel échec refera proposer les sorties.
                    m_Reorient?.Invoke();
                    m_Handle.Status(m_Text("anchor.look"));
                    break;
                case ExitBack:
                    m_Running = false;   // Le pipeline recommence l'étape précédente, puis celle-ci.
                    break;
            }
        }

        void SetUnaligned(bool value)
        {
            if (Unaligned == value)
                return;
            Unaligned = value;
            UnalignedChanged?.Invoke();
        }

        void Finish()
        {
            m_Running = false;
            m_Handle.Done();
        }
    }
}
