using System.Collections.Generic;

namespace Evaveo.MRKit.Net.Tests
{
    /// <summary>In-memory host + N participants, linked by queues.</summary>
    public sealed class FakeLinkPair
    {
        public readonly HostEnd Host;
        readonly List<ParticipantEnd> m_Participants = new List<ParticipantEnd>();

        public FakeLinkPair() { Host = new HostEnd(this); }

        /// <summary>When false, lines from the host are dropped (host gone silent).</summary>
        public bool HostAlive = true;

        public ParticipantEnd AddParticipant()
        {
            var p = new ParticipantEnd(this, m_Participants.Count + 1);
            m_Participants.Add(p);
            Host.PeerList.Add(p.Id);
            return p;
        }

        public sealed class HostEnd : IPeerLink
        {
            readonly FakeLinkPair m_Owner;
            internal readonly List<int> PeerList = new List<int>();
            internal readonly Queue<KeyValuePair<int, string>> Inbox = new Queue<KeyValuePair<int, string>>();
            internal HostEnd(FakeLinkPair owner) { m_Owner = owner; }
            public IReadOnlyCollection<int> Peers => PeerList;
            public void Send(string line)
            {
                if (!m_Owner.HostAlive) return;
                foreach (var p in m_Owner.m_Participants) p.Inbox.Enqueue(line);
            }
            public bool TryReceive(out int peer, out string line)
            {
                if (Inbox.Count == 0) { peer = 0; line = null; return false; }
                var e = Inbox.Dequeue();
                peer = e.Key; line = e.Value;
                return true;
            }
        }

        public sealed class ParticipantEnd : IPeerLink
        {
            static readonly int[] k_Host = { 0 };
            readonly FakeLinkPair m_Owner;
            public readonly int Id;
            internal readonly Queue<string> Inbox = new Queue<string>();
            internal ParticipantEnd(FakeLinkPair owner, int id) { m_Owner = owner; Id = id; }
            public IReadOnlyCollection<int> Peers => k_Host;
            public void Send(string line) => m_Owner.Host.Inbox.Enqueue(new KeyValuePair<int, string>(Id, line));
            public bool TryReceive(out int peer, out string line)
            {
                peer = 0;
                if (Inbox.Count == 0) { line = null; return false; }
                line = Inbox.Dequeue();
                return true;
            }
        }
    }
}
