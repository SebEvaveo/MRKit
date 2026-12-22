using System.Collections.Generic;
using Evaveo.MRKit.Table;
using NUnit.Framework;

namespace Evaveo.MRKit.Table.Tests
{
    public class HandHeightProbeTests
    {
        const double k_Dt = 0.02;
        static readonly ScannedTable s_Table = new() { X = 1, Z = 2, Yaw = 30, SizeA = 1.6, SizeB = 0.8, TopY = 0.81 };

        static HandSample Hand(double y, double x = 1, double z = 2, double spread = 0.01, bool down = true) =>
            new() { X = x, Z = z, TipsY = y + 0.008, Spread = spread, PalmDown = down };

        /// <summary>Seconds before the probe answers, or -1.</summary>
        static double Hold(HandHeightProbe probe, HandSample hand, IReadOnlyList<double> heights, double seconds, out double top)
        {
            for (var t = 0.0; t < seconds; t += k_Dt)
                if (probe.Observe(hand, s_Table, heights, k_Dt, out top))
                    return t;
            top = 0;
            return -1;
        }

        [SetUp]
        public void SetUp() => TableHeights.Reset();

        [TearDown]
        public void TearDown() => TableHeights.Reset();

        [TestCase(0.81)]
        [TestCase(1.14)]
        public void HandLaid_NearEitherHeight_GivesTheRealTop(double real)
        {
            var t = Hold(new HandHeightProbe(), Hand(real), new[] { 0.81, 1.14 }, 3, out var top);
            Assert.That(t, Is.InRange(0.9, 1.2));
            Assert.AreEqual(real, top, 1e-6);
        }

        [Test]
        public void FarFromBothHeights_NeedsALongerHold()
        {
            var t = Hold(new HandHeightProbe(), Hand(0.97), new[] { 0.81, 1.14 }, 4, out var top);
            Assert.That(t, Is.InRange(2.4, 2.7));
            Assert.AreEqual(0.97, top, 1e-6);
        }

        [Test]
        public void NotFlat_NotDown_Beside_OrTooFar_GivesNothing()
        {
            var probe = new HandHeightProbe();
            var heights = new[] { 0.81 };
            Assert.AreEqual(-1, Hold(probe, Hand(0.81, spread: 0.06), heights, 4, out _));
            Assert.AreEqual(-1, Hold(probe, Hand(0.81, down: false), heights, 4, out _));
            Assert.AreEqual(-1, Hold(probe, Hand(0.81, x: 3), heights, 4, out _));
            Assert.AreEqual(-1, Hold(probe, Hand(1.6), heights, 4, out _));
        }

        [Test]
        public void MovingHand_GivesNothing()
        {
            var probe = new HandHeightProbe();
            for (var i = 0; i < 300; i++)
                Assert.IsFalse(probe.Observe(Hand(0.81 + 0.02 * (i / 20 % 2)), s_Table, new[] { 0.81 }, k_Dt, out _));
        }

        [Test]
        public void FloorMoved_ForgetsTheMeasure()
        {
            Assert.IsFalse(TableHeights.FloorGap(-0.33f));
            TableHeights.Confirm(0.02f);
            Assert.IsFalse(TableHeights.FloorGap(-0.34f));
            Assert.IsTrue(TableHeights.Verified);
            Assert.IsTrue(TableHeights.FloorGap(0f));
            Assert.IsFalse(TableHeights.Verified);
            Assert.AreEqual(0f, TableHeights.Offset);
        }
    }
}
