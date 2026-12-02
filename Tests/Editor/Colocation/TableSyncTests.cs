using System.Collections.Generic;
using Evaveo.MRKit.Net;
using Evaveo.MRKit.Net.Tests;
using NUnit.Framework;

namespace Evaveo.MRKit.Table.Tests
{
    public class TableSyncTests
    {
        [Test]
        public void ReferenceReachesParticipantAndAckReturns()
        {
            var pair = new FakeLinkPair();
            var peer = pair.AddParticipant();
            var hostSession = new HostSession(pair.Host, new SharedState(), null);
            var partSession = new ParticipantSession(peer);
            var host = new TableSync(hostSession);
            var part = new TableSync(partSession);

            Assert.IsNull(part.Reference);
            host.Publish(new TableReference { LongSide = 2.0, ShortSide = 1.0 });
            hostSession.Tick(0f);
            partSession.Tick(0f);

            Assert.IsNotNull(part.Reference);
            Assert.AreEqual(1, part.Reference.Revision);
            Assert.AreEqual(2.0, part.Reference.LongSide, 1e-6);

            part.Report(new ColocalisationResult { Status = ColocalisationStatus.Resolved, Error = 0.02, Margin = 1.5 });
            hostSession.Tick(0f);

            Assert.IsTrue(host.PeerStatus.ContainsKey(1));
            Assert.AreEqual(ColocalisationStatus.Resolved, host.PeerStatus[1].Status);
        }

        [Test]
        public void RepublishBumpsRevision()
        {
            var pair = new FakeLinkPair();
            var hostSession = new HostSession(pair.Host, new SharedState(), null);
            var host = new TableSync(hostSession);
            host.Publish(new TableReference());
            host.Publish(new TableReference());
            Assert.AreEqual(2, host.Reference.Revision);
        }


        [Test]
        public void ForwardsNonTableLines()
        {
            var pair = new FakeLinkPair();
            var link = pair.AddParticipant();
            var hostSession = new HostSession(pair.Host, new SharedState(), null);
            var partSession = new ParticipantSession(link);
            var hostGot = new List<string>();
            var partGot = new List<string>();
            hostSession.RouteExtra((p, l) => { hostGot.Add(l); return true; });
            partSession.RouteExtra((p, l) => { partGot.Add(l); return true; });
            var host = new TableSync(hostSession);
            var part = new TableSync(partSession);

            // Host side: the ack is consumed, the XP line goes on.
            link.Send(TableProtocol.EncodeAck(1, ColocalisationStatus.Resolved, 0, 1));
            link.Send("V|3");
            hostSession.Tick(0f);
            CollectionAssert.AreEqual(new[] { "V|3" }, hostGot);
            Assert.IsTrue(host.PeerStatus.ContainsKey(1));

            // Participant side: every non-state line goes on.
            hostSession.SendLine("R|zoom");
            partSession.Tick(0f);
            CollectionAssert.AreEqual(new[] { "R|zoom" }, partGot);
            Assert.IsNull(part.Reference);
        }

        /// <summary>A participant session that survives a host change (LanLink reconnects under it).</summary>
        sealed class SwitchLink : IPeerLink
        {
            public IPeerLink Inner;
            public IReadOnlyCollection<int> Peers => Inner.Peers;
            public void Send(string line) => Inner.Send(line);
            public bool TryReceive(out int peer, out string line) => Inner.TryReceive(out peer, out line);
        }

        [Test]
        public void TakeoverKeepsReferenceAndContinuesRevision()
        {
            var net = new FakeLinkPair();
            var oldHost = new HostSession(net.Host, new SharedState(), null, 5);
            var oldSync = new TableSync(oldHost);
            var p1 = new ParticipantSession(net.AddParticipant());
            var link2 = new SwitchLink { Inner = net.AddParticipant() };
            var p2 = new ParticipantSession(link2);
            new TableSync(p1);
            var sync2 = new TableSync(p2);
            oldSync.Publish(new TableReference { LongSide = 2.0, Board = new Pose2(0.5, 0.5, 0) });
            oldHost.Tick(1f);
            p1.Tick(0f);
            p2.Tick(0f);
            Assert.AreEqual(1, sync2.Reference.Revision);

            // Old host gone; p1 takes over from its state, p2 reconnects to it.
            var net2 = new FakeLinkPair();
            var newHost = new HostSession(net2.Host, p1.State, null, 9);
            var newSync = new TableSync(newHost);
            Assert.IsNotNull(newSync.Reference, "the new host keeps the reference it was colocalised on");
            Assert.AreEqual(1, newSync.Reference.Revision);
            link2.Inner = net2.AddParticipant();

            newHost.Tick(1f);
            p2.Tick(0f);
            Assert.IsNotNull(sync2.Reference);
            Assert.AreEqual(0.5, sync2.Reference.Board.X, 1e-6);

            newSync.Publish(new TableReference { LongSide = 2.0, Board = new Pose2(1.5, 0.5, 0) });
            Assert.AreEqual(2, newSync.Reference.Revision, "revision continues from the highest known");
            newHost.Tick(1f);
            p2.Tick(0f);
            Assert.AreEqual(2, sync2.Reference.Revision);
            Assert.AreEqual(1.5, sync2.Reference.Board.X, 1e-6);
        }

        [Test]
        public void SameRevisionFromNewHostIsAccepted()
        {
            var net = new FakeLinkPair();
            var oldHost = new HostSession(net.Host, new SharedState(), null, 5);
            var oldSync = new TableSync(oldHost);
            var link = new SwitchLink { Inner = net.AddParticipant() };
            var p = new ParticipantSession(link);
            var sync = new TableSync(p);
            oldSync.Publish(new TableReference { Board = new Pose2(0.5, 0, 0) });
            oldHost.Tick(1f);
            p.Tick(0f);

            // A new host that starts from scratch also publishes r1, with another frame.
            var net2 = new FakeLinkPair();
            var newHost = new HostSession(net2.Host, new SharedState(), null, 9);
            var newSync = new TableSync(newHost);
            newSync.Publish(new TableReference { Board = new Pose2(2.5, 0, 0) });
            link.Inner = net2.AddParticipant();
            newHost.Tick(1f);
            p.Tick(0f);

            Assert.AreEqual(1, sync.Reference.Revision);
            Assert.AreEqual(2.5, sync.Reference.Board.X, 1e-6, "(host token, revision) differs: the reference is taken");
        }

        [Test]
        public void XpLineStartingWithTheSameLetterIsNotATableLine()
        {
            Assert.IsFalse(TableProtocol.TryDecodeAck("CA|3|2|0|72", out _, out _, out _, out _), "CA| is an XP line, not C|");
            Assert.IsFalse(TableProtocol.TryDecodeReference("TX|1|2|3|4|5|6|7|8|9|10|11|12", out _));
            Assert.IsTrue(TableProtocol.TryDecodeAck(TableProtocol.EncodeAck(3, ColocalisationStatus.Waiting, 0, 1), out _, out _, out _, out _));
        }
    }
}
