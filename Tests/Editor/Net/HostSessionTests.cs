using System.Collections.Generic;
using NUnit.Framework;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Net.Tests
{
    public class HostSessionTests
    {
        static void Pump(HostSession host, params ParticipantSession[] parts)
        {
            for (int i = 0; i < 3; i++)
            {
                host.Tick(0f);
                foreach (var p in parts) p.Tick(0f);
            }
        }

        [Test]
        public void RequestIsValidatedThenBroadcast()
        {
            var net = new FakeLinkPair();
            var host = new HostSession(net.Host, new SharedState(), (k, v) => v != "bad");
            var a = new ParticipantSession(net.AddParticipant());
            var b = new ParticipantSession(net.AddParticipant());

            a.Request("exp.pole", "3");
            Pump(host, a, b);
            Assert.IsTrue(host.State.TryGet("exp.pole", out var v)); Assert.AreEqual("3", v);
            Assert.IsTrue(a.State.TryGet("exp.pole", out v)); Assert.AreEqual("3", v);
            Assert.IsTrue(b.State.TryGet("exp.pole", out v)); Assert.AreEqual("3", v);

            b.Request("exp.season", "bad");
            Pump(host, a, b);
            Assert.IsFalse(host.State.TryGet("exp.season", out _));
            Assert.IsFalse(a.State.TryGet("exp.season", out _));
            Assert.IsFalse(b.State.TryGet("exp.season", out _));
        }

        [Test]
        public void LateParticipantCatchesUpOnHeartbeat()
        {
            var net = new FakeLinkPair();
            var host = new HostSession(net.Host, new SharedState(), (k, v) => true);
            host.Set("exp.pole", "2");
            host.Set("exp.season", "winter");
            host.Tick(0f);

            var late = new ParticipantSession(net.AddParticipant());
            late.Tick(0f);
            Assert.IsFalse(late.State.TryGet("exp.pole", out _));

            host.Tick(1f);
            late.Tick(0f);
            Assert.IsTrue(late.State.TryGet("exp.pole", out var v)); Assert.AreEqual("2", v);
            Assert.IsTrue(late.State.TryGet("exp.season", out v)); Assert.AreEqual("winter", v);
            Assert.AreEqual(host.State.Sequence, late.State.Sequence);
        }

        [Test]
        public void ClientTakesOverWithLastState()
        {
            const float lost = 3f, min = 1f, max = 2f;
            var net = new FakeLinkPair();
            var host = new HostSession(net.Host, new SharedState(), (k, v) => true);
            var p = new ParticipantSession(net.AddParticipant());
            var election = new HostElection(lost, min, max, 1);
            Assert.AreEqual(NetAction.StartParticipant, election.Begin(NetRole.Participant));

            host.Set("exp.pole", "5");
            host.Set("exp.night", "a|b");
            host.Tick(1f);
            p.Tick(0f);

            net.HostAlive = false;
            var action = NetAction.None;
            for (float t = 0f; t <= lost + max + 0.5f && action != NetAction.StartHost; t += 0.1f)
            {
                p.Tick(0.1f);
                action = election.Tick(0.1f, false, p.SecondsSinceHost);
            }
            Assert.AreEqual(NetAction.StartHost, action);
            Assert.AreEqual(NetRole.Host, election.Role);

            var net2 = new FakeLinkPair();
            var newHost = new HostSession(net2.Host, p.State, (k, v) => true);
            var other = new ParticipantSession(net2.AddParticipant());
            newHost.Tick(1f);
            other.Tick(0f);
            Assert.IsTrue(other.State.TryGet("exp.pole", out var v)); Assert.AreEqual("5", v);
            Assert.IsTrue(other.State.TryGet("exp.night", out v)); Assert.AreEqual("a|b", v);
        }

        [Test]
        public void RivalHostLineRaisesEvent()
        {
            var net = new FakeLinkPair();
            var host = new HostSession(net.Host, new SharedState(), (k, v) => true, 5);
            var link = net.AddParticipant();
            long heard = 0;
            var extra = 0;
            host.RivalHostHeard += t => heard = t;
            host.RouteExtra((p, l) => { extra++; return true; });
            link.Send(SharedStateProtocol.EncodeSnapshotEnd(3, 9));
            host.Tick(0f);
            Assert.AreEqual(9, heard);
            Assert.AreEqual(0, extra);

            var election = new HostElection(2f, 1f, 4f, 1, host.Token);
            election.Begin(NetRole.Host);
            Assert.AreEqual(NetAction.StartParticipant, election.RivalHostHeard(heard));
        }

        [Test]
        public void DefaultTokensAreRandomNonZero()
        {
            var a = new HostSession(new FakeLinkPair().Host, new SharedState(), null);
            var b = new HostElection(2f, 1f, 4f, 1);
            Assert.AreNotEqual(0, a.Token);
            Assert.AreNotEqual(0, b.Token);
            Assert.AreNotEqual(a.Token, b.Token);
        }

        [Test]
        public void UnknownLinesGoToExtraHandler()
        {
            var net = new FakeLinkPair();
            var host = new HostSession(net.Host, new SharedState(), (k, v) => true);
            var link = net.AddParticipant();
            var got = new List<string>();
            host.RouteExtra((peer, line) => { got.Add(peer + ":" + line); return true; });
            link.Send("T|x");
            host.Tick(0f);
            CollectionAssert.AreEqual(new[] { "1:T|x" }, got);
        }
    }
}
