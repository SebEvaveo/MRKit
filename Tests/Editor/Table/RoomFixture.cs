using System;
using System.Collections.Generic;

namespace Evaveo.MRKit.Table.Tests
{
    /// <summary>
    /// One physical classroom, scanned by several headsets: each sees it in its own world space
    /// (a Device origin with an arbitrary position and heading), with a bit of scan noise, and its
    /// table box may report its axes in any order. Whatever the headset, the board must land on the
    /// same physical spot with the same heading as on the teacher's headset.
    /// </summary>
    public sealed class Room
    {
        public readonly List<WallSegment> Walls = new();
        public readonly List<ScannedTable> Tables = new();

        /// <summary>Rectangular room centred on the physical origin.</summary>
        public static Room Rectangle(double width, double depth)
        {
            var room = new Room();
            double x = width / 2, z = depth / 2;
            room.Walls.Add(new WallSegment(-x, -z, x, -z));
            room.Walls.Add(new WallSegment(x, -z, x, z));
            room.Walls.Add(new WallSegment(x, z, -x, z));
            room.Walls.Add(new WallSegment(-x, z, -x, -z));
            return room;
        }

        public Room WithTable(double x, double z, double yaw, double sizeA, double sizeB)
        {
            Tables.Add(new ScannedTable { X = x, Z = z, Yaw = yaw, SizeA = sizeA, SizeB = sizeB, TopY = 0.75 });
            return this;
        }

        /// <summary>
        /// This room as seen by a headset whose world is <paramref name="origin"/> (physical pose of
        /// its world origin), with noise, and with box axes reported in a scrambled order.
        /// </summary>
        public (List<ScannedTable> tables, List<WallSegment> walls) SeenFrom(Pose2 origin, Random noise = null,
            double positionNoise = 0, double yawNoise = 0, double heightOffset = 0)
        {
            double N(double amplitude) => noise == null ? 0 : (noise.NextDouble() * 2 - 1) * amplitude;

            var walls = new List<WallSegment>();
            foreach (var w in Walls)
            {
                var (x0, z0) = origin.InverseTransformPoint(w.X0, w.Z0);
                var (x1, z1) = origin.InverseTransformPoint(w.X1, w.Z1);
                walls.Add(new WallSegment(x0 + N(positionNoise), z0 + N(positionNoise), x1 + N(positionNoise), z1 + N(positionNoise)));
            }

            var tables = new List<ScannedTable>();
            foreach (var t in Tables)
            {
                var local = origin.Relative(new Pose2(t.X, t.Z, t.Yaw));
                var swap = noise != null && noise.Next(2) == 0;
                var half = noise != null && noise.Next(2) == 0;
                tables.Add(new ScannedTable
                {
                    X = local.X + N(positionNoise),
                    Z = local.Z + N(positionNoise),
                    // The same box, read with its axes in another order or turned by half a turn.
                    Yaw = local.Yaw + (swap ? 90 : 0) + (half ? 180 : 0) + N(yawNoise),
                    SizeA = (swap ? t.SizeB : t.SizeA) + N(positionNoise),
                    SizeB = (swap ? t.SizeA : t.SizeB) + N(positionNoise),
                    TopY = t.TopY + heightOffset,
                });
            }
            return (tables, walls);
        }
    }
}
