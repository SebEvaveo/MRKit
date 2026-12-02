using NUnit.Framework;

namespace Evaveo.MRKit.Table.Tests
{
    public class TableCornersTests
    {
        // 2 m along its yaw (SizeA), 1 m across (SizeB).
        static ScannedTable Table(double yaw = 0, double x = 0, double z = 0) => new()
        {
            X = x, Z = z, Yaw = yaw, SizeA = 2, SizeB = 1, TopY = 0.75, Id1 = 7, Id2 = 9,
        };

        static void FrameFacesAwayFrom(ScannedTable table, double edgeX, double edgeZ, double turn)
        {
            var frame = TableCorners.Frame(table, turn);
            var (fx, fz) = frame.Forward;
            // +Z goes from the pinched edge towards the centre.
            var dx = table.X - edgeX;
            var dz = table.Z - edgeZ;
            var length = System.Math.Sqrt(dx * dx + dz * dz);
            Assert.AreEqual(dx / length, fx, 1e-6);
            Assert.AreEqual(dz / length, fz, 1e-6);
        }

        [TestCase(0.0)]
        [TestCase(90.0)]
        [TestCase(37.0)]
        public void EveryEdge_FrameFacesFromTheEdgeToTheCentre(double yaw)
        {
            var table = Table(yaw, 3, -2);
            int[][] edges = { new[] { 0, 1 }, new[] { 2, 3 }, new[] { 0, 2 }, new[] { 1, 3 } };
            foreach (var edge in edges)
            {
                Assert.IsTrue(TableCorners.TryTurn(table, edge[0], edge[1], out var turn));
                var (ax, az) = TableCorners.World(table, edge[0]);
                var (bx, bz) = TableCorners.World(table, edge[1]);
                FrameFacesAwayFrom(table, (ax + bx) / 2, (az + bz) / 2, turn);
                Assert.AreEqual(0, turn % 90, 1e-9);
            }
        }

        [Test]
        public void OrderOfThePinchesDoesNotMatter()
        {
            var table = Table(20);
            TableCorners.TryTurn(table, 0, 2, out var a);
            TableCorners.TryTurn(table, 2, 0, out var b);
            Assert.AreEqual(a, b);
        }

        [Test]
        public void DiagonalOrSameCorner_Refused()
        {
            var table = Table();
            Assert.IsFalse(TableCorners.TryTurn(table, 0, 3, out _));
            Assert.IsFalse(TableCorners.TryTurn(table, 1, 2, out _));
            Assert.IsFalse(TableCorners.TryTurn(table, 1, 1, out _));
        }

        [Test]
        public void Nearest_SnapsWithinRadius_ElseNothing()
        {
            var table = Table();
            var (cx, cz) = TableCorners.World(table, 3);
            Assert.IsTrue(TableCorners.TryNearest(table, cx + 0.1, cz - 0.05, 0.3, out var corner));
            Assert.AreEqual(3, corner);
            Assert.IsFalse(TableCorners.TryNearest(table, 0, 0, 0.3, out _));   // The centre is far from every corner.
        }

        [Test]
        public void Memory_KeepsTheTurnPerTable_AndSurvivesEncoding()
        {
            var memory = new TableHeadingMemory();
            var table = Table();
            Assert.IsFalse(memory.TryGet(table, out _));
            Assert.IsTrue(memory.Set(table, 270));
            Assert.IsFalse(memory.Set(new ScannedTable { SizeA = 1, SizeB = 1 }, 90));   // No id: not kept.

            var back = TableHeadingMemory.Decode(memory.Encode());
            Assert.IsTrue(back.TryGet(table, out var turn));
            Assert.AreEqual(270, turn, 1e-9);
            Assert.IsFalse(back.TryGet(new ScannedTable { Id1 = 1, Id2 = 2 }, out _));   // Another table (new scan).
            Assert.AreEqual(0, TableHeadingMemory.Decode("garbage;1:x:3").Count);
        }
    }
}
