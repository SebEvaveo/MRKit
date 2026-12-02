using System.Collections.Generic;
using NUnit.Framework;

namespace Evaveo.MRKit.Table.Tests
{
    /// <summary>
    /// A headset sleeps and wakes: Quest relocalises and its Device origin moves and turns. The scanned table
    /// is a trackable, the runtime moves it with the room, so a board held on the table must land back on the
    /// same physical spot with the same heading -- a board held in world space does not.
    /// </summary>
    public class TableLockTests
    {
        static readonly Pose2 k_BeforeSleep = new(0.3, -0.2, 10);
        static readonly Pose2 k_AfterWake = new(-1.4, 0.9, 97);   // Far and turned: nothing "nearby" survives.

        static Room Classroom() => Room.Rectangle(6, 4)
            .WithTable(0.4, 0.2, 0, 1.6, 0.8)
            .WithTable(-1.8, 0.2, 0, 1.6, 0.8);   // Same size, the one a position guess would also take.

        static List<ScannedTable> Seen(Room room, Pose2 origin, bool ids = true)
        {
            var tables = room.SeenFrom(origin).tables;
            for (var i = 0; i < tables.Count; i++)
            {
                var t = tables[i];
                t.Id1 = ids ? (ulong)(i + 1) : (ulong)(i + 100);   // A rescan gives new trackables.
                t.Id2 = 7;
                tables[i] = t;
            }
            return tables;
        }

        static Pose2 Physical(Pose2 origin, Pose2 world) => origin.Compose(world);

        static void AssertSamePhysical(Pose2 expected, Pose2 actual)
        {
            Assert.That(actual.X, Is.EqualTo(expected.X).Within(1e-6), "x");
            Assert.That(actual.Z, Is.EqualTo(expected.Z).Within(1e-6), "z");
            Assert.That(Angles.Delta(actual.Yaw, expected.Yaw), Is.EqualTo(0).Within(1e-6), "yaw");
        }

        [Test]
        public void SameTable_AfterWake_SamePhysicalFrame()
        {
            var room = Classroom();
            var before = Seen(room, k_BeforeSleep);
            var chosen = new Pose2(before[0].X, before[0].Z, before[0].Yaw + 33);   // Any heading on the table.
            var lockOn = TableLock.On(before[0], chosen);

            var after = Seen(room, k_AfterWake);
            Assert.IsTrue(lockOn.TryFollow(after, out var table, out var frame));
            Assert.AreEqual(after[0].Id1, table.Id1);
            AssertSamePhysical(Physical(k_BeforeSleep, chosen), Physical(k_AfterWake, frame));
        }

        [Test]
        public void SameTable_IsFoundByIdEvenWhenAnotherOneSitsOnTheOldPosition()
        {
            var room = Classroom();
            var before = Seen(room, k_BeforeSleep);
            var lockOn = TableLock.On(before[0], new Pose2(before[0].X, before[0].Z, before[0].Yaw));

            // World moved by exactly the gap between the tables: the other table now sits where this one was.
            var shifted = new Pose2(k_BeforeSleep.X - 2.2, k_BeforeSleep.Z, k_BeforeSleep.Yaw);
            var after = Seen(room, shifted);
            Assert.IsTrue(lockOn.TryFollow(after, out var table, out _));
            Assert.AreEqual(1UL, table.Id1);
        }

        [Test]
        public void NewScan_SameSizeTable_AxesSwapped_SameHeading()
        {
            var room = Room.Rectangle(6, 4).WithTable(0.4, 0.2, 0, 1.6, 0.8);
            var before = Seen(room, k_BeforeSleep);
            var chosen = new Pose2(before[0].X, before[0].Z, before[0].Yaw + 33);
            var lockOn = TableLock.On(before[0], chosen);

            // Rescanned: new id, and the new box reports its sides the other way round.
            var after = Seen(room, k_AfterWake, ids: false);
            var t = after[0];
            (t.SizeA, t.SizeB) = (t.SizeB, t.SizeA);
            t.Yaw += 90;
            after[0] = t;

            Assert.IsTrue(lockOn.TryFollow(after, out _, out var frame));
            var expected = Physical(k_BeforeSleep, chosen);
            var actual = Physical(k_AfterWake, frame);
            Assert.That(actual.X, Is.EqualTo(expected.X).Within(1e-6));
            Assert.That(actual.Z, Is.EqualTo(expected.Z).Within(1e-6));
            // A half turn of the box cannot be told from its size: the heading is kept up to that.
            Assert.That(Angles.Delta(actual.Yaw, expected.Yaw) % 180, Is.EqualTo(0).Within(1e-6));
        }

        [Test]
        public void SameBoxOnly_NoGuessOnANewScan()
        {
            var room = Room.Rectangle(6, 4).WithTable(0.4, 0.2, 0, 1.6, 0.8);
            var before = Seen(room, k_BeforeSleep);
            var lockOn = TableLock.On(before[0], new Pose2(before[0].X, before[0].Z, before[0].Yaw));

            Assert.IsFalse(lockOn.TryFollow(Seen(room, k_AfterWake, ids: false), out _, out _, sameBoxOnly: true));
            Assert.IsTrue(lockOn.TryFollow(Seen(room, k_AfterWake), out _, out _, sameBoxOnly: true));
        }

        [Test]
        public void NoTableOfThatIdOrSize_NotFound()
        {
            var before = Seen(Room.Rectangle(6, 4).WithTable(0, 0, 0, 1.6, 0.8), k_BeforeSleep);
            var lockOn = TableLock.On(before[0], new Pose2(before[0].X, before[0].Z, 0));

            var after = Seen(Room.Rectangle(6, 4).WithTable(0, 0, 0, 0.9, 0.6), k_AfterWake, ids: false);
            Assert.IsFalse(lockOn.TryFollow(after, out _, out _));
            Assert.IsFalse(lockOn.TryFollow(new List<ScannedTable>(), out _, out _));
        }
    }
}
