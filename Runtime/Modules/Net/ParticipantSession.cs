using System;

namespace Evaveo.MRKit.Net
{
    /// <summary>
    /// Participant side of the shared state: mirrors what the host publishes and sends requests the host may refuse.
    /// Never writes its own state directly: everyone sees the same thing.
    /// </summary>
    public sealed class ParticipantSession
    {
        readonly IPeerLink m_Link;
        Func<int, string, bool> m_Extra;
        bool m_HasHost;
        int m_AcceptedSeq;

        public ParticipantSession(IPeerLink link)
        {
            m_Link = link ?? throw new ArgumentNullException(nameof(link));
        }

        public SharedState State { get; } = new SharedState();

        /// <summary>Time since any line from the host arrived (feeds <see cref="HostElection.Tick"/>).</summary>
        public float SecondsSinceHost { get; private set; }

        /// <summary>Token of the host whose last snapshot was accepted (see <see cref="HostSession.Token"/>).</summary>
        public long HostToken { get; private set; }

        public event Action<string, string> Changed;

        readonly HostClockEstimate m_HostClock = new HostClockEstimate();

        /// <summary>This headset's clock (ms). Replaceable for tests.</summary>
        public Func<long> Clock { get; set; } = SharedClock.LocalMs;

        /// <summary>A snapshot end carrying the host's clock was heard from the current host.</summary>
        public bool HasHostClock => m_HostClock.HasSample;

        /// <summary>The host's clock as estimated here (ms): our clock plus the measured offset, within the network
        /// latency. Our own clock until the host's was heard.</summary>
        public long HostNow => Clock() + m_HostClock.Offset;

        void SampleHostClock(long hostMs)
        {
            if (hostMs == 0)
                return;
            var now = Clock();
            m_HostClock.Add(hostMs - now, now);
        }

        /// <summary>Raised when a snapshot end from a new host token is accepted (first host, takeover, two-host
        /// window). Values received from that host before this event were applied under the previous token.</summary>
        public event Action<long> HostChanged;

        /// <summary>Lines from the host that are not shared state go to this handler. To add a handler without losing
        /// the current one, chain on <see cref="ExtraHandler"/>.</summary>
        public void RouteExtra(Func<int, string, bool> handler) => m_Extra = handler;

        /// <summary>The handler set by <see cref="RouteExtra"/>, null if none.</summary>
        public Func<int, string, bool> ExtraHandler => m_Extra;

        public void Request(string key, string value) => m_Link.Send(SharedStateProtocol.EncodeRequest(key, value));

        /// <summary>Sends a raw line to the host (it reaches the host's <c>RouteExtra</c>): for protocols that are not shared state, e.g. table acks.</summary>
        public void SendLine(string line) => m_Link.Send(line);

        /// <summary>True when at least one line from the host arrived during the last <see cref="Tick"/>.</summary>
        public bool HeardThisTick { get; private set; }

        public void Tick(float dt)
        {
            SecondsSinceHost += dt;
            HeardThisTick = false;
            while (m_Link.TryReceive(out var peer, out var line))
            {
                SecondsSinceHost = 0f;
                HeardThisTick = true;
                if (SharedStateProtocol.TryDecodeSet(line, out var seq, out var key, out var value))
                {
                    // Older than the last snapshot accepted from the current host: stale, ignored.
                    if (m_HasHost && seq < m_AcceptedSeq)
                        continue;
                    if (seq > State.Sequence)
                        State.Sequence = seq;
                    if (State.Apply(key, value))
                        Changed?.Invoke(key, value);
                }
                else if (SharedStateProtocol.TryDecodeSnapshotEnd(line, out seq, out var token, out var hostMs))
                {
                    var newHost = !m_HasHost || token != HostToken;
                    if (newHost)
                    {
                        // New host (takeover): its numbering starts over. Its S lines sent before this E may have
                        // been dropped as stale; from now on they are accepted and its next snapshot heals the state.
                        m_HasHost = true;
                        HostToken = token;
                        m_HostClock.Reset();
                    }
                    else if (seq < m_AcceptedSeq)
                    {
                        SampleHostClock(hostMs);   // A late line still tells the host's clock (at most its true value).
                        continue;
                    }
                    SampleHostClock(hostMs);
                    m_AcceptedSeq = seq;
                    State.Sequence = seq;
                    if (newHost)
                        HostChanged?.Invoke(token);
                }
                else
                {
                    m_Extra?.Invoke(peer, line);
                }
            }
        }
    }
}
