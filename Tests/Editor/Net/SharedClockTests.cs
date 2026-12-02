using NUnit.Framework;

namespace Evaveo.MRKit.Net.Tests
{
    public class SharedClockTests
    {
        [Test]
        public void SnapshotEnd_CarriesTheHostClock_AndOldLinesStillDecode()
        {
            Assert.IsTrue(SharedStateProtocol.TryDecodeSnapshotEnd(SharedStateProtocol.EncodeSnapshotEnd(4, 9, 123456789L),
                out var seq, out var token, out var ms));
            Assert.AreEqual(4, seq);
            Assert.AreEqual(9, token);
            Assert.AreEqual(123456789L, ms);

            Assert.IsTrue(SharedStateProtocol.TryDecodeSnapshotEnd("E|4|9", out seq, out token, out ms));
            Assert.AreEqual(9, token);
            Assert.AreEqual(0, ms);
            Assert.IsTrue(SharedStateProtocol.TryDecodeSnapshotEnd("E|4|9|77", out seq, out token));
            Assert.AreEqual(9, token);
            Assert.IsFalse(SharedStateProtocol.TryDecodeSnapshotEnd("E|4|9|x", out _, out _, out _));
        }

        [Test]
        public void Estimate_KeepsTheLeastDelayedSample()
        {
            var e = new HostClockEstimate();
            Assert.IsFalse(e.HasSample);
            e.Add(1000 - 30, 0);
            e.Add(1000 - 5, 1000);
            e.Add(1000 - 80, 2000);
            Assert.AreEqual(995, e.Offset);
        }

        [Test]
        public void Estimate_AStaleBurstAfterAPauseDoesNotPushTheGoodSamplesOut()
        {
            var e = new HostClockEstimate();
            for (var t = 0; t < 10; t++)
                e.Add(500 - 3, t * 1000L);
            // Headset off for 60 s, then 60 queued snapshot ends read at once: each looks up to 60 s late.
            for (var i = 0; i < 60; i++)
                e.Add(500 - (60_000 - i * 1000), 70_000);
            Assert.AreEqual(497, e.Offset);
        }

        [Test]
        public void Estimate_OldSamplesExpire()
        {
            var e = new HostClockEstimate();
            e.Add(900, 0);
            e.Add(400, HostClockEstimate.WindowMs + 20_000);
            Assert.AreEqual(400, e.Offset);
        }

        [Test]
        public void Participant_FollowsTheHostClock_AndForgetsItOnTakeover()
        {
            var net = new FakeLinkPair();
            long hostClock = 50_000, ourClock = 10_000;
            var host = new HostSession(net.Host, new SharedState(), (k, v) => true, 42) { Clock = () => hostClock };
            var p = new ParticipantSession(net.AddParticipant()) { Clock = () => ourClock };
            Assert.AreEqual(10_000, p.HostNow);   // Own clock until the host's is heard.

            host.Tick(1f);
            ourClock += 4;                         // Read 4 ms later.
            p.Tick(0f);
            Assert.IsTrue(p.HasHostClock);
            Assert.AreEqual(hostClock, p.HostNow);   // At best as late as the line: within the latency.
            ourClock += 1000;
            Assert.AreEqual(hostClock + 1000, p.HostNow);

            // Another host: its own clock, the old offset is dropped.
            net.Host.Send(SharedStateProtocol.EncodeSnapshotEnd(1, 7, 3_000L));
            p.Tick(0f);
            Assert.AreEqual(3_000L, p.HostNow);
        }
    }
}
