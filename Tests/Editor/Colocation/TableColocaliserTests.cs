using Evaveo.MRKit.Net;
using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace Evaveo.MRKit.Table.Tests
{
    public class TableColocaliserTests
    {
        static readonly Pose2 k_BoardInFrame = new(0.12, -0.05, 15);

        /// <summary>Teacher headset at <paramref name="teacherOrigin"/>, sitting at <paramref name="teacherSeat"/> (physical).</summary>
        static (TableReference reference, Pose2 physicalBoard) Teacher(Room room, Pose2 teacherOrigin, (double x, double z) teacherSeat,
            Random noise = null, double positionNoise = 0, double yawNoise = 0)
        {
            var (tables, walls) = room.SeenFrom(teacherOrigin, noise, positionNoise, yawNoise);
            var (vx, vz) = teacherOrigin.InverseTransformPoint(teacherSeat.x, teacherSeat.z);
            var reference = TableColocaliser.BuildReference(tables[0], walls, vx, vz, out var frame);
            reference.Board = k_BoardInFrame;
            var physical = teacherOrigin.Compose(frame.Compose(k_BoardInFrame));
            return (reference, physical);
        }

        static void AssertSamePlace(Pose2 expected, Pose2 actual, double metres, double degrees)
        {
            var distance = Math.Sqrt((expected.X - actual.X) * (expected.X - actual.X) + (expected.Z - actual.Z) * (expected.Z - actual.Z));
            Assert.LessOrEqual(distance, metres, $"board off by {distance:0.000} m: expected {expected}, got {actual}");
            var angle = Math.Abs(Angles.Delta(expected.Yaw, actual.Yaw));
            Assert.LessOrEqual(angle, degrees, $"board turned by {angle:0.0}°: expected {expected}, got {actual}");
        }

        [Test]
        public void Student_FindsTheTeachersBoard_FromAnyOrigin()
        {
            var room = Room.Rectangle(8, 6).WithTable(1.2, -0.7, 0, 1.6, 0.8);
            var (reference, physicalBoard) = Teacher(room, new Pose2(-2, 1, 37), (1.2, -2));

            var random = new Random(1);
            for (var i = 0; i < 50; i++)
            {
                var origin = new Pose2(random.NextDouble() * 6 - 3, random.NextDouble() * 6 - 3, random.NextDouble() * 360);
                var (tables, walls) = room.SeenFrom(origin, random);
                var result = TableColocaliser.Resolve(reference, tables, walls);

                Assert.AreEqual(ColocalisationStatus.Resolved, result.Status, $"origin {origin}: {result}");
                AssertSamePlace(physicalBoard, origin.Compose(result.Board), 0.001, 0.01);
            }
        }

        [Test]
        public void Student_FindsTheTeachersBoard_WithScanNoise()
        {
            var room = Room.Rectangle(9, 7).WithTable(-1.5, 1.1, 8, 1.8, 0.9);
            var random = new Random(7);
            var (reference, physicalBoard) = Teacher(room, new Pose2(3, -1, 200), (-1.5, -0.5), random, 0.04, 1.5);

            for (var i = 0; i < 50; i++)
            {
                var origin = new Pose2(random.NextDouble() * 6 - 3, random.NextDouble() * 6 - 3, random.NextDouble() * 360);
                var (tables, walls) = room.SeenFrom(origin, random, 0.04, 1.5);
                var result = TableColocaliser.Resolve(reference, tables, walls);

                Assert.AreEqual(ColocalisationStatus.Resolved, result.Status, $"origin {origin}: {result}");
                AssertSamePlace(physicalBoard, origin.Compose(result.Board), 0.12, 1.5);
            }
        }

        [Test]
        public void SquareTable_FourHeadings_StillResolved()
        {
            var room = Room.Rectangle(8, 6).WithTable(1.5, 1, 0, 1.2, 1.2);
            var (reference, physicalBoard) = Teacher(room, Pose2.Identity, (0, 1));

            var random = new Random(3);
            for (var i = 0; i < 30; i++)
            {
                var origin = new Pose2(random.NextDouble() * 4, random.NextDouble() * 4, random.NextDouble() * 360);
                var (tables, walls) = room.SeenFrom(origin, random);
                var result = TableColocaliser.Resolve(reference, tables, walls);

                Assert.AreEqual(ColocalisationStatus.Resolved, result.Status, result.ToString());
                AssertSamePlace(physicalBoard, origin.Compose(result.Board), 0.001, 0.01);
            }
        }

        [Test]
        public void Teacher_WalkingRoundTheTable_NeverFlipsTheFrame()
        {
            var room = Room.Rectangle(8, 6).WithTable(1.2, -0.7, 0, 1.6, 0.8);
            var (tables, walls) = room.SeenFrom(new Pose2(0.3, -0.2, 12));
            TableColocaliser.BuildReference(tables[0], walls, 1.2, -2.5, out var first);

            // Now on the opposite side: the viewer rule alone would pick the other half turn.
            TableColocaliser.BuildReference(tables[0], walls, 1.2, 1.5, out var fromOppositeSide);
            TableColocaliser.BuildReference(tables[0], walls, first.Yaw, out var locked);

            Assert.Greater(System.Math.Abs(Angles.Delta(fromOppositeSide.Yaw, first.Yaw)), 170);
            Assert.AreEqual(0, Angles.Delta(locked.Yaw, first.Yaw), 1e-9);
        }

        [Test]
        public void TableInTheMiddleOfASymmetricRoom_IsAmbiguous_NeverGuessed()
        {
            var room = Room.Rectangle(8, 6).WithTable(0.05, -0.05, 0, 1.6, 0.8);
            var (reference, _) = Teacher(room, Pose2.Identity, (0, -2));

            var (tables, walls) = room.SeenFrom(new Pose2(1, 2, 120), new Random(5));
            var result = TableColocaliser.Resolve(reference, tables, walls);

            Assert.AreEqual(ColocalisationStatus.Ambiguous, result.Status, result.ToString());
        }

        [Test]
        public void TwoIdenticalTables_PicksTheTeachersOne()
        {
            var room = Room.Rectangle(10, 7).WithTable(-2.5, 1, 0, 1.6, 0.8).WithTable(2, -1.5, 0, 1.6, 0.8);
            var (reference, physicalBoard) = Teacher(room, Pose2.Identity, (-2.5, -0.5));

            var origin = new Pose2(1, -1, 250);
            var (tables, walls) = room.SeenFrom(origin, new Random(11));
            var result = TableColocaliser.Resolve(reference, tables, walls);

            Assert.AreEqual(ColocalisationStatus.Resolved, result.Status, result.ToString());
            AssertSamePlace(physicalBoard, origin.Compose(result.Board), 0.001, 0.01);
        }

        [Test]
        public void TableOfAnotherSize_IsNoMatch()
        {
            var (reference, _) = Teacher(Room.Rectangle(8, 6).WithTable(1.2, -0.7, 0, 1.6, 0.8), Pose2.Identity, (1.2, -2));

            var studentRoom = Room.Rectangle(8, 6).WithTable(1.2, -0.7, 0, 1.2, 0.6);
            var (tables, walls) = studentRoom.SeenFrom(new Pose2(0.5, 0.5, 90));

            Assert.AreEqual(ColocalisationStatus.NoMatch, TableColocaliser.Resolve(reference, tables, walls).Status);
        }

        [Test]
        public void TableMovedSinceTheStudentsScan_IsNoMatch()
        {
            var (reference, _) = Teacher(Room.Rectangle(8, 6).WithTable(1.2, -0.7, 0, 1.6, 0.8), Pose2.Identity, (1.2, -2));

            var moved = Room.Rectangle(8, 6).WithTable(-2.5, 1.5, 0, 1.6, 0.8);
            var (tables, walls) = moved.SeenFrom(new Pose2(0.5, 0.5, 90));

            Assert.AreEqual(ColocalisationStatus.NoMatch, TableColocaliser.Resolve(reference, tables, walls).Status);
        }

        [Test]
        public void NoWallsScanned_IsNotEnoughWalls()
        {
            var (reference, _) = Teacher(Room.Rectangle(8, 6).WithTable(1.2, -0.7, 0, 1.6, 0.8), Pose2.Identity, (1.2, -2));

            var bare = new Room().WithTable(1.2, -0.7, 0, 1.6, 0.8);
            var (tables, walls) = bare.SeenFrom(Pose2.Identity);

            Assert.AreEqual(ColocalisationStatus.NotEnoughWalls, TableColocaliser.Resolve(reference, tables, walls).Status);
        }

        [Test]
        public void BoardHeight_ComesFromThisHeadsetsOwnTable()
        {
            var room = Room.Rectangle(8, 6).WithTable(1.2, -0.7, 0, 1.6, 0.8);
            var (reference, _) = Teacher(room, Pose2.Identity, (1.2, -2));
            reference.BoardHeight = 0.01;

            // Device origins sit at each wearer's eye height: the same table top reads lower for a taller pupil.
            var (tables, walls) = room.SeenFrom(new Pose2(1, 1, 45), heightOffset: -1.3);
            var result = TableColocaliser.Resolve(reference, tables, walls);

            Assert.AreEqual(0.75 - 1.3 + 0.01, result.BoardY, 1e-9);
        }
    }
}
