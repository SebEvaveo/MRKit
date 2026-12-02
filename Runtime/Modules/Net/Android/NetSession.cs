using System;
using UnityEngine;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Net
{
    /// <summary>
    /// Session réseau d'une expérience (déplacée de <c>XpBootstrap.Network</c>) : transport (Wi-Fi local ou Wi-Fi
    /// Aware), sessions hôte / participant et reprise de l'hôte (<see cref="HostElection"/>), un seul jeton pour les
    /// trois. Rien ne démarre avant <see cref="Start"/> ; en solo, rien ne démarre du tout.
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

        public void Start(NetRole role)
        {
            if (role == NetRole.Solo || m_Election != null || m_Disposed)
                return;

            // One token for the link, the host session and the election. The chosen presenter outranks any participant
            // that takes over while it is away: back on the network, it gets the room back.
            m_Token = NetToken.New(presenter: role == NetRole.Host);
            m_Link = CreateTransport();
            m_Election = new HostElection(m_Settings.HostLostSeconds, m_Settings.MinTakeover, m_Settings.MaxTakeover,
                UnityEngine.Random.Range(int.MinValue, int.MaxValue), m_Token);
            Apply(m_Election.Begin(role));
        }

        IPeerTransport CreateTransport()
        {
            var lan = m_Settings.Transport switch
            {
                XpTransport.LocalWifi => true,
                XpTransport.WifiAware => false,
                _ => Application.isEditor || LocalWifi.IsOnNetwork(out _),
            };
            if (lan)
            {
                // Without the multicast lock Android drops the host's UDP beacons before the app sees them.
                LocalWifi.HoldMulticast(true);
                m_HoldsMulticast = true;
                Debug.Log("NetSession: transport = local Wi-Fi");
                // Liveness: a paused host (headset off) is dropped by its clients and stops announcing itself, so they
                // find the new host instead of waiting on a dead socket (HostSession sends a snapshot every second).
                return new LanLink(m_XpId, token: m_Token, log: message => Debug.Log("NetSession: " + message))
                {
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
            if (Host != null && m_Link is LanLink lan && lan.RivalHostSeen)
                m_PendingRival = lan.RivalToken;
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
                Apply(m_Election.Tick(dt, Participant.HeardThisTick, Participant.SecondsSinceHost));
            }
        }

        void Apply(NetAction action)
        {
            switch (action)
            {
                case NetAction.StartHost:
                    // Takeover: the new host starts from what the participant already had.
                    BecomeHost(Participant?.State ?? new SharedState());
                    break;
                case NetAction.StartParticipant:
                    BecomeParticipant();
                    break;
            }
        }

        void BecomeHost(SharedState seed)
        {
            m_Link.Stop();
            DropSessions();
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
            m_Link.Stop();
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
