using System;
using UnityEngine;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Net
{
    /// <summary>
    /// Session réseau d'une expérience (déplacée de <c>XpBootstrap.Network</c>) : transport (Wi-Fi local ou Wi-Fi
    /// Aware), sessions hôte / participant et reprise de l'hôte (<see cref="HostElection"/>), un seul jeton pour les
    /// trois, renouvelé à chaque reprise (<see cref="NetToken"/>). Rien ne démarre avant <see cref="Open"/>,
    /// <see cref="Join"/> ou <see cref="Start"/> ; en solo, rien ne démarre du tout.
    /// <para>
    /// Hôte parti (casque retiré) : un participant reprend, avec l'état du groupe et un mandat de plus. L'hôte qui revient
    /// entend un mandat plus récent que le sien : il rejoint, prend l'état du groupe, puis, s'il guide la séance
    /// (<see cref="Guide"/>), reprend la main à partir de là. Le groupe ne recule jamais.
    /// </para>
    /// </summary>
    public sealed class NetSession : ISession, IDisposable
    {
        readonly string m_XpId;
        readonly NetSettings m_Settings;
        readonly GameObject m_Root;
        readonly Func<string, string, bool> m_Validate;
        readonly Func<int, string, bool> m_Extra;

        long m_Token;
        IPeerTransport m_Link;
        WifiAwareLink m_Aware;
        bool m_HoldsMulticast;
        bool m_AwareStartPending;   // Wi-Fi Aware chosen before the plugin was ready: start it once it is.
        HostElection m_Election;
        long m_PendingRival;
        bool m_Disposed;
        bool m_MustJoin;     // Une partie choisie dans la liste : ne jamais en ouvrir une à sa place.
        bool m_Guide;
        bool m_Started;
        SharedState m_LastState;   // Dernier état complet de la partie : le point de départ d'une reprise.
        int m_Term;          // Dernier mandat connu de la partie (NetToken).
        float m_YieldWait;   // Vient de céder la place : temps laissé pour rejoindre l'autre hôte avant de reprendre.

        /// <summary>Une balise, l'écoute, la connexion et le premier instantané, avec de la marge.</summary>
        const float k_YieldSeconds = 8f;

        public NetSession(string xpId, NetSettings settings, GameObject root, Func<string, string, bool> validate,
            Func<int, string, bool> extra)
        {
            m_XpId = xpId;
            m_Settings = settings ?? new NetSettings();
            m_Root = root;
            m_Validate = validate;
            m_Extra = extra;
        }

        public NetRole Role => m_Election?.Role ?? NetRole.Solo;

        public XpTransport Transport => m_Settings.Transport;

        /// <summary>La partie en cours (id 0 : le groupe unique de l'XP).</summary>
        public PartyTag Party { get; private set; }

        /// <summary>Participant : l'hôte a répondu (son premier instantané est là). Hôte : vrai.</summary>
        public bool Joined { get; private set; }

        static bool Online => Application.isEditor || LocalWifi.IsOnNetwork(out _);

        /// <summary>Hôte : casques dans la partie, celui-ci compris. 1 sinon.</summary>
        public int Headsets => Host != null ? m_Link.Peers.Count + 1 : 1;

        /// <summary>Ce casque mène la séance : hôte, ou de retour, il reprend la main dès qu'il a l'état du groupe.</summary>
        public bool Guide
        {
            get => m_Guide;
            set
            {
                m_Guide = value;
                Shared.Guide = value;
            }
        }

        /// <summary>La partie a commencé (annoncé par la balise de l'hôte).</summary>
        public bool Started
        {
            get => m_Started;
            set
            {
                m_Started = value;
                if (m_Link is LanLink lan) lan.Started = value;
            }
        }

        public HostSession Host { get; private set; }

        public ParticipantSession Participant { get; private set; }

        /// <summary>
        /// La session active a changé (hôte, participant, ou aucune). Levé après <c>RouteExtra</c> : un module qui
        /// chaîne ses propres messages derrière (TableSync) se branche ici.
        /// </summary>
        public event Action SessionsSwapped;

        /// <summary>La session courante vue par le socle (<see cref="ISharedSession"/>), mise à jour à chaque échange.</summary>
        public SessionPair Shared { get; } = new SessionPair();

        void RaiseSwapped()
        {
            Shared.Swap(Host, Participant);
            SessionsSwapped?.Invoke();
        }

        /// <summary>Une clé de l'état partagé a changé (relais de <c>Changed</c> de la session active).</summary>
        public event Action<string, string> StateChanged;

        /// <summary>Ouvre une partie : ce casque en est l'hôte.</summary>
        public void Open(PartyTag party) => Begin(NetRole.Host, party, guide: false, mustJoin: false);

        /// <summary>
        /// Rejoint une partie entendue sur le réseau. Tant que son hôte n'a pas répondu (<see cref="Joined"/>), ce casque
        /// n'ouvre rien à sa place : l'appelant abandonne avec <see cref="Leave"/>.
        /// </summary>
        /// <param name="guide">Ce casque guidait cette partie (app relancée) : il reprend la main une fois l'état reçu.</param>
        public void Join(PartyTag party, bool guide) => Begin(NetRole.Participant, party, guide, mustJoin: true);

        /// <summary>Sans partie : le groupe unique de l'XP. <c>Host</c> mène la séance.</summary>
        public void Start(NetRole role) => Begin(role, default, guide: role == NetRole.Host, mustJoin: false);

        void Begin(NetRole role, PartyTag party, bool guide, bool mustJoin)
        {
            if (role == NetRole.Solo || m_Election != null || m_Disposed)
                return;
            Party = party;
            Guide = guide;
            m_MustJoin = mustJoin;
            Joined = false;
            m_Started = false;
            m_Term = 0;
            m_LastState = null;
            m_YieldWait = 0f;
            m_Election = new HostElection(m_Settings.HostLostSeconds, m_Settings.MinTakeover, m_Settings.MaxTakeover,
                UnityEngine.Random.Range(int.MinValue, int.MaxValue));
            Apply(m_Election.Begin(role));
        }

        /// <summary>Quitte la partie : plus rien ne tourne, une autre peut être ouverte ou rejointe.</summary>
        public void Leave()
        {
            if (m_Election == null)
                return;
            m_Link?.Dispose();
            m_Link = null;
            m_Election = null;
            m_PendingRival = 0;
            m_AwareStartPending = false;
            Joined = false;
            m_Started = false;
            Guide = false;
            Party = default;
            DropSessions();
            if (m_HoldsMulticast)
                LocalWifi.HoldMulticast(false);
            m_HoldsMulticast = false;
        }

        /// <summary>
        /// A fresh link for the role about to start: a LanLink carries one token for life, and what the old one had
        /// received belongs to the old role. The Wi-Fi Aware link is kept (its Java side is shared).
        /// </summary>
        void RenewTransport(long token)
        {
            m_Token = token;
            m_Election.Retoken(token);
            if (m_Link is AwarePeerLink)
            {
                m_Link.Stop();
                return;
            }
            m_Link?.Dispose();
            m_Link = CreateTransport();
        }

        IPeerTransport CreateTransport()
        {
            if (m_Settings.Transport != XpTransport.WifiAware)
            {
                // Without the multicast lock Android drops the host's UDP beacons before the app sees them.
                LocalWifi.HoldMulticast(true);
                m_HoldsMulticast = true;
                Debug.Log("NetSession: transport = local Wi-Fi");
                // Liveness: a paused host (headset off) is dropped by its clients and stops announcing itself, so they
                // find the new host instead of waiting on a dead socket (HostSession sends a snapshot every second).
                return new LanLink(m_XpId, tcpPort: m_Settings.TcpPort, token: m_Token, log: message => Debug.Log("NetSession: " + message), party: Party)
                {
                    Started = m_Started,
                    LivenessTimeoutMs = Mathf.RoundToInt(m_Settings.HostSilenceSeconds * 1000f),
                };
            }
            m_Aware = GetOrAddAware();
            Debug.Log("NetSession: transport = Wi-Fi Aware");
            return new AwarePeerLink(m_Aware);
        }

        WifiAwareLink GetOrAddAware()
        {
            var found = UnityEngine.Object.FindAnyObjectByType<WifiAwareLink>();
            return found != null ? found : m_Root.AddComponent<WifiAwareLink>();
        }

        public void Tick(float dt)
        {
            if (m_Link == null)
                return;

            if (m_AwareStartPending && m_Aware != null && m_Aware.IsInitialised)
            {
                m_AwareStartPending = false;
                if (Host != null)
                    m_Link.StartHost();
                else if (Participant != null)
                    m_Link.StartClient();
            }
            m_Link.Pump();
            Host?.Tick(dt);
            // Two hosts on the network: the weaker joins the stronger. Applied here, never from inside HostSession.Tick
            // (stopping the link there left the old session reading lines and sending one last snapshot).
            if (Host != null && m_Link is LanLink { RivalHostSeen: true })
            {
                Debug.Log("NetSession: stronger host heard, joining it");
                Apply(m_Election.Yield());
                m_YieldWait = k_YieldSeconds;
            }
            if (m_PendingRival != 0)
            {
                var rival = m_PendingRival;
                m_PendingRival = 0;
                if (Host != null)
                {
                    Debug.Log($"NetSession: stronger host heard (token {rival} > {m_Token})");
                    Apply(m_Election.RivalHostHeard(rival));
                }
            }
            if (Participant != null)
            {
                Participant.Tick(dt);
                if (Participant.HostToken != 0)
                {
                    Joined = true;
                    m_YieldWait = 0f;
                    m_Term = NetToken.Term(Participant.HostToken);
                    m_LastState = Participant.State;
                }
                m_YieldWait = Math.Max(0f, m_YieldWait - dt);
                // Back after a takeover, with the group's state just received: the one that leads hosts again from there.
                if (m_Guide && Participant.HostToken != 0)
                    Apply(m_Election.Reclaim());
                else if (m_YieldWait <= 0f && (Joined || !m_MustJoin))
                    Apply(m_Election.Tick(dt, Participant.HeardThisTick, Participant.SecondsSinceHost));
            }
        }

        void Apply(NetAction action)
        {
            switch (action)
            {
                case NetAction.StartHost:
                    // Takeover: the new host starts from what the group already had, even when the host it was
                    // joining went away before its first snapshot.
                    BecomeHost(m_LastState ?? new SharedState());
                    break;
                case NetAction.StartParticipant:
                    BecomeParticipant();
                    break;
            }
        }

        void BecomeHost(SharedState seed)
        {
            // One token for the link, the host session and the election, one term above the host it follows.
            // Off the network, this headset is the one that left: it plays on alone, one term BELOW, and gives way on return.
            var term = m_Term + (Participant == null || !Joined || Online ? 1 : -1);
            m_Term = Math.Max(m_Term, term);
            RenewTransport(NetToken.New(m_Guide, term));
            if (Participant != null && Joined)
                Started = true;   // A takeover: the game was on.
            Joined = true;
            DropSessions();
            m_LastState = seed;
            Host = new HostSession(m_Link, seed, m_Validate, m_Token);
            Host.RivalHostHeard += OnRivalHost;
            Host.Changed += OnStateChanged;
            Host.RouteExtra(m_Extra);   // Before TableSync (SessionsSwapped), which chains on it.
            m_Link.StartHost();
            m_AwareStartPending = m_Aware != null && !m_Aware.IsInitialised;
            RaiseSwapped();
            Debug.Log("NetSession: hosting");
        }

        void BecomeParticipant()
        {
            RenewTransport(NetToken.New());
            DropSessions();
            Participant = new ParticipantSession(m_Link);
            Participant.Changed += OnStateChanged;
            Participant.RouteExtra(m_Extra);   // Before TableSync (SessionsSwapped), which chains on it.
            m_Link.StartClient();
            m_AwareStartPending = m_Aware != null && !m_Aware.IsInitialised;
            RaiseSwapped();
            Debug.Log("NetSession: joining a host");
        }

        // Heard inside HostSession.Tick (Wi-Fi Aware: hosts hear each other's lines): handled after it, in Tick.
        void OnRivalHost(long token)
        {
            if (token > m_PendingRival)
                m_PendingRival = token;
        }

        void OnStateChanged(string key, string value) => StateChanged?.Invoke(key, value);

        void DropSessions()
        {
            if (Host != null)
            {
                Host.Changed -= OnStateChanged;
                Host.RivalHostHeard -= OnRivalHost;
            }
            if (Participant != null)
                Participant.Changed -= OnStateChanged;
            Host = null;
            Participant = null;
            RaiseSwapped();
        }

        public void Dispose()
        {
            if (m_Disposed)
                return;
            m_Disposed = true;
            m_Link?.Dispose();
            if (m_HoldsMulticast)
                LocalWifi.HoldMulticast(false);
        }
    }
}
