using System.Collections.Generic;
using NUnit.Framework;

namespace Evaveo.MRKit.Table.Tests
{
    public class TableFitTests
    {
        static ScannedTable Table(double x, double z, double yaw, double a, double b, double top = 0.75) =>
            new ScannedTable { X = x, Z = z, Yaw = yaw, SizeA = a, SizeB = b, TopY = top };

        [Test]
        public void MeasuresAlongTheBoardAxes()
        {
            var tables = new List<ScannedTable> { Table(1, 2, 0, 1.2, 0.8) };
            Assert.IsTrue(TableFit.TryUnder(tables, 1, 0.755, 2, 0, out var w, out var d));
            Assert.AreEqual(0.8, w, 1e-6);
            Assert.AreEqual(1.2, d, 1e-6);

            // Board turned a quarter: the long side now runs along its right.
            Assert.IsTrue(TableFit.TryUnder(tables, 1, 0.755, 2, 90, out w, out d));
            Assert.AreEqual(1.2, w, 1e-6);
            Assert.AreEqual(0.8, d, 1e-6);
        }

        [Test]
        public void PicksTheNearestTableAndIgnoresFarOrOtherHeights()
        {
            var tables = new List<ScannedTable>
            {
                Table(0.2, 0, 0, 2, 2),             // Farther.
                Table(0.05, 0, 0, 1, 0.6),          // Nearest.
                Table(0, 0, 0, 3, 3, top: 0.4),     // Right under, but a low table.
            };
            Assert.IsTrue(TableFit.TryUnder(tables, 0, 0.75, 0, 0, out var w, out var d));
            Assert.AreEqual(0.6, w, 1e-6);
            Assert.AreEqual(1.0, d, 1e-6);

            Assert.IsFalse(TableFit.TryUnder(tables, 5, 0.75, 5, 0, out _, out _), "no table near the board");
            Assert.IsFalse(TableFit.TryUnder(null, 0, 0, 0, 0, out _, out _));
        }
    }
}
