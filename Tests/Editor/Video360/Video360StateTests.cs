using NUnit.Framework;

namespace Evaveo.MRKit.Video360.Tests
{
    public class Video360StateTests
    {
        [Test]
        public void EncodeDecodeRoundTrips()
        {
            var s = new Video360State { Clip = "Experis/tour|360.mp4", Playing = true, Time = 12.5 };
            Assert.IsTrue(Video360State.TryDecode(s.Encode(), out var d));
            Assert.AreEqual(s, d);
        }

        [Test]
        public void DecodeRejectsGarbage()
        {
            Assert.IsFalse(Video360State.TryDecode("", out _));
            Assert.IsFalse(Video360State.TryDecode("2|1|a", out _));
            Assert.IsFalse(Video360State.TryDecode("1|x|a", out _));
            Assert.IsFalse(Video360State.TryDecode("1|-3|a", out _));
            Assert.IsFalse(Video360State.TryDecode("1|3", out _));
        }

        [Test]
        public void ClosedHasNoClip()
        {
            Assert.IsFalse(Video360State.Closed.IsOpen);
            Assert.IsTrue(Video360State.TryDecode(Video360State.Closed.Encode(), out var d));
            Assert.IsFalse(d.IsOpen);
        }

        [Test]
        public void TimeAdvancesOnlyWhilePlaying()
        {
            var s = new Video360State { Clip = "a", Playing = true, Time = 10 };
            Assert.AreEqual(12.0, s.TimeAfter(2), 1e-9);
            s.Playing = false;
            Assert.AreEqual(10.0, s.TimeAfter(2), 1e-9);
        }

        [Test]
        public void SeeksOnlyBeyondTolerance()
        {
            Assert.IsFalse(Video360State.NeedsSeek(10.2, 10, 0.5));
            Assert.IsTrue(Video360State.NeedsSeek(11, 10, 0.5));
        }

        [Test]
        public void NoSeekLoopWhileTheDecoderCatchesUp()
        {
            // A 4K clip that starts late drifts a few tenths of a second: no seek (each seek flushes the decoder).
            Assert.IsFalse(Video360State.ShouldSeek(1.2, 2.0, 3.0, sinceLastSeek: 10, cooldown: 5));
            // A real jump (another headset is 10 s ahead): one seek...
            Assert.IsTrue(Video360State.ShouldSeek(5, 15, 3.0, sinceLastSeek: 10, cooldown: 5));
            // ...then none until the cooldown has passed, even if it still lags.
            Assert.IsFalse(Video360State.ShouldSeek(5, 15, 3.0, sinceLastSeek: 1, cooldown: 5));
        }
    }
}
