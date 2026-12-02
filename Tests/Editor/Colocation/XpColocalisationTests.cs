using System.Collections.Generic;
using Evaveo.MRKit.Table;
using NUnit.Framework;

namespace Evaveo.MRKit.Colocation.Tests
{
    /// <summary>
    /// One room (6 x 4 m, a 1.6 x 0.8 table off centre), two headsets each in its own world space. The board is
    /// placed once and left alone; only a recheck (wake, recentre, new scan) reads the scan again, and then it comes
    /// back to the same physical spot. The host never aligns on anybody; participants align on the host.
    /// </summary>
    public class XpColocalisationTests
    {
        const double k_Height = 0.005;
        const double k_Reach = 4;
        static readonly Pose2 k_Table = new(0.8, 0.5, 90);   // Long side along X.
        static readonly (double x, double z) k_HostSeat = (0.8, -1.2);
        static readonly (double x, double z) k_GuestSeat = (0.8, 1.8);
        static readonly Pose2 k_HostWorld = new(0.2, 0.1, 15);
        static readonly Pose2 k_GuestWorld = new(-1, 2, 120);
        static readonly Pose2 k_AfterWake = new(1.7, -0.6, 250);

        static readonly WallSegment[] k_Walls =
        {
            new(-3, -2, 3, -2), new(3, -2, 3, 2), new(3, 2, -3, 2), new(-3, 2, -3, -2),
        };

        /// <summary>The room as a headset whose world origin sits at <paramref name="origin"/> (physical) reads it.</summary>
        static (List<ScannedTable> tables, List<WallSegment> walls) Seen(Pose2 origin, ulong id = 7, int walls = 4)
        {
            var w = new List<WallSegment>();
            for (var i = 0; i < walls; i++)
            {
                var (x0, z0) = origin.InverseTransformPoint(k_Walls[i].X0, k_Walls[i].Z0);
                var (x1, z1) = origin.InverseTransformPoint(k_Walls[i].X1, k_Walls[i].Z1);
                w.Add(new WallSegment(x0, z0, x1, z1));
            }
            var t = origin.Relative(k_Table);
            var tables = new List<ScannedTable>
            {
                new() { Id1 = id, Id2 = 1, X = t.X, Z = t.Z, Yaw = t.Yaw, SizeA = 1.6, SizeB = 0.8, TopY = 0.75 },
            };
            return (tables, w);
        }

        static (double x, double z) Head(Pose2 origin, (double x, double z) seat) => origin.InverseTransformPoint(seat.x, seat.z);

        static Pose2 Physical(Pose2 origin, Pose2 world) => origin.Compose(world);

        static void AssertSamePlace(Pose2 expected, Pose2 actual)
        {
            Assert.AreEqual(expected.X, actual.X, 1e-6, "x");
            Assert.AreEqual(expected.Z, actual.Z, 1e-6, "z");
            Assert.AreEqual(0, Angles.Delta(actual.Yaw, expected.Yaw), 1e-6, "yaw");
        }

        static BoardOrder HostStep(ColocalisedBoard board, Pose2 origin, TableReference published, double now, int walls = 4)
        {
            var (tables, w) = Seen(origin, walls: walls);
            var head = Head(origin, k_HostSeat);
            return board.Host(tables, w, head.x, head.z, k_Reach, published, now);
        }

        static BoardOrder GuestStep(ColocalisedBoard board, Pose2 origin, TableReference reference, ulong id = 7,
            int walls = 4, bool joinUnaligned = false)
        {
            var (tables, w) = Seen(origin, id, walls);
            var head = Head(origin, k_GuestSeat);
            return board.Participant(tables, w, head.x, head.z, k_Reach, reference, joinUnaligned);
        }

        /// <summary>Host placed and published; returns the board pose in the room and the published reference.</summary>
        static (ColocalisedBoard board, Pose2 physical, TableReference reference) HostPlaced()
        {
            var board = new ColocalisedBoard(k_Height, 5);
            var order = HostStep(board, k_HostWorld, null, 0);
            Assert.AreEqual(BoardMove.Place, order.Move);
            Assert.IsNotNull(order.Publish);
            order.Publish.Revision = 1;
            return (board, Physical(k_HostWorld, order.Frame), order.Publish);
        }

