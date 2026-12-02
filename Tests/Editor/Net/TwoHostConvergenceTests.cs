using System.Collections.Generic;
using NUnit.Framework;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Net.Tests
{
    /// <summary>Two hosts hear each other (old host back, overlapping takeovers): the lower token steps down.</summary>
    public class TwoHostConvergenceTests
    {
        /// <summary>Every line reaches every other node (a LAN where all headsets hear each other).</summary>
        sealed class Bus
        {
            readonly List<Node> m_Nodes = new List<Node>();
            public Node Add() { var n = new Node(this, m_Nodes.Count + 1); m_Nodes.Add(n); return n; }

            public sealed class Node : IPeerLink
            {
                readonly Bus m_Bus;
                readonly int m_Id;
                readonly Queue<KeyValuePair<int, string>> m_Inbox = new Queue<KeyValuePair<int, string>>();
                public bool Silent;
                internal Node(Bus bus, int id) { m_Bus = bus; m_Id = id; }
                public IReadOnlyCollection<int> Peers => new int[0];
                public void Send(string line)
                {
                    if (Silent) return;
                    foreach (var n in m_Bus.m_Nodes)
                        if (n != this) n.m_Inbox.Enqueue(new KeyValuePair<int, string>(m_Id, line));
                }
                public bool TryReceive(out int peer, out string line)
                {
                    if (m_Inbox.Count == 0) { peer = 0; line = null; return false; }
                    var e = m_Inbox.Dequeue();
                    peer = e.Key; line = e.Value;
                    return true;
                }
            }
        }

        [Test]
        public void LowerTokenStepsDownAndStateConverges()
        {
            var bus = new Bus();
            var nodeA = bus.Add();
            var nodeB = bus.Add();
            var nodeP = bus.Add();

            // A is ahead in sequence numbers, so B's S lines look stale to a participant that last followed A.
            var a = new HostSession(nodeA, new SharedState(), null, 5);
            for (var i = 0; i < 5; i++) a.Set("exp.pole", "a" + i);
            var b = new HostSession(nodeB, new SharedState(), null, 9);
            b.Set("exp.pole", "b");
            var electionA = new HostElection(4f, 1f, 3f, 1, a.Token);
            electionA.Begin(NetRole.Host);
            var stepDown = false;
            a.RivalHostHeard += t => stepDown |= electionA.RivalHostHeard(t) == NetAction.StartParticipant;
            var p = new ParticipantSession(nodeP);

            a.Tick(1f);       // A's snapshot first: P follows A.
            p.Tick(0f);
            Assert.AreEqual(5, p.HostToken);
            Assert.IsTrue(p.State.TryGet("exp.pole", out var v)); Assert.AreEqual("a4", v);

            b.Tick(1f);       // B's snapshot: its S (seq 1 < 5) is dropped, its E is adopted.
            p.Tick(0f);
            Assert.AreEqual(9, p.HostToken);
            p.State.TryGet("exp.pole", out v);
            Assert.AreEqual("a4", v, "S lines before the new host's first E are dropped");

            a.Tick(0f);       // A hears B's E and gives way.
            Assert.IsTrue(stepDown);
            Assert.AreEqual(NetRole.Participant, electionA.Role);
            nodeA.Silent = true;   // Stepping down stops A's host link (LanLink.Stop).
            a = null;

            // Next snapshot heals P, and P stays on B from then on.
            var tokens = new HashSet<long>();
            var values = new HashSet<string>();
            for (var i = 0; i < 5; i++)
            {
                b.Tick(1f);
                p.Tick(0f);
                tokens.Add(p.HostToken);
                p.State.TryGet("exp.pole", out v);
                values.Add(v);
            }
            CollectionAssert.AreEquivalent(new long[] { 9 }, tokens);
            CollectionAssert.AreEquivalent(new[] { "b" }, values);
        }
    }
}
