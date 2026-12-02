using System.Collections.Generic;
using NUnit.Framework;

namespace Evaveo.MRKit.Table.Tests
{
    public class TableEdgeTests
    {
        [Test]
        public void TableCentreOffsetIsInTheBoardFrame()
        {
            var tables = new List<ScannedTable> { new ScannedTable { X = 1.2, Z = 2, Yaw = 0, SizeA = 1.2, SizeB = 0.8, TopY = 0.75 } };
            // Board facing +Z, 0.2 m to the left of the table centre: the table is 0.2 m to its right.
            Assert.IsTrue(TableFit.TryUnder(tables, 1, 0.75, 2, 0, out _, out _, out var right, out var forward));
            Assert.AreEqual(0.2, right, 1e-6);
            Assert.AreEqual(0, forward, 1e-6);
            // Board facing +X: the same offset is now straight ahead.
            Assert.IsTrue(TableFit.TryUnder(tables, 1, 0.75, 2, 90, out _, out _, out right, out forward));
            Assert.AreEqual(0, right, 1e-6);
            Assert.AreEqual(0.2, forward, 1e-6);
        }

        [Test]
        public void PicksTheEdgeTheViewerStandsAt()
        {
            var near = TableEdge.Facing(0, 0, 1.2, 0.8, 0.1, -1.5);
            Assert.AreEqual(-0.4, near.Z, 1e-6);
            Assert.AreEqual(-1, near.OutZ, 1e-6);
            Assert.AreEqual(1.2, near.Length, 1e-6);

            var side = TableEdge.Facing(0, 0, 1.2, 0.8, 1.5, 0.2);
            Assert.AreEqual(0.6, side.X, 1e-6);
            Assert.AreEqual(1, side.OutX, 1e-6);
            Assert.AreEqual(0.8, side.Length, 1e-6);

            // Off-centre table: the edge follows the table, not the board.
            var far = TableEdge.Facing(0.3, 0.1, 1.2, 0.8, 0.3, 2);
            Assert.AreEqual(0.5, far.Z, 1e-6);
            Assert.AreEqual(0.3, far.X, 1e-6);
        }

        [Test]
        public void TowardBoardKeepsThingsCloseToTheBoard()
        {
            // Big table, its near edge 0.9 m in front of the board's centre: brought back to the board edge + gap.
            var near = TableEdge.Facing(0.2, 0, 2.0, 1.8, 0, -3);
            var close = TableEdge.TowardBoard(near, 0.55, 0.37, 0.05);
            Assert.AreEqual(-0.42, close.Z, 1e-6);
            Assert.AreEqual(0, close.X, 1e-6, "centred on the board along the edge");

            // Small table, its edge nearer than the board edge + gap: stays on the table's edge.
            var small = TableEdge.Facing(0, 0, 1.2, 0.8, 0, -3);
            Assert.AreEqual(-0.4, TableEdge.TowardBoard(small, 0.55, 0.37, 0.05).Z, 1e-6);

            // Side edge: the same along x.
            var side = TableEdge.Facing(0, 0.1, 2.0, 1.8, 3, 0);
            var sideClose = TableEdge.TowardBoard(side, 0.55, 0.37, 0.05);
            Assert.AreEqual(0.6, sideClose.X, 1e-6);
            Assert.AreEqual(0, sideClose.Z, 1e-6);
        }

        [Test]
        public void PointsGoToTheViewersRightAndPastTheEdge()
        {
            var near = TableEdge.Facing(0, 0, 1.2, 0.8, 0, -2);   // viewer at −Z, facing +Z: right = +X
            TableEdge.Point(near, 0.3, 0.02, out var x, out var z);
            Assert.AreEqual(0.3, x, 1e-6);
            Assert.AreEqual(-0.42, z, 1e-6);

            var far = TableEdge.Facing(0, 0, 1.2, 0.8, 0, 2);     // viewer at +Z, facing −Z: right = −X
            TableEdge.Point(far, 0.3, 0.02, out x, out z);
            Assert.AreEqual(-0.3, x, 1e-6);
            Assert.AreEqual(0.42, z, 1e-6);

            TableEdge.Point(near, 5, 0, out x, out _);             // clamped to the edge
            Assert.AreEqual(0.6, x, 1e-6);
        }
    }
}
