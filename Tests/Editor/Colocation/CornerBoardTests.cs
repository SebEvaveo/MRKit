using System.Collections.Generic;
using Evaveo.MRKit.Table;
using NUnit.Framework;

namespace Evaveo.MRKit.Colocation.Tests
{
    public class CornerBoardTests
    {
        const double k_Height = 0.005;

        static ScannedTable Table(double x = 0, double z = 1, double yaw = 10, ulong id = 5) => new()
        {
            X = x, Z = z, Yaw = yaw, SizeA = 1.6, SizeB = 0.8, TopY = 0.74, Id1 = id, Id2 = 1,
        };

        static List<ScannedTable> Scan(params ScannedTable[] tables) => new(tables);

        [Test]
        public void UnknownTable_AsksForTheCorners_BoardHidden()
        {
            var board = new CornerBoard(k_Height, new TableHeadingMemory());
            var order = board.Tick(Scan(Table()), 0, 0, 4);
            Assert.AreEqual(BoardMove.Hide, order.Move);
            Assert.IsTrue(board.NeedsCorners);
            Assert.AreEqual(5ul, board.Target.Id1);
            Assert.IsFalse(board.IsPlaced);
        }

        [Test]
        public void CornersGiven_Placed_ThenNeverMovesByItself()
        {
            var board = new CornerBoard(k_Height, new TableHeadingMemory());
            var table = Table();
            board.Tick(Scan(table), 0, 0, 4);
            var order = board.Oriented(table, 180);
            Assert.AreEqual(BoardMove.Place, order.Move);
            Assert.AreEqual(190, order.Frame.Yaw, 1e-9);
            Assert.AreEqual(0.745, order.Y, 1e-9);
            Assert.IsFalse(board.NeedsReading);

            // The box wobbles in later readings: nothing is read, nothing moves.
            Assert.AreEqual(BoardMove.None, board.Tick(Scan(Table(yaw: 12)), 0, 0, 4).Move);
        }

        [Test]
        public void NextLaunch_SameTable_PlacedAtOnce_SameHeading()
        {
            var memory = new TableHeadingMemory();
            var first = new CornerBoard(k_Height, memory);
            first.Tick(Scan(Table()), 0, 0, 4);
            first.Oriented(Table(), 90);

            var stored = TableHeadingMemory.Decode(memory.Encode());   // What PlayerPrefs gives back.
            var next = new CornerBoard(k_Height, stored);
            // Same anchor, different world origin this launch.
            var order = next.Tick(Scan(Table(x: 3, z: -2, yaw: 70)), 3, -3, 4);
            Assert.AreEqual(BoardMove.Place, order.Move);
            Assert.AreEqual(160, order.Frame.Yaw, 1e-9);
            Assert.IsFalse(next.NeedsCorners);
        }

        [Test]
        public void Wake_BackOnTheSameBox()
        {
            var board = new CornerBoard(k_Height, new TableHeadingMemory());
            board.Tick(Scan(Table()), 0, 0, 4);
            board.Oriented(Table(), 0);
            board.Recheck();
            var order = board.Tick(Scan(Table(x: 2, z: 2, yaw: 100)), 0, 0, 4);
            Assert.AreEqual(BoardMove.Place, order.Move);
            Assert.AreEqual(100, order.Frame.Yaw, 1e-9);
            Assert.AreEqual(2, order.Frame.X, 1e-9);
        }

        [Test]
        public void NewScan_NewTable_AsksTheCornersAgain_NeverGuesses()
        {
            var board = new CornerBoard(k_Height, new TableHeadingMemory());
            board.Tick(Scan(Table()), 0, 0, 4);
            board.Oriented(Table(), 0);
            board.Recheck();
            var order = board.Tick(Scan(Table(id: 99)), 0, 0, 4);   // Same size and place, new trackable.
            Assert.AreEqual(BoardMove.HideNow, order.Move);
            Assert.IsTrue(board.NeedsCorners);
        }

        [Test]
        public void Reorient_IgnoresTheStoredHeading_AndReplacesIt()
        {
            var memory = new TableHeadingMemory();
            var board = new CornerBoard(k_Height, memory);
            board.Tick(Scan(Table()), 0, 0, 4);
            board.Oriented(Table(), 0);

            Assert.AreEqual(BoardMove.HideNow, board.Reorient().Move);
            board.Tick(Scan(Table()), 0, 0, 4);
            Assert.IsTrue(board.NeedsCorners);
            board.Oriented(Table(), 270);
            Assert.IsTrue(memory.TryGet(Table(), out var turn));
            Assert.AreEqual(270, turn, 1e-9);
        }

        [Test]
        public void Takeover_KeepsTheBoardWhereItWas()
        {
            var board = new CornerBoard(k_Height, new TableHeadingMemory());
            board.Tick(Scan(Table()), 0, 0, 4);
            board.Oriented(Table(), 90);
            board.Reset(keep: board.Held);
            var order = board.Tick(Scan(Table()), 0, 0, 4);
            Assert.AreEqual(BoardMove.Place, order.Move);
            Assert.AreEqual(100, order.Frame.Yaw, 1e-9);
        }

        [Test]
        public void NoTable_HiddenAndNoCorners()
        {
            var board = new CornerBoard(k_Height, new TableHeadingMemory());
            Assert.AreEqual(BoardMove.Hide, board.Tick(Scan(), 0, 0, 4).Move);
            Assert.IsFalse(board.NeedsCorners);
        }
    }
}
