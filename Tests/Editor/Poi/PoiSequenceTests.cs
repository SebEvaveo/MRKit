using NUnit.Framework;

namespace Evaveo.MRKit.Poi.Tests
{
    public sealed class PoiSequenceTests
    {
        [Test]
        public void OnlyFirstVisibleBeforeAnyOpened()
        {
            var s = new PoiSequence(5);
            Assert.IsTrue(s.IsVisible(0));
            for (var i = 1; i < 5; i++)
                Assert.IsFalse(s.IsVisible(i), i.ToString());
        }

        [Test]
        public void WindowOfThreeAroundLastOpened()
        {
            var s = new PoiSequence(9);
            s.Opened(4);
            for (var i = 0; i < 9; i++)
                Assert.AreEqual(i >= 3 && i <= 5, s.IsVisible(i), i.ToString());
        }

        [Test]
        public void BoundsAtFirstAndLast()
        {
            var s = new PoiSequence(4);
            s.Opened(0);
            Assert.IsTrue(s.IsVisible(0));
            Assert.IsTrue(s.IsVisible(1));
            Assert.IsFalse(s.IsVisible(2));
            Assert.IsFalse(s.IsVisible(-1));
            s.Opened(3);
            Assert.IsTrue(s.IsVisible(2));
            Assert.IsTrue(s.IsVisible(3));
            Assert.IsFalse(s.IsVisible(4));
            Assert.IsFalse(s.IsVisible(1));
        }

        [Test]
        public void OutOfRangeOpenIgnored()
        {
            var s = new PoiSequence(3);
            s.Opened(7);
            Assert.IsTrue(s.IsVisible(0));
            Assert.IsFalse(s.IsVisible(1));
        }
    }
}
