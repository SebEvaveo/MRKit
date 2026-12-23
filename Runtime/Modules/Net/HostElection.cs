using System;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Net
{
    public enum NetAction { None, StartHost, StartParticipant, Stop }

    /// <summary>
    /// Host takeover (from <c>SyncElection</c>). The role is chosen in the menu, so there is no election at start.
    /// A participant that no longer hears the host for <c>hostLostSeconds</c> searches; after a delay drawn
    /// between min and max it becomes the host (keeping its <see cref="SharedState"/>), unless a host is heard first.
    /// The random draw keeps two orphaned participants from both taking over; if two hosts still hear each other
    /// (old host back, overlapping takeovers), the lower token gives way (<see cref="RivalHostHeard"/>), as in LanLink.
    /// </summary>
    public sealed class HostElection
    {
        readonly Random m_Random;
        float m_Elapsed;
        float m_Deadline;

        public HostElection(float hostLostSeconds, float minTakeover, float maxTakeover, int seed, long token = 0)
        {
            Token = NetToken.OrNew(token);
            HostLostSeconds = hostLostSeconds;
            MinTakeover = minTakeover;
            MaxTakeover = Math.Max(minTakeover, maxTakeover);
            m_Random = new Random(seed);
        }

        public float HostLostSeconds { get; }
        public float MinTakeover { get; }
        public float MaxTakeover { get; }

        public long Token { get; private set; }

        /// <summary>The token this headset hosts with from now on (a new one at each term, see <see cref="NetToken"/>).</summary>
        public void Retoken(long token) => Token = NetToken.OrNew(token);

        /// <summary>The link judged another host of the party stronger (<see cref="PartyInfo.Beats"/>): give way to it.</summary>
        public NetAction Yield()
        {
            if (Role != NetRole.Host)
                return NetAction.None;
            Role = NetRole.Participant;
            return NetAction.StartParticipant;
        }

        /// <summary>The headset that leads is back and has caught up with the host that replaced it: it hosts again.</summary>
        public NetAction Reclaim()
        {
            if (Role == NetRole.Host || Role == NetRole.Solo)
                return NetAction.None;
            Role = NetRole.Host;
            return NetAction.StartHost;
        }

        public NetRole Role { get; private set; } = NetRole.Solo;

        /// <summary>Host side: another host was heard (feed it from <see cref="HostSession.RivalHostHeard"/>). The lower
        /// token steps down to participant and keeps its SharedState (the winner's snapshot then overwrites it). An exact
        /// tie does not step down (cannot happen with <see cref="NetToken"/>: 0 is replaced by a random non-zero token).</summary>
        public NetAction RivalHostHeard(long rivalToken)
        {
            if (Role != NetRole.Host || rivalToken <= Token)
                return NetAction.None;
            Role = NetRole.Participant;
            return NetAction.StartParticipant;
        }

        public NetAction Begin(NetRole chosen)
        {
            switch (chosen)
            {
                case NetRole.Host:
                    Role = NetRole.Host;
                    return NetAction.StartHost;
                case NetRole.Participant:
                    Role = NetRole.Participant;
                    return NetAction.StartParticipant;
                case NetRole.Searching:
                    Search();
                    return NetAction.StartParticipant;
                default:
                    Role = NetRole.Solo;
                    return NetAction.Stop;
            }
        }

        /// <param name="hostHeard">Searching: a host line has just arrived.</param>
        /// <param name="secondsSinceHost">Participant: time since the host was last heard.</param>
        public NetAction Tick(float dt, bool hostHeard, float secondsSinceHost)
        {
            switch (Role)
            {
                case NetRole.Participant:
                    if (secondsSinceHost > HostLostSeconds)
                        Search();
                    return NetAction.None;

                case NetRole.Searching:
                    if (hostHeard)
                    {
                        Role = NetRole.Participant;
                        return NetAction.None;
                    }
                    m_Elapsed += dt;
                    if (m_Elapsed < m_Deadline)
                        return NetAction.None;
                    Role = NetRole.Host;
                    return NetAction.StartHost;

                default:
                    return NetAction.None;
            }
        }

        void Search()
        {
            Role = NetRole.Searching;
            m_Elapsed = 0f;
            m_Deadline = MinTakeover + (float)m_Random.NextDouble() * (MaxTakeover - MinTakeover);
        }
    }
}