        // -------------------------------------------------------------------------- host

        [Test]
        public void Host_PlacedOnce_ThenNeverReadsTheScanAgain()
        {
            var (board, _, reference) = HostPlaced();
            Assert.IsTrue(board.NeedsReading(true, reference, 1), "settling: walls may still complete the reference");
            Assert.IsFalse(board.NeedsReading(true, reference, 6), "placed and settled: the scan is not read any more");
            Assert.AreEqual(BoardMove.None, HostStep(board, k_HostWorld, reference, 6).Move);
        }

        [Test]
        public void Host_FacesAwayFromTheHost()
        {
            var (_, physical, _) = HostPlaced();
            AssertSamePlace(new Pose2(0.8, 0.5, 0), physical);
        }

        [Test]
        public void Host_Settling_MoreWallsCompleteTheReference_BoardDoesNotMove()
        {
            var board = new ColocalisedBoard(k_Height, 5);
            var first = HostStep(board, k_HostWorld, null, 0, walls: 2);
            Assert.AreEqual(2, XpColocalisation.WallCount(first.Publish));

            var later = HostStep(board, k_HostWorld, first.Publish, 2);
            Assert.AreEqual(BoardMove.None, later.Move);
            Assert.AreEqual(4, XpColocalisation.WallCount(later.Publish));

            Assert.IsNull(HostStep(board, k_HostWorld, later.Publish, 3).Publish, "nothing new: nothing published");
        }

        [Test]
        public void Host_Wake_BackOnTheSameSpot_ReferenceUnchanged()
        {
            var (board, physical, reference) = HostPlaced();
            board.Recheck();
            var order = HostStep(board, k_AfterWake, reference, 60, walls: 1);   // Walls not back yet: does not matter.
            Assert.AreEqual(BoardMove.Place, order.Move);
            AssertSamePlace(physical, Physical(k_AfterWake, order.Frame));
            Assert.IsNull(order.Publish, "the host never re-aligns, and the reference is in the table's frame");
        }

        [Test]
        public void Host_Wake_RoomPutBackLate_BoardFollowsItsTable()
        {
            var (board, physical, reference) = HostPlaced();
            board.Recheck();
            // Read too early: the world already moved (k_AfterWake), the box still at its old world pose.
            var early = HostStep(board, k_HostWorld, reference, 60);
            Assert.AreEqual(BoardMove.Place, early.Move);

            var (tables, _) = Seen(k_AfterWake);
            var late = board.Follow(tables);
            Assert.AreEqual(BoardMove.Place, late.Move);
            AssertSamePlace(physical, Physical(k_AfterWake, late.Frame));
            Assert.AreEqual(0.75 + k_Height, late.Y, 1e-9);
        }

        [Test]
        public void Follow_OnlyThePlacedBox_NeverAGuess()
        {
            var fresh = new ColocalisedBoard(k_Height, 5);
            Assert.AreEqual(BoardMove.None, fresh.Follow(Seen(k_HostWorld).tables).Move, "nothing placed");

            var (board, _, _) = HostPlaced();
            Assert.AreEqual(BoardMove.None, board.Follow(Seen(k_AfterWake, id: 9).tables).Move, "another box: left alone");
            board.Recheck();
            Assert.AreEqual(BoardMove.None, board.Follow(Seen(k_AfterWake).tables).Move, "a recheck is pending: it decides");
        }

        // ------------------------------------------------------------------- participant

        [Test]
        public void Guest_AlignsOnTheHost_ThenStops()
        {
            var (_, hostBoard, reference) = HostPlaced();
            var guest = new ColocalisedBoard(k_Height, 5);

            var order = GuestStep(guest, k_GuestWorld, reference);
            Assert.AreEqual(BoardMove.Place, order.Move);
            Assert.AreEqual(ColocalisationStatus.Resolved, order.Report?.Status);
            AssertSamePlace(hostBoard, Physical(k_GuestWorld, order.Frame));

            Assert.IsFalse(guest.NeedsReading(false, reference, 100));
            Assert.AreEqual(BoardMove.None, GuestStep(guest, k_GuestWorld, reference).Move);
        }

