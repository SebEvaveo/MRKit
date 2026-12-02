using NUnit.Framework;

namespace Evaveo.MRKit.Net.Tests
{
    public class ParticipantSessionTests
    {
        [Test]
        public void StaleSequenceIgnored()
        {
            var net = new FakeLinkPair();
            var p = new ParticipantSession(net.AddParticipant());

            net.Host.Send(SharedStateProtocol.EncodeSet(5, "k", "new"));
            net.Host.Send(SharedStateProtocol.EncodeSnapshotEnd(5, 9));
            net.Host.Send(SharedStateProtocol.EncodeSet(3, "k", "old"));
            net.Host.Send(SharedStateProtocol.EncodeSnapshotEnd(3, 9));
            p.Tick(0f);
            Assert.IsTrue(p.State.TryGet("k", out var v)); Assert.AreEqual("new", v);
            Assert.AreEqual(5, p.State.Sequence);
            Assert.AreEqual(9, p.HostToken);

            // A different host (takeover): its numbering restarts, accepted once its snapshot ends.
            net.Host.Send(SharedStateProtocol.EncodeSnapshotEnd(1, 7));
            net.Host.Send(SharedStateProtocol.EncodeSet(1, "k", "taken"));
            p.Tick(0f);
            Assert.IsTrue(p.State.TryGet("k", out v)); Assert.AreEqual("taken", v);
            Assert.AreEqual(1, p.State.Sequence);
            Assert.AreEqual(7, p.HostToken);
        }

        [Test]
        public void HostSessionSendsItsToken()
        {
            var net = new FakeLinkPair();
            var host = new HostSession(net.Host, new SharedState(), (k, v) => true, 42);
            var p = new ParticipantSession(net.AddParticipant());
            host.Set("k", "x");
            host.Tick(1f);
            p.Tick(0f);
            Assert.AreEqual(42, p.HostToken);
        }

        [Test]
        public void HeardThisTickOnlyWhenALineArrived()
        {
            var net = new FakeLinkPair();
            var p = new ParticipantSession(net.AddParticipant());
            p.Tick(0.016f);
            Assert.IsFalse(p.HeardThisTick);
            net.Host.Send(SharedStateProtocol.EncodeSnapshotEnd(1, 9));
            p.Tick(0.016f);
            Assert.IsTrue(p.HeardThisTick);
            p.Tick(0.016f);
            Assert.IsFalse(p.HeardThisTick);
        }
    }
}
