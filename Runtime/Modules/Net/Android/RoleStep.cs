using System;
using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Net
{
    /// <summary>Ce que le menu de partie demande au réseau (<see cref="PartyNet"/> ; un faux dans les tests).</summary>
    public interface IPartyNet
    {
        /// <summary>Le casque est sur un réseau.</summary>
        bool Online { get; }

        /// <summary>Le transport sait lister les parties (Wi-Fi local). Faux (Wi-Fi Aware) : un seul groupe par XP.</summary>
        bool Discovers { get; }

        IReadOnlyList<PartyInfo> Parties { get; }

        /// <summary>L'hôte de la partie rejointe a répondu.</summary>
        bool Joined { get; }

        /// <summary>Hôte : casques dans la partie, celui-ci compris.</summary>
        int Headsets { get; }

        bool Guide { get; set; }

        /// <summary>Écoute les parties ouvertes, ou arrête.</summary>
        void Browse(bool on);

        void Create(PartyTag party);
        void Join(PartyTag party);

        /// <summary>Sans liste de parties : rejoint le groupe de l'XP, ou l'ouvre s'il n'y en a pas.</summary>
        void JoinOrCreate();

        /// <summary>Le créateur commence : la balise l'annonce.</summary>
        void Launched();

        void Leave();
    }

    /// <summary>
    /// Étape « role » : le menu de partie (<see cref="IPartyMenu"/>) — jouer à plusieurs, rejoindre une partie ouverte ou
    /// jouer seul. Finie quand ce casque est vraiment relié à la partie choisie, quand le créateur commence, ou seul. Sur
    /// navigateur (<c>soloAtOnce</c>), seul tout de suite.
    /// </summary>
    public sealed class RoleStep : IStartupStep, IWaitsForUser, IPartyMenu
    {
        public const string StepId = "role";
        public const string ExitSolo = "solo";
        public const string ExitRetry = "retry";

        /// <summary>Une balise (1 s), l'écoute (1,2 s), la connexion et le premier instantané (1 s), avec de la marge.</summary>
        public const float JoinTimeoutSeconds = 8f;

        static readonly Random s_Random = new Random();

        readonly Func<string, string> m_Text;
        readonly bool m_SoloAtOnce;
        readonly IPartyNet m_Net;
        StepHandle m_Handle;
        bool m_Running;
        float m_Joining;
        PartyOffer m_Current;

        /// <param name="net">Null (tests, sans réseau) : seul <see cref="Choose"/> termine l'étape.</param>
        public RoleStep(Func<string, string> text, bool soloAtOnce, IPartyNet net = null, bool canGuide = true)
        {
            m_Text = text ?? (key => key);
            m_SoloAtOnce = soloAtOnce;
            m_Net = net;
            CanGuide = canGuide;
        }

        public string Id => StepId;

        public StartupPhase Phase => StartupPhase.Session;

        /// <summary>Le menu porte déjà « Jouer seul » et « Annuler » : pas de sorties en double après un délai.</summary>
        public bool WaitsForUser => m_Net != null;

        /// <summary>Libellés lus à chaque accès : la table de traduction peut arriver après la construction.</summary>
        public IReadOnlyList<StepExit> Exits => new[]
        {
            new StepExit(ExitSolo, m_Text("kit.exit.solo")),
            new StepExit(ExitRetry, m_Text("anchor.retry")),
        };

        public NetRole Chosen { get; private set; } = NetRole.Solo;

        public event Action<NetRole> Chose;

        // ------------------------------------------------------------------ étape

        public void Begin(StepHandle handle)
        {
            m_Handle = handle;
            m_Running = true;
            Screen = PartyScreen.Choose;
            Problem = null;
            m_Net?.Leave();   // Étape recommencée (« Retour » de la colocalisation) : la partie d'avant est quittée.
            if (m_SoloAtOnce)
            {
                Choose(NetRole.Solo);
                return;
            }
            m_Net?.Browse(true);
            m_Handle.Status(m_Text("kit.welcome.role"));
        }

        public void Tick(float dt)
        {
            if (!m_Running || Screen != PartyScreen.Joining)
                return;
            if (m_Net.Joined)
            {
                Choose(NetRole.Participant);
                return;
            }
            m_Joining += dt;
            if (m_Joining >= JoinTimeoutSeconds)
                BackToMenu("kit.party.failed");
        }

        /// <summary>Termine l'étape avec ce rôle (une fois, et seulement pendant l'étape).</summary>
        public void Choose(NetRole role)
        {
            if (!m_Running)
                return;
            m_Running = false;
            Chosen = role;
            m_Net?.Browse(false);
            Chose?.Invoke(role);
            m_Handle.Done();
        }

        public void TakeExit(string exitId)
        {
            switch (exitId)
            {
                case ExitSolo:
                    Solo();
                    break;
                case ExitRetry:
                    if (m_Running)
                        m_Handle.Status(m_Text("kit.welcome.role"));
                    break;
            }
        }

        // ------------------------------------------------------------------ menu

        public PartyScreen Screen { get; private set; } = PartyScreen.Choose;

        public bool Online => m_Net != null && m_Net.Online;

        public IReadOnlyList<PartyOffer> Parties =>
            m_Net == null || !m_Net.Online ? Array.Empty<PartyOffer>() : m_Net.Parties.Select(Offer).ToArray();

        public PartyOffer Current => Screen == PartyScreen.Lobby
            ? new PartyOffer(m_Current.Id, m_Current.Color, m_Net.Headsets, false)
            : m_Current;

        public string Problem { get; private set; }

        public bool CanGuide { get; }

        public bool Guide
        {
            get => CanGuide && m_Net != null && m_Net.Guide;
            set
            {
                if (CanGuide && m_Net != null && m_Running && Screen == PartyScreen.Lobby)
                    m_Net.Guide = value;
            }
        }

        public void Create()
        {
            if (!InMenu())
                return;
            Problem = null;
            if (!m_Net.Discovers)
            {
                m_Net.JoinOrCreate();
                Choose(NetRole.Participant);
                return;
            }
            var party = new PartyTag(NetToken.New(), FreeColor(m_Net.Parties.Select(p => p.Tag.Color)));
            m_Current = new PartyOffer(party.Id, party.Color, 1, false);
            m_Net.Browse(false);
            m_Net.Create(party);
            Screen = PartyScreen.Lobby;
        }

        public void Join(long partyId)
        {
            if (!InMenu())
                return;
            foreach (var p in m_Net.Parties)
            {
                if (p.Tag.Id != partyId)
                    continue;
                Problem = null;
                m_Current = Offer(p);
                m_Joining = 0f;
                m_Net.Browse(false);
                m_Net.Join(p.Tag);
                Screen = PartyScreen.Joining;
                return;
            }
        }

        public void Launch()
        {
            if (!m_Running || Screen != PartyScreen.Lobby)
                return;
            m_Net.Launched();
            Choose(NetRole.Host);
        }

        public void Cancel()
        {
            if (m_Running && Screen != PartyScreen.Choose)
                BackToMenu(null);
        }

        public void Solo()
        {
            if (!m_Running)
                return;
            m_Net?.Leave();
            Choose(NetRole.Solo);
        }

        bool InMenu() => m_Running && m_Net != null && m_Net.Online && Screen == PartyScreen.Choose;

        void BackToMenu(string problem)
        {
            m_Net.Leave();
            Problem = problem;
            Screen = PartyScreen.Choose;
            m_Net.Browse(true);
        }

        static PartyOffer Offer(PartyInfo p) => new PartyOffer(p.Tag.Id, p.Tag.Color, p.Headsets, p.Started);

        /// <summary>
        /// Une couleur que personne n'a prise autour. Tirée au hasard parmi les libres : deux parties créées dans la même
        /// seconde ont peu de chances de porter le même nom (elles restent séparées de toute façon, par leur identifiant).
        /// </summary>
        internal static int FreeColor(IEnumerable<int> used)
        {
            var taken = new HashSet<int>(used);
            var free = Enumerable.Range(0, PartyTexts.Colors).Where(c => !taken.Contains(c)).ToArray();
            lock (s_Random)
                return free.Length > 0 ? free[s_Random.Next(free.Length)] : s_Random.Next(PartyTexts.Colors);
        }
    }
}