        [Test]
        public void Guest_Wake_BackOnTheHostsFrame_EvenWithoutWalls()
        {
            var (_, hostBoard, reference) = HostPlaced();
            var guest = new ColocalisedBoard(k_Height, 5);
            GuestStep(guest, k_GuestWorld, reference);

            guest.Recheck();
            var order = GuestStep(guest, k_AfterWake, reference, walls: 0);
            Assert.AreEqual(BoardMove.Place, order.Move);
            AssertSamePlace(hostBoard, Physical(k_AfterWake, order.Frame));
        }

        [Test]
        public void Guest_Wake_RoomPutBackLate_BoardFollowsTheHostsFrame()
        {
            var (_, hostBoard, reference) = HostPlaced();
            var guest = new ColocalisedBoard(k_Height, 5);
            GuestStep(guest, k_GuestWorld, reference);

            guest.Recheck();
            GuestStep(guest, k_GuestWorld, reference);   // Read too early: the box still at its old world pose.
            var late = guest.Follow(Seen(k_AfterWake).tables);
            Assert.AreEqual(BoardMove.Place, late.Move);
            AssertSamePlace(hostBoard, Physical(k_AfterWake, late.Frame));
        }

        [Test]
        public void Guest_Wake_NewScan_MatchesTheHostAgain()
        {
            var (_, hostBoard, reference) = HostPlaced();
            var guest = new ColocalisedBoard(k_Height, 5);
            GuestStep(guest, k_GuestWorld, reference);

            guest.Recheck();
            var order = GuestStep(guest, k_AfterWake, reference, id: 99);
            Assert.AreEqual(ColocalisationStatus.Resolved, order.Report?.Status);
            AssertSamePlace(hostBoard, Physical(k_AfterWake, order.Frame));
        }

        [Test]
        public void Guest_Wake_NewScan_NoWalls_HiddenNeverGuessed()
        {
            var (_, _, reference) = HostPlaced();
            var guest = new ColocalisedBoard(k_Height, 5);
            GuestStep(guest, k_GuestWorld, reference);

            guest.Recheck();
            var order = GuestStep(guest, k_AfterWake, reference, id: 99, walls: 0);
            Assert.AreEqual(BoardMove.HideNow, order.Move);
            Assert.IsFalse(guest.IsPlaced);
        }

        [Test]
        public void Guest_NewReferenceFromTheHost_MatchesAgain()
        {
            var (_, _, reference) = HostPlaced();
            var guest = new ColocalisedBoard(k_Height, 5);
            GuestStep(guest, k_GuestWorld, reference);

            var republished = reference.Clone();
            republished.Revision = 2;
            Assert.IsTrue(guest.NeedsReading(false, republished, 100));
            Assert.AreEqual(ColocalisationStatus.Resolved, GuestStep(guest, k_GuestWorld, republished).Report?.Status);
        }

        [Test]
        public void Guest_Unaligned_PlacedOnce_AndBackAfterWake()
        {
            var (_, _, reference) = HostPlaced();
            var guest = new ColocalisedBoard(k_Height, 5);

            var blocked = GuestStep(guest, k_GuestWorld, reference, walls: 0);
            Assert.AreEqual(ColocalisationStatus.NotEnoughWalls, blocked.Report?.Status);

            var joined = GuestStep(guest, k_GuestWorld, reference, walls: 0, joinUnaligned: true);
            Assert.AreEqual(BoardMove.Place, joined.Move);
            Assert.IsFalse(guest.IsAligned);
            var physical = Physical(k_GuestWorld, joined.Frame);
            AssertSamePlace(new Pose2(0.8, 0.5, 180), physical);   // Turned to the guest, across the table.
            Assert.AreEqual(BoardMove.None, GuestStep(guest, k_GuestWorld, reference, walls: 0, joinUnaligned: true).Move);

            guest.Recheck();
            var woken = GuestStep(guest, k_AfterWake, reference, walls: 0, joinUnaligned: true);
            AssertSamePlace(physical, Physical(k_AfterWake, woken.Frame));
        }

