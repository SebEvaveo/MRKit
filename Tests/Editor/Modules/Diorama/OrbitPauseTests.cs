using System.Collections.Generic;
using NUnit.Framework;

namespace Evaveo.MRKit.Diorama.Tests
{
    public class OrbitPauseTests
    {
        [Test]
        public void PauseThenResume_LosesExactlyThePause()
        {
            var p = default(OrbitPause);
            Assert.AreEqual(1000, p.TimeAt(1000));
            p = p.Stop(1000, 350);
            Assert.IsTrue(p.Paused);
            Assert.AreEqual(1175, p.TimeAt(5000), "arrêté là où le ralenti finit");
            p = p.Resume(5000, 350);
            Assert.AreEqual(1175 + 10000 - 5175, p.TimeAt(10000));
        }

        [Test]
        public void StopTwice_KeepsTheFirst()
        {
            var p = default(OrbitPause).Stop(1000, 0);
            Assert.AreEqual(p, p.Stop(2000, 0));
            Assert.AreEqual(default(OrbitPause), default(OrbitPause).Resume(2000, 0));
        }

        [Test]
        public void Encode_RoundTrips()
        {
            var p = new OrbitPause(1234, 5678);
            Assert.IsTrue(OrbitPause.TryDecode(p.Encode(), out var q));
            Assert.AreEqual(p, q);
            Assert.IsFalse(OrbitPause.TryDecode("x", out _));
            Assert.IsFalse(OrbitPause.TryDecode(null, out _));
        }

        [Test]
        public void AnyHold_IgnoresAHeadsetThatWentSilent()
        {
            KeyValuePair<string, string> Entry(string k, string v) => new KeyValuePair<string, string>(k, v);
            var entries = new[] { Entry("orbit.hold.a", "4000"), Entry("orbit.hold.b", "0"), Entry("xp.step", "99999") };
            Assert.IsTrue(OrbitShare.AnyHold(entries, 3000));
            Assert.IsFalse(OrbitShare.AnyHold(entries, 4000), "date de fin passée");
        }
    }
}
