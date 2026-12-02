using System;
using System.Collections.Generic;
using System.Diagnostics;
using Evaveo.MRKit.Net;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// Plugs the table colocalisation on a Kit.Net session. The host publishes the table reference in the shared state
    /// (<see cref="Key"/>), so every heartbeat snapshot re-sends it and a late headset catches up with no special case;
    /// each participant answers with an ack line (<see cref="TableProtocol.EncodeAck"/>) the host collects in
    /// <see cref="PeerStatus"/>. The constructor chains on the session's <c>RouteExtra</c>: it consumes table lines only
    /// and forwards every other line to the handler registered before it (register the XP's handler first).
    /// On a takeover the host session is seeded with the participant's state: the reference in it is kept with its
    /// revision, and the next <see cref="Publish"/> continues from it. A participant takes a reference when
    /// (host token, revision) differs from the one it holds, so a new host restarting at r1 is not ignored.
    /// </summary>
    public sealed class TableSync
    {
        public const string Key = "table.ref";
        const long k_ResendMs = 1000;

        readonly HostSession m_Host;
        readonly ParticipantSession m_Participant;
        readonly Dictionary<int, ColocalisationResult> m_Peers = new Dictionary<int, ColocalisationResult>();
        readonly Stopwatch m_Clock = Stopwatch.StartNew();
        long m_LastAckMs = long.MinValue;
        int m_AckRevision = -1;
        ColocalisationStatus m_AckStatus = (ColocalisationStatus)(-1);

        public TableSync(HostSession host)
        {
            m_Host = host ?? throw new ArgumentNullException(nameof(host));
            var next = host.ExtraHandler;
            host.RouteExtra((peer, line) => HandleLine(peer, line) || (next != null && next(peer, line)));
            // Takeover: keep the reference this headset was colocalised on.
            if (host.State.TryGet(Key, out var value) && TableProtocol.TryDecodeReference(value, out var seeded))
                Reference = seeded;
        }

        public TableSync(ParticipantSession participant)
        {
            m_Participant = participant ?? throw new ArgumentNullException(nameof(participant));
            participant.Changed += OnChanged;
            participant.HostChanged += _ => Recheck();
            Recheck();
        }

        /// <summary>The latest reference (host: the one published; participant: the one received). Null until there is one.</summary>
        public TableReference Reference { get; private set; }

        /// <summary>Raised on a participant when a reference with a new (host token, revision) arrives.</summary>
        public event Action<TableReference> ReferenceChanged;

        /// <summary>Host: how each participant (by peer id) matched the table, as last reported.</summary>
        public IReadOnlyDictionary<int, ColocalisationResult> PeerStatus => m_Peers;

        /// <summary>Host: replaces the reference (new table reading, board moved); the revision goes up by one.</summary>
        public void Publish(TableReference reference)
        {
            if (m_Host == null)
                throw new InvalidOperationException("Only the host publishes the table reference.");
            var copy = reference.Clone();
            copy.Revision = (Reference?.Revision ?? 0) + 1;
            Reference = copy;
            m_Host.Set(Key, TableProtocol.EncodeReference(copy));
        }

        /// <summary>Participant: says how this headset matched the current reference (sent on change, else about once a second).</summary>
        public void Report(ColocalisationResult result)
        {
            if (m_Participant == null)
                throw new InvalidOperationException("Only a participant reports its colocalisation.");
            if (Reference == null)
                return;
            var now = m_Clock.ElapsedMilliseconds;
            if (result.Status == m_AckStatus && Reference.Revision == m_AckRevision && now - m_LastAckMs < k_ResendMs)
                return;
            m_AckStatus = result.Status;
            m_AckRevision = Reference.Revision;
            m_LastAckMs = now;
            m_Participant.SendLine(TableProtocol.EncodeAck(Reference.Revision, result.Status, result.Error, result.Margin));
        }

        /// <summary>Host: consumes a table ack line; false when the line is not one.</summary>
        public bool HandleLine(int peer, string line)
        {
            if (!TableProtocol.TryDecodeAck(line, out _, out var status, out var error, out var margin))
                return false;
            m_Peers[peer] = new ColocalisationResult { Status = status, Error = error, Margin = margin };
            return true;
        }

        long m_ReferenceToken;

        /// <summary>A new host was adopted: a value it sent before its first snapshot end was taken under the old
        /// token (or dropped); look again with the new one.</summary>
        void Recheck()
        {
            if (m_Participant.State.TryGet(Key, out var value))
                OnChanged(Key, value);
        }

        void OnChanged(string key, string value)
        {
            if (key != Key || !TableProtocol.TryDecodeReference(value, out var reference))
                return;
            var token = m_Participant.HostToken;
            if (Reference != null && Reference.Revision == reference.Revision && m_ReferenceToken == token)
                return;
            Reference = reference;
            m_ReferenceToken = token;
            ReferenceChanged?.Invoke(reference);
        }
    }
}