        [Test]
        public void Guest_JoinedUnaligned_KeepsLooking_AndAlignsWhenTheScanMatches()
        {
            // What broke on the headsets: joined without the host's table, then the scan was never read again -- the
            // board stayed turned to the guest for the whole session, and was republished as such on a takeover.
            var (_, hostBoard, reference) = HostPlaced();
            var guest = new ColocalisedBoard(k_Height, 5);
            GuestStep(guest, k_GuestWorld, reference, walls: 0);
            GuestStep(guest, k_GuestWorld, reference, walls: 0, joinUnaligned: true);
            Assert.IsFalse(guest.IsAligned);

            Assert.IsTrue(guest.NeedsReading(false, reference, 100), "still looking for the host's table");
            var aligned = GuestStep(guest, k_GuestWorld, reference, joinUnaligned: true);   // The walls are in now.
            Assert.AreEqual(BoardMove.Place, aligned.Move);
            Assert.AreEqual(ColocalisationStatus.Resolved, aligned.Report?.Status);
            Assert.IsTrue(guest.IsAligned);
            AssertSamePlace(hostBoard, Physical(k_GuestWorld, aligned.Frame));
            Assert.IsFalse(guest.NeedsReading(false, reference, 101), "aligned: left alone");
        }

        [Test]
        public void Guest_WallsNotLoadedYet_Hidden_ThenAlignsByItself()
        {
            var (_, hostBoard, reference) = HostPlaced();
            var guest = new ColocalisedBoard(k_Height, 5);

            var blocked = GuestStep(guest, k_GuestWorld, reference, walls: 0);
            Assert.AreEqual(ColocalisationStatus.NotEnoughWalls, blocked.Report?.Status);
            Assert.AreNotEqual(BoardMove.Place, blocked.Move);
            Assert.IsTrue(guest.NeedsReading(false, reference, 1), "keeps matching on its own");

            var aligned = GuestStep(guest, k_GuestWorld, reference);
            Assert.AreEqual(BoardMove.Place, aligned.Move);
            Assert.IsTrue(guest.IsAligned);
            AssertSamePlace(hostBoard, Physical(k_GuestWorld, aligned.Frame));
        }

        [Test]
        public void Guest_TableBoxDrawnOff_TheWallsPutTheBoardOnTheHostsSpot()
        {
            var (_, hostBoard, reference) = HostPlaced();
            var guest = new ColocalisedBoard(k_Height, 5);
            var (tables, walls) = Seen(k_GuestWorld);
            var box = tables[0];   // This headset's table box, drawn 7 cm off and 2.5 degrees turned.
            box.X += 0.06;
            box.Z -= 0.04;
            box.Yaw += 2.5;
            tables[0] = box;

            var head = Head(k_GuestWorld, k_GuestSeat);
            var order = guest.Participant(tables, walls, head.x, head.z, k_Reach, reference, false);
            Assert.AreEqual(ColocalisationStatus.Resolved, order.Report?.Status, order.Report?.ToString());
            var physical = Physical(k_GuestWorld, order.Frame);
            Assert.AreEqual(hostBoard.X, physical.X, 0.01, "x");
            Assert.AreEqual(hostBoard.Z, physical.Z, 0.01, "z");
            Assert.AreEqual(0, Angles.Delta(physical.Yaw, hostBoard.Yaw), 0.2, "yaw");
        }

