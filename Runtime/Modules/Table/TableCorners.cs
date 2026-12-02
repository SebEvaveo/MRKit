using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// The table's heading given by hand: the user pinches the two corners of one edge of the scanned top, and that
    /// edge becomes the board's -Z side (the presenter's side). Every headset pinches the same physical edge, so every
    /// board comes out the same way round -- no wall matching, nothing re-sent, nothing that can flip on its own.
    /// <para>
    /// Corners are numbered in the box's own space (<see cref="Pose2"/> on the box centre, yaw = <see cref="ScannedTable.Yaw"/>,
    /// local +Z along <see cref="ScannedTable.SizeA"/>): bit 0 = side of local X (0: +X), bit 1 = side of local Z (0: +Z).
    /// Two corners are on one edge when they differ by exactly one bit. The order of the two pinches does not matter.
    /// </para>
    /// </summary>
    public static class TableCorners
    {
        /// <summary>The box's own pose (local +Z along <see cref="ScannedTable.SizeA"/>).</summary>
        public static Pose2 Box(ScannedTable table) => new(table.X, table.Z, table.Yaw);

        /// <summary>Corner <paramref name="index"/> (0..3) in the box's own space.</summary>
        public static (double x, double z) Local(ScannedTable table, int index) =>
            ((index & 1) == 0 ? table.SizeB * 0.5 : -table.SizeB * 0.5,
             (index & 2) == 0 ? table.SizeA * 0.5 : -table.SizeA * 0.5);

        /// <summary>Corner <paramref name="index"/> (0..3) in world space (table plane).</summary>
        public static (double x, double z) World(ScannedTable table, int index)
        {
            var (x, z) = Local(table, index);
            return Box(table).TransformPoint(x, z);
        }

        /// <summary>The corner closest to (x, z), if within <paramref name="maxDistance"/> metres.</summary>
        public static bool TryNearest(ScannedTable table, double x, double z, double maxDistance, out int corner)
        {
            corner = -1;
            var best = maxDistance * maxDistance;
            for (var i = 0; i < 4; i++)
            {
                var (cx, cz) = World(table, i);
                var d = (cx - x) * (cx - x) + (cz - z) * (cz - z);
                if (d <= best)
                {
                    best = d;
                    corner = i;
                }
            }
            return corner >= 0;
        }

        /// <summary>True when the two corners share an edge (not the same, not diagonal).</summary>
        public static bool SameEdge(int a, int b)
        {
            var diff = (a ^ b) & 3;
            return diff == 1 || diff == 2;
        }

        /// <summary>
        /// The turn (multiple of 90°) from the box's axis to the board frame whose -Z side is the edge of corners
        /// <paramref name="a"/> and <paramref name="b"/>: the frame's +Z points from that edge to the table centre.
        /// </summary>
        public static bool TryTurn(ScannedTable table, int a, int b, out double turn)
        {
            turn = 0;
            if (!SameEdge(a, b))
                return false;
            var (ax, az) = Local(table, a);
            var (bx, bz) = Local(table, b);
            // Towards the centre (origin) from the edge's middle.
            var dx = -(ax + bx) * 0.5;
            var dz = -(az + bz) * 0.5;
            turn = Angles.Wrap360(Math.Round(Math.Atan2(dx, dz) * 180.0 / Math.PI / 90.0) * 90.0);
            return true;
        }

        /// <summary>The board frame on <paramref name="table"/>, turned by <paramref name="turn"/> from its axis.</summary>
        public static Pose2 Frame(ScannedTable table, double turn) => new(table.X, table.Z, table.Yaw + turn);
    }

    /// <summary>
    /// The headings chosen by hand, kept per scanned table (its trackable id, which a Quest scene anchor keeps from one
    /// launch to the next): the user does not pinch again at every start. A new Space Setup gives new ids, so the
    /// corners are asked again only when the table itself changed.
    /// </summary>
    public sealed class TableHeadingMemory
    {
        readonly Dictionary<(ulong, ulong), double> m_Turns = new();

        public int Count => m_Turns.Count;

        public bool TryGet(ScannedTable table, out double turn)
        {
            turn = 0;
            return table.HasId && m_Turns.TryGetValue((table.Id1, table.Id2), out turn);
        }

        /// <summary>False for a table without an id (nothing to find it again by): the heading is then not kept.</summary>
        public bool Set(ScannedTable table, double turn)
        {
            if (!table.HasId)
                return false;
            m_Turns[(table.Id1, table.Id2)] = Angles.Wrap360(turn);
            return true;
        }

        public bool Forget(ScannedTable table) => table.HasId && m_Turns.Remove((table.Id1, table.Id2));

        /// <summary><c>id1:id2:turn;…</c>, invariant numbers.</summary>
        public string Encode()
        {
            var text = new StringBuilder();
            foreach (var pair in m_Turns)
            {
                if (text.Length > 0)
                    text.Append(';');
                text.Append(pair.Key.Item1.ToString(CultureInfo.InvariantCulture)).Append(':')
                    .Append(pair.Key.Item2.ToString(CultureInfo.InvariantCulture)).Append(':')
                    .Append(pair.Value.ToString("0.###", CultureInfo.InvariantCulture));
            }
            return text.ToString();
        }

        /// <summary>Reads <see cref="Encode"/>; malformed entries are skipped.</summary>
        public static TableHeadingMemory Decode(string text)
        {
            var memory = new TableHeadingMemory();
            if (string.IsNullOrEmpty(text))
                return memory;
            foreach (var entry in text.Split(';'))
            {
                var f = entry.Split(':');
                if (f.Length == 3 &&
                    ulong.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id1) &&
                    ulong.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id2) &&
                    double.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var turn) &&
                    (id1 != 0 || id2 != 0))
                    memory.m_Turns[(id1, id2)] = Angles.Wrap360(turn);
            }
            return memory;
        }
    }
}
