using System;
using System.Collections.Generic;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// The scanned table under a board, measured along the board's own axes (the board is yawed to its table, not to
    /// the world): lets an XP size its board to the real table top, or put things on its edges. Pure, same conventions
    /// as <see cref="Pose2"/>.
    /// </summary>
    public static class TableFit
    {
        /// <summary>
        /// The table whose top centre is nearest the board point (x, y, z): within <paramref name="maxFlat"/> on the
        /// floor plane and <paramref name="maxRise"/> in height. <paramref name="width"/> runs along the board's right,
        /// <paramref name="depth"/> along its forward (<paramref name="boardYaw"/>, degrees, 0 = +Z, 90 = +X).
        /// </summary>
        public static bool TryUnder(IReadOnlyList<ScannedTable> tables, double x, double y, double z, double boardYaw,
            out double width, out double depth, double maxFlat = 0.3, double maxRise = 0.08) =>
            TryUnder(tables, x, y, z, boardYaw, out width, out depth, out _, out _, maxFlat, maxRise);

        /// <summary>
        /// Same, plus where the table's top centre is from the board point, in metres along the board's right
        /// (<paramref name="right"/>) and forward (<paramref name="forward"/>): a board is rarely put exactly in the middle.
        /// </summary>
        public static bool TryUnder(IReadOnlyList<ScannedTable> tables, double x, double y, double z, double boardYaw,
            out double width, out double depth, out double right, out double forward, double maxFlat = 0.3,
            double maxRise = 0.08)
        {
            width = depth = right = forward = 0;
            var found = false;
            var best = maxFlat;
            if (tables == null)
                return false;
            var yaw = boardYaw * Math.PI / 180.0;
            var sin = Math.Sin(yaw);
            var cos = Math.Cos(yaw);
            foreach (var t in tables)
            {
                var flat = Math.Sqrt((t.X - x) * (t.X - x) + (t.Z - z) * (t.Z - z));
                if (Math.Abs(t.TopY - y) > maxRise || flat >= best)
                    continue;
                best = flat;
                found = true;
                var turn = (boardYaw - t.Yaw) * Math.PI / 180.0;
                var c = Math.Abs(Math.Cos(turn));
                var s = Math.Abs(Math.Sin(turn));
                depth = c * t.SizeA + s * t.SizeB;
                width = s * t.SizeA + c * t.SizeB;
                // Board axes: forward = (sin yaw, cos yaw), right = (cos yaw, -sin yaw) on (x, z).
                var dx = t.X - x;
                var dz = t.Z - z;
                forward = dx * sin + dz * cos;
                right = dx * cos - dz * sin;
            }
            return found;
        }
    }

    /// <summary>
    /// One edge of a rectangular table top, in a board's frame (x = right, z = forward): its middle, its outward
    /// direction (towards whoever stands there) and its length. Pure.
    /// </summary>
    public struct TableEdgeSpot
    {
        public double X, Z;
        public double OutX, OutZ;
        public double Length;
    }

    public static class TableEdge
    {
        /// <summary>
        /// The edge of the table top (centre <paramref name="cx"/>, <paramref name="cz"/>, size <paramref name="width"/>
        /// along x, <paramref name="depth"/> along z) the head (<paramref name="hx"/>, <paramref name="hz"/>) stands
        /// beyond the most: the one facing the viewer. A head inside the footprint gets the nearest edge.
        /// </summary>
        public static TableEdgeSpot Facing(double cx, double cz, double width, double depth, double hx, double hz)
        {
            var hw = width * 0.5;
            var hd = depth * 0.5;
            var best = new TableEdgeSpot();
            var bestScore = double.NegativeInfinity;
            void Try(double ex, double ez, double ox, double oz, double length)
            {
                var score = (hx - ex) * ox + (hz - ez) * oz;   // how far past this edge the head is
                if (score <= bestScore)
                    return;
                bestScore = score;
                best = new TableEdgeSpot { X = ex, Z = ez, OutX = ox, OutZ = oz, Length = length };
            }
            Try(cx, cz - hd, 0, -1, width);   // near (−forward)
            Try(cx, cz + hd, 0, 1, width);    // far
            Try(cx - hw, cz, -1, 0, depth);   // left
            Try(cx + hw, cz, 1, 0, depth);    // right
            return best;
        }

        /// <summary>
        /// <paramref name="edge"/> brought towards the board (footprint ±<paramref name="halfX"/>, ±<paramref name="halfZ"/>
        /// around the origin): never more than <paramref name="gap"/> past the board's own edge on that side (a large
        /// table keeps things close to the board), and centred on the board along the edge. Kept on the table when the
        /// table edge is nearer.
        /// </summary>
        public static TableEdgeSpot TowardBoard(TableEdgeSpot edge, double halfX, double halfZ, double gap)
        {
            var sideEdge = Math.Abs(edge.OutX) > 0.5;
            var at = edge.X * edge.OutX + edge.Z * edge.OutZ;          // how far out the edge is
            var limit = (sideEdge ? halfX : halfZ) + gap;
            var shift = Math.Min(at, limit) - at;
            edge.X += edge.OutX * shift;
            edge.Z += edge.OutZ * shift;
            if (sideEdge)
                edge.Z = 0;
            else
                edge.X = 0;
            return edge;
        }

        /// <summary>
        /// A point on <paramref name="edge"/>: <paramref name="along"/> metres to the right of its middle as seen by the
        /// viewer standing outside (clamped to the edge), <paramref name="outset"/> metres beyond it (negative: on the top).
        /// </summary>
        public static void Point(TableEdgeSpot edge, double along, double outset, out double x, out double z)
        {
            // The viewer faces inwards, f = −out; their right is (f.z, −f.x) = (−out.z, out.x).
            var rx = -edge.OutZ;
            var rz = edge.OutX;
            var half = edge.Length * 0.5;
            var a = Math.Max(-half, Math.Min(half, along));
            x = edge.X + rx * a + edge.OutX * outset;
            z = edge.Z + rz * a + edge.OutZ * outset;
        }
    }
}
