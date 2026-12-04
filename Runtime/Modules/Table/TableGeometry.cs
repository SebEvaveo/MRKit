using System;
using System.Collections.Generic;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// A pose on the horizontal plane: position (X, Z) and yaw in degrees, with Unity's conventions
    /// (yaw turns about +Y, yaw 0 faces +Z, yaw 90 faces +X). Everything that has to agree between
    /// headsets lives on the table plane; heights come from each headset's own scan.
    /// </summary>
    public readonly struct Pose2
    {
        public readonly double X;
        public readonly double Z;
        public readonly double Yaw;

        public Pose2(double x, double z, double yaw)
        {
            X = x;
            Z = z;
            Yaw = Angles.Wrap360(yaw);
        }

        public static readonly Pose2 Identity = new(0, 0, 0);

        /// <summary>A point given in this pose's local space, in the parent space.</summary>
        public (double x, double z) TransformPoint(double localX, double localZ)
        {
            var r = Angles.Rad(Yaw);
            var c = Math.Cos(r);
            var s = Math.Sin(r);
            return (X + localX * c + localZ * s, Z - localX * s + localZ * c);
        }

        /// <summary>A point given in the parent space, in this pose's local space.</summary>
        public (double x, double z) InverseTransformPoint(double x, double z)
        {
            var r = Angles.Rad(Yaw);
            var c = Math.Cos(r);
            var s = Math.Sin(r);
            var dx = x - X;
            var dz = z - Z;
            return (dx * c - dz * s, dx * s + dz * c);
        }

        /// <summary>This pose composed with a pose expressed in its local space.</summary>
        public Pose2 Compose(Pose2 local)
        {
            var (x, z) = TransformPoint(local.X, local.Z);
            return new Pose2(x, z, Yaw + local.Yaw);
        }

        /// <summary><paramref name="world"/> expressed in this pose's local space.</summary>
        public Pose2 Relative(Pose2 world)
        {
            var (x, z) = InverseTransformPoint(world.X, world.Z);
            return new Pose2(x, z, world.Yaw - Yaw);
        }

        /// <summary>Unit direction of local +X (right) in the parent space.</summary>
        public (double x, double z) Right => (Math.Cos(Angles.Rad(Yaw)), -Math.Sin(Angles.Rad(Yaw)));

        /// <summary>Unit direction of local +Z (forward) in the parent space.</summary>
        public (double x, double z) Forward => (Math.Sin(Angles.Rad(Yaw)), Math.Cos(Angles.Rad(Yaw)));

        public override string ToString() => $"({X:0.000}, {Z:0.000}, {Yaw:0.0}°)";
    }

    public static class Angles
    {
        public static double Rad(double degrees) => degrees * Math.PI / 180.0;

        public static double Wrap360(double degrees)
        {
            var d = degrees % 360.0;
            return d < 0 ? d + 360.0 : d;
        }

        /// <summary>Signed difference a - b in (-180, 180].</summary>
        public static double Delta(double a, double b)
        {
            var d = Wrap360(a - b);
            return d > 180.0 ? d - 360.0 : d;
        }
    }

    /// <summary>A scanned table top, flattened: centre, axis of its first side, both side lengths.</summary>
    public struct ScannedTable
    {
        public double X;
        public double Z;

        /// <summary>Yaw of the direction along <see cref="SizeA"/>.</summary>
        public double Yaw;

        public double SizeA;
        public double SizeB;

        /// <summary>Top height, in this headset's own world space (never compared between headsets).</summary>
        public double TopY;

        /// <summary>
        /// The scanned box's trackable id (both halves 0 = unknown). Same box, same id, across a wake or a
        /// recentre on this headset; a new Space Setup gives new ones. Never compared between headsets.
        /// </summary>
        public ulong Id1;
        public ulong Id2;

        public bool HasId => Id1 != 0 || Id2 != 0;

        public double LongSide => Math.Max(SizeA, SizeB);
        public double ShortSide => Math.Min(SizeA, SizeB);
    }

    /// <summary>A scanned wall, flattened to its footprint on the floor.</summary>
    public struct WallSegment
    {
        public double X0, Z0, X1, Z1;

        public WallSegment(double x0, double z0, double x1, double z1)
        {
            X0 = x0;
            Z0 = z0;
            X1 = x1;
            Z1 = z1;
        }

        public double Length => Math.Sqrt((X1 - X0) * (X1 - X0) + (Z1 - Z0) * (Z1 - Z0));

        /// <summary>Yaw of the wall's direction (0..180: a wall has no front).</summary>
        public double Yaw => Angles.Wrap360(Math.Atan2(X1 - X0, Z1 - Z0) * 180.0 / Math.PI) % 180.0;
    }

    /// <summary>
    /// The geometry both roles compute from their own scan: candidate table frames, the room's wall
    /// grid, and the distance from the table to the walls in the four directions of a frame.
    /// <para>
    /// A table frame sits at the table top centre, its +Z across the table (short side) and +X along
    /// it, like the board of <c>TablePlacement</c>. A rectangle gives two candidate frames (half a turn
    /// apart), a near-square top four: the box alone cannot tell which side is the front, the walls can.
    /// </para>
    /// </summary>
    public static class TableGeometry
    {
        /// <summary>Long side / short side under this ratio: the top is treated as square (4 headings).</summary>
        public const double SquareRatio = 1.15;

        /// <summary>Two tops this close in both sides are the same table (scans differ by a few cm).</summary>
        public const double SizeTolerance = 0.15;

        /// <summary>
        /// A box axis further than this from the teacher's table heading (read through the walls) is
        /// not that table: the walls are then ignored for the heading and the box is used as it is.
        /// </summary>
        public const double MaxHeadingDisagreement = 10.0;

        /// <summary>Walls shorter than this are ignored (door frames, scan scraps).</summary>
        public const double MinWallLength = 0.5;

        /// <summary>A ray passing this far beyond a wall's end still counts as hitting it (scans leave gaps at corners).</summary>
        public const double WallEndSlack = 0.25;

        public static bool IsSquare(ScannedTable table) => table.LongSide < table.ShortSide * SquareRatio;

        /// <summary>
        /// The same scan, as seen by a headset whose world origin sits at <paramref name="origin"/> in this
        /// one's world. Used to stand in for other headsets (Editor, tests).
        /// </summary>
        public static void Reframe(Pose2 origin, IReadOnlyList<ScannedTable> tables, IReadOnlyList<WallSegment> walls,
            List<ScannedTable> tablesOut, List<WallSegment> wallsOut)
        {
            tablesOut.Clear();
            wallsOut.Clear();
            foreach (var t in tables)
            {
                var local = origin.Relative(new Pose2(t.X, t.Z, t.Yaw));
                var moved = t;
                moved.X = local.X;
                moved.Z = local.Z;
                moved.Yaw = local.Yaw;
                tablesOut.Add(moved);
            }
            foreach (var w in walls)
            {
                var (x0, z0) = origin.InverseTransformPoint(w.X0, w.Z0);
                var (x1, z1) = origin.InverseTransformPoint(w.X1, w.Z1);
                wallsOut.Add(new WallSegment(x0, z0, x1, z1));
            }
        }

        /// <summary>
        /// Main direction of the walls, modulo 90° (a classroom is assumed mostly rectangular), as a
        /// length-weighted circular mean. Null when there is no usable wall.
        /// </summary>
        public static double? RoomGridYaw(IReadOnlyList<WallSegment> walls)
        {
            double sx = 0, sz = 0;
            foreach (var w in walls)
            {
                var length = w.Length;
                if (length < MinWallLength)
                    continue;
                var a = Angles.Rad(w.Yaw * 4.0);
                sx += Math.Cos(a) * length;
                sz += Math.Sin(a) * length;
            }

            if (sx * sx + sz * sz < 1e-6)
                return null;
            return Angles.Wrap360(Math.Atan2(sz, sx) * 180.0 / Math.PI / 4.0) % 90.0;
        }

        /// <summary>Yaw of the table's +Z (across it, i.e. along the short side), as the box reports it.</summary>
        public static double RawAcrossYaw(ScannedTable table) =>
            Angles.Wrap360(table.SizeA <= table.SizeB ? table.Yaw : table.Yaw + 90.0);

        /// <summary>The biggest table top within <paramref name="reach"/> of (x, z), if any.</summary>
        public static bool BiggestInReach(IReadOnlyList<ScannedTable> tables, double x, double z, double reach,
            out ScannedTable table)
        {
            table = default;
            var bestArea = 0.0;
            foreach (var t in tables)
            {
                var dx = t.X - x;
                var dz = t.Z - z;
                if (dx * dx + dz * dz > reach * reach)
                    continue;
                var area = t.SizeA * t.SizeB;
                if (area > bestArea)
                {
                    bestArea = area;
                    table = t;
                }
            }
            return bestArea > 0;
        }

        /// <summary>Heading of the table relative to the wall grid, in (-45, 45]; NaN without walls.</summary>
        public static double OffsetFromGrid(double acrossYaw, double? gridYaw)
        {
            if (gridYaw is not { } grid)
                return double.NaN;
            var delta = Angles.Delta(acrossYaw, grid);
            return delta - Math.Round(delta / 90.0) * 90.0;
        }

        /// <summary>
        /// Yaw of the table's +Z. With the teacher's <paramref name="offsetFromGrid"/>, it is rebuilt from
        /// this headset's walls: the box's own axis wobbles by a degree or two between scans, the walls
        /// much less, and every headset then shares the teacher's heading exactly. The box axis only
        /// picks which quarter turn.
        /// </summary>
        public static double AcrossYaw(ScannedTable table, double? gridYaw, double offsetFromGrid = double.NaN)
        {
            var across = RawAcrossYaw(table);
            if (gridYaw is not { } grid || double.IsNaN(offsetFromGrid))
                return across;

            var target = grid + offsetFromGrid;
            var delta = Angles.Delta(across, target);
            var quarter = Math.Round(delta / 90.0) * 90.0;
            if (Math.Abs(delta - quarter) > MaxHeadingDisagreement)
                return across;
            return Angles.Wrap360(target + quarter);
        }

        /// <summary>Every frame the table could be read as: 2 for a rectangle, 4 for a near-square top.</summary>
        public static IEnumerable<Pose2> CandidateFrames(ScannedTable table, double? gridYaw, double offsetFromGrid = double.NaN)
        {
            var across = AcrossYaw(table, gridYaw, offsetFromGrid);
            var step = IsSquare(table) ? 90.0 : 180.0;
            for (var turn = 0.0; turn < 360.0; turn += step)
                yield return new Pose2(table.X, table.Z, across + turn);
        }

        /// <summary>
        /// Distance from the frame's origin to the nearest wall along +X, -X, +Z, -Z of the frame
        /// (in that order); negative when no wall is hit that way.
        /// </summary>
        public static double[] WallDistances(Pose2 frame, IReadOnlyList<WallSegment> walls)
        {
            var right = frame.Right;
            var forward = frame.Forward;
            return new[]
            {
                Raycast(frame.X, frame.Z, right.x, right.z, walls),
                Raycast(frame.X, frame.Z, -right.x, -right.z, walls),
                Raycast(frame.X, frame.Z, forward.x, forward.z, walls),
                Raycast(frame.X, frame.Z, -forward.x, -forward.z, walls),
            };
        }

        static double Raycast(double ox, double oz, double dx, double dz, IReadOnlyList<WallSegment> walls)
        {
            var best = double.MaxValue;
            foreach (var w in walls)
            {
                var length = w.Length;
                if (length < MinWallLength)
                    continue;

                // Segment extended by the slack at both ends: a + s e, s in [0, 1].
                var ux = (w.X1 - w.X0) / length;
                var uz = (w.Z1 - w.Z0) / length;
                var ax = w.X0 - ux * WallEndSlack;
                var az = w.Z0 - uz * WallEndSlack;
                var ex = ux * (length + 2 * WallEndSlack);
                var ez = uz * (length + 2 * WallEndSlack);

                // Solve o + t d = a + s e.
                var denominator = dx * ez - dz * ex;
                if (Math.Abs(denominator) < 1e-9)
                    continue;   // Parallel to the ray.
                var qx = ax - ox;
                var qz = az - oz;
                var t = (qx * ez - qz * ex) / denominator;
                var s = (qx * dz - qz * dx) / denominator;
                if (t > 0.05 && s >= 0 && s <= 1 && t < best)
                    best = t;
            }
            return best == double.MaxValue ? -1 : best;
        }
    }
}
