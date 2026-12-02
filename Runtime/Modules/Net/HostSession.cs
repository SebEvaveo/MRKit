using System;
using System.Collections.Generic;

namespace Evaveo.MRKit.Net
{
    /// <summary>
    /// Host side of the shared state: owns the <see cref="SharedState"/>, validates the participants' requests
    /// (request → validate → broadcast) and sends the full snapshot on every heartbeat so late joiners catch up.
    /// </summary>
    public sealed class HostSession
    {
        readonly IPeerLink m_Link;
        readonly Func<string, string, bool> m_Validate;
        Func<int, string, bool> m_Extra;
        float m_SinceBeat;

        /// <param name="token">Identifies this host on the wire (sent in <c>E|seq|token</c>). 0 = random non-zero
        /// (<see cref="NetToken"/>); pass the same token as the <see cref="HostElection"/>.</param>
        public HostSession(IPeerLink link, SharedState initial, Func<string, string, bool> validate, long token = 0)
        {
            Token = NetToken.OrNew(token);
            m_Link = link ?? throw new ArgumentNullException(nameof(link));
            State = initial ?? new SharedState();
            m_Validate = validate;
        }

        public SharedState State { get; }

        public long Token { get; }

        public float HeartbeatSeconds { get; set; } = 1f;

        /// <summary>This headset's clock (ms), sent with every snapshot so participants can follow it
        /// (<see cref="ParticipantSession.HostNow"/>). Replaceable for tests.</summary>
        public Func<long> Clock { get; set; } = SharedClock.LocalMs;

        /// <summary>The shared clock: on the host, its own.</summary>
        public long Now => Clock();

        public IEnumerable<int> Peers => m_Link.Peers;

        /// <summary>A value changed (host write or accepted request).</summary>
        public event Action<string, string> Changed;

        /// <summary>
        /// Another host's snapshot end (<c>E|seq|token</c> with a token other than ours) was heard. The line does not
        /// reach <see cref="RouteExtra"/>. The caller (bootstrap) wires it:
        /// <c>if (election.RivalHostHeard(token) == NetAction.StartParticipant) { /* become participant */ }</c>.
        /// </summary>
        public event Action<long> RivalHostHeard;

        /// <summary>Lines that are not shared state (table protocol...) go to this handler. To add a handler without
        /// losing the current one, chain on <see cref="ExtraHandler"/>.</summary>
        public void RouteExtra(Func<int, string, bool> handler) => m_Extra = handler;

        /// <summary>The handler set by <see cref="RouteExtra"/>, null if none.</summary>
        public Func<int, string, bool> ExtraHandler => m_Extra;

        /// <summary>Sends a raw line to every participant (it reaches their <c>RouteExtra</c>). Must not start with a
        /// shared-state tag (<c>S|</c>, <c>Q|</c>, <c>E|</c>).</summary>
        public void SendLine(string line) => m_Link.Send(line);

        /// <summary>Host authority: no validation.</summary>
        public void Set(string key, string value)
        {
            SharedStateProtocol.CheckKey(key);
            if (!State.Apply(key, value))
                return;
            State.Sequence++;
            m_Link.Send(SharedStateProtocol.EncodeSet(State.Sequence, key, value));
            Changed?.Invoke(key, value);
        }

        public void Tick(float dt)
        {
            while (m_Link.TryReceive(out var peer, out var line))
            {
                if (SharedStateProtocol.TryDecodeRequest(line, out var key, out var value))
                {
                    if (m_Validate == null || m_Validate(key, value))
                        Set(key, value);
                }
                else if (SharedStateProtocol.TryDecodeSnapshotEnd(line, out _, out var rival))
                {
                    if (rival != Token)
                        RivalHostHeard?.Invoke(rival);
                }
                else
                {
                    m_Extra?.Invoke(peer, line);
                }
            }

            m_SinceBeat += dt;
            if (m_SinceBeat >= HeartbeatSeconds)
            {
                m_SinceBeat = 0f;
                SendSnapshot();
            }
        }

        void SendSnapshot()
        {
            foreach (var e in State.Entries)
                m_Link.Send(SharedStateProtocol.EncodeSet(State.Sequence, e.Key, e.Value));
            m_Link.Send(SharedStateProtocol.EncodeSnapshotEnd(State.Sequence, Token, Clock()));
        }
    }
}