        [Test]
        public void SymmetricRoom_TheFurnitureTellsWhichWayRound()
        {
            // Table in the very centre of the room: the walls read the same both ways round; a cabinet does not.
            var room = new[] { new WallSegment(-3, -2, 3, -2), new(3, -2, 3, 2), new(3, 2, -3, 2), new(-3, 2, -3, -2) };
            var physicalTable = new Pose2(0, 0, 90);
            var cabinet = new Pose2(2.2, 1.4, 0);

            (List<ScannedTable> tables, List<WallSegment> walls, List<ScannedTable> boxes) Scan(Pose2 origin)
            {
                var walls = new List<WallSegment>();
                foreach (var w in room)
                {
                    var (x0, z0) = origin.InverseTransformPoint(w.X0, w.Z0);
                    var (x1, z1) = origin.InverseTransformPoint(w.X1, w.Z1);
                    walls.Add(new WallSegment(x0, z0, x1, z1));
                }
                var t = origin.Relative(physicalTable);
                var c = origin.Relative(cabinet);
                var table = new ScannedTable { Id1 = 7, Id2 = 1, X = t.X, Z = t.Z, Yaw = t.Yaw, SizeA = 1.6, SizeB = 0.8, TopY = 0.75 };
                var tables = new List<ScannedTable> { table };
                var boxes = new List<ScannedTable>
                {
                    table, new() { Id1 = 8, Id2 = 1, X = c.X, Z = c.Z, Yaw = c.Yaw, SizeA = 1.0, SizeB = 0.45, TopY = 1.8 },
                };
                return (tables, walls, boxes);
            }

            var host = Scan(k_HostWorld);
            var head = Head(k_HostWorld, (0, -1.2));
            TableColocaliser.BuildReference(host.tables[0], host.walls, head.x, head.z, out var hostFrame);
            var hostPhysical = Physical(k_HostWorld, hostFrame);
            var guest = Scan(k_GuestWorld);

            var wallsOnly = TableColocaliser.ReferenceIn(host.tables[0], host.walls, hostFrame);
            Assert.AreEqual(ColocalisationStatus.Ambiguous,
                TableColocaliser.Resolve(wallsOnly, guest.tables, guest.walls).Status, "walls alone cannot tell");

            var withFurniture = TableColocaliser.ReferenceIn(host.tables[0], host.walls, hostFrame, host.boxes);
            var result = TableColocaliser.Resolve(withFurniture, guest.tables, guest.walls, guest.boxes);
            Assert.AreEqual(ColocalisationStatus.Resolved, result.Status, result.ToString());
            AssertSamePlace(hostPhysical, Physical(k_GuestWorld, result.Frame));
        }

        [Test]
        public void RoomSignature_SurvivesTheWire()
        {
            var (_, _, reference) = HostPlaced();
            Assert.IsNotNull(reference.Room);
            Assert.Greater(reference.Room.Count, 0);
            Assert.IsTrue(TableProtocol.TryDecodeReference(TableProtocol.EncodeReference(reference), out var decoded));
            Assert.AreEqual(reference.Room.Walls.Count, decoded.Room.Walls.Count);
            Assert.AreEqual(reference.Room.Walls[0].X1, decoded.Room.Walls[0].X1, 1e-3);
        }

        // ---------------------------------------------------------------------- takeover

        [Test]
        public void Takeover_TheNewHostKeepsTheBoardWhereItWas()
        {
            var (_, hostBoard, reference) = HostPlaced();
            var guest = new ColocalisedBoard(k_Height, 5);
            GuestStep(guest, k_GuestWorld, reference);

            guest.Reset(guest.Held);
            var (tables, walls) = Seen(k_GuestWorld);
            var head = Head(k_GuestWorld, k_GuestSeat);
            var order = guest.Host(tables, walls, head.x, head.z, k_Reach, reference, 0);
            Assert.AreEqual(BoardMove.Place, order.Move);
            AssertSamePlace(hostBoard, Physical(k_GuestWorld, order.Frame));
        }

        [Test]
        public void WallCount_CountsSeenDirections()
        {
            Assert.AreEqual(3, XpColocalisation.WallCount(new TableReference { WallDistances = new double[] { 1, 2, 3, -1 } }));
            Assert.AreEqual(0, XpColocalisation.WallCount(null));
        }
    }
}
