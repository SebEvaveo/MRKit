using System;
using System.Collections.Generic;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// A board frame held on a scanned table instead of in world space.
    /// <para>
    /// A world pose goes stale when the headset sleeps and wakes (or is recentred): Quest relocalises, the
    /// Device origin moves and turns, and only the trackables -- the scanned boxes and planes -- are moved back
    /// onto the room by the runtime. So the frame is kept as "this table, turned by this much from its own
    /// axis" and read back from the table each time: wherever the world went, it lands on the same physical
    /// spot with the same heading. Needs no walls and nothing from the other headsets.
    /// </para>
    /// <para>
    /// The table is found again by its trackable id. Without it (rescanned room: new trackables) the closest
    /// table of the same size is taken, its sides matched to the old ones; a half turn of the box cannot be
    /// told from its size there.
    /// </para>
    /// </summary>
    public sealed class TableLock
    {
        ulong m_Id1;
        ulong m_Id2;
        bool m_HasId;
        double m_SizeA;
        double m_SizeB;
        double m_X;
        double m_Z;
        Pose2 m_OnTable;   // The frame in the box's own space: the wall fit may put it a few cm off the box centre.

        TableLock() { }

        /// <summary>Holds <paramref name="frame"/> (on the table, any heading) on <paramref name="table"/>.</summary>
        public static TableLock On(ScannedTable table, Pose2 frame)
        {
            var held = new TableLock();
            held.Take(table, frame);
            return held;
        }

        /// <summary>
        /// The table in this scan and the held frame on it, in this headset's current world space.
        /// <paramref name="sameBoxOnly"/>: only the very box it was held on (same trackable id), no same-size guess.
        /// </summary>
        public bool TryFollow(IReadOnlyList<ScannedTable> tables, out ScannedTable table, out Pose2 frame,
            bool sameBoxOnly = false)
        {
            frame = default;
            if (!TryFind(tables, sameBoxOnly, out table, out var turn))
                return false;
            frame = new Pose2(table.X, table.Z, table.Yaw + turn).Compose(m_OnTable);
            Take(table, frame);   // The new box (rescan) and where it is now become the reference.
            return true;
        }

        void Take(ScannedTable table, Pose2 frame)
        {
            m_Id1 = table.Id1;
            m_Id2 = table.Id2;
            m_HasId = table.HasId;
            m_SizeA = table.SizeA;
            m_SizeB = table.SizeB;
            m_X = table.X;
            m_Z = table.Z;
            m_OnTable = new Pose2(table.X, table.Z, table.Yaw).Relative(frame);
        }

        /// <summary><paramref name="turn"/>: what the found box's axis is turned by from the held one's (rescan).</summary>
        bool TryFind(IReadOnlyList<ScannedTable> tables, bool sameBoxOnly, out ScannedTable found, out double turn)
        {
            found = default;
            turn = 0;
            if (tables == null)
                return false;

            if (m_HasId)
                foreach (var t in tables)
                    if (t.Id1 == m_Id1 && t.Id2 == m_Id2)
                    {
                        found = t;
                        return true;
                    }
            if (sameBoxOnly)
                return false;

            var best = double.MaxValue;
            foreach (var t in tables)
            {
                double candidateTurn;
                if (SameSize(t.SizeA, t.SizeB))
                    candidateTurn = 0;
                else if (SameSize(t.SizeB, t.SizeA))
                    candidateTurn = -90;   // Its first side is the held box's second one.
                else
                    continue;
                var d = (t.X - m_X) * (t.X - m_X) + (t.Z - m_Z) * (t.Z - m_Z);
                if (d < best)
                {
                    best = d;
                    found = t;
                    turn = candidateTurn;
                }
            }
            return best < double.MaxValue;
        }

        bool SameSize(double a, double b) =>
            Math.Abs(a - m_SizeA) <= TableGeometry.SizeTolerance && Math.Abs(b - m_SizeB) <= TableGeometry.SizeTolerance;
    }
}
