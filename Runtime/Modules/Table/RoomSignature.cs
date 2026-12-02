using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Evaveo.MRKit.Table
{
    /// <summary>A scanned box (any furniture), flattened: centre and footprint, in a table frame.</summary>
    public struct RoomBox
    {
        public double X;
        public double Z;
        public double Long;
        public double Short;
    }

    /// <summary>
    /// The host's whole room scan -- every wall and every scanned box -- read in its table frame. A participant reads
    /// its own scan in each candidate frame of the same table and compares: the right reading lays the two rooms on
    /// top of each other, the half-turned one does not (a room is never symmetric about a table once the furniture is
    /// counted). Then the host's walls are fitted onto the participant's (<see cref="Refine"/>): walls are measured by
    /// the headset's depth sensor, to the centimetre, where the table box is drawn by hand -- so the board lands on
    /// the same physical spot with the same heading on every headset, whatever each one's table box says.
    /// </summary>
    public sealed class RoomSignature
    {
        /// <summary>Walls or boxes further than this from the table are left out (another room seen through a door).</summary>
        public const double MaxRange = 12.0;

        /// <summary>A box closer than this to the frame's origin is the table itself: it says nothing about the heading.</summary>
        public const double TableItself = 0.3;

        /// <summary>A wall sample or a box further than this from its counterpart costs this much, no more.</summary>
        public const double Truncation = 0.5;

        /// <summary>Distance between two wall samples, in metres.</summary>
        public const double WallStep = 0.25;

        /// <summary>Two boxes are the same piece of furniture only if both sides agree to this, in metres.</summary>
        public const double BoxSizeTolerance = 0.3;

        /// <summary>Wall fit: a sample further than this from the other scan's walls is left out of the fit.</summary>
        public const double FitInlier = 0.25;

        /// <summary>Wall fit: corrections beyond this are not trusted (the reading itself is wrong).</summary>
        public const double MaxFitShift = 0.35;
        public const double MaxFitTurn = 6.0;

        public readonly List<WallSegment> Walls = new();
        public readonly List<RoomBox> Boxes = new();

        public int Count => Walls.Count + Boxes.Count;

        public RoomSignature Clone()
        {
            var copy = new RoomSignature();
            copy.Walls.AddRange(Walls);
            copy.Boxes.AddRange(Boxes);
            return copy;
        }

        /// <summary>This headset's scan read in <paramref name="frame"/> (a table frame in this headset's world).</summary>
        public static RoomSignature In(Pose2 frame, IReadOnlyList<WallSegment> walls, IReadOnlyList<ScannedTable> boxes)
        {
            var signature = new RoomSignature();
            if (walls != null)
                foreach (var w in walls)
                {
                    if (w.Length < TableGeometry.MinWallLength)
                        continue;
                    var (x0, z0) = frame.InverseTransformPoint(w.X0, w.Z0);
                    var (x1, z1) = frame.InverseTransformPoint(w.X1, w.Z1);
                    if (Math.Min(Math.Sqrt(x0 * x0 + z0 * z0), Math.Sqrt(x1 * x1 + z1 * z1)) > MaxRange)
                        continue;
                    signature.Walls.Add(new WallSegment(x0, z0, x1, z1));
                }
            if (boxes != null)
                foreach (var b in boxes)
                {
                    var (x, z) = frame.InverseTransformPoint(b.X, b.Z);
                    var d = Math.Sqrt(x * x + z * z);
                    if (d < TableItself || d > MaxRange)
                        continue;
                    signature.Boxes.Add(new RoomBox { X = x, Z = z, Long = b.LongSide, Short = b.ShortSide });
                }
            return signature;
        }

        // ------------------------------------------------------------------------------ match

        /// <summary>
        /// How badly two readings of the room disagree, in metres: the mean truncated distance of the wall samples to the
        /// other scan's walls (both ways), and that of the boxes to their counterparts (both ways), averaged -- walls and
        /// furniture weigh the same, however many wall samples there are. Infinite when there is nothing to compare.
        /// </summary>
        public static double Cost(RoomSignature reference, RoomSignature seen)
        {
            double wallSum = 0, wallWeight = 0, boxSum = 0, boxWeight = 0;
            WallTerm(reference.Walls, seen.Walls, ref wallSum, ref wallWeight);
            WallTerm(seen.Walls, reference.Walls, ref wallSum, ref wallWeight);
            BoxTerm(reference.Boxes, seen.Boxes, ref boxSum, ref boxWeight);
            BoxTerm(seen.Boxes, reference.Boxes, ref boxSum, ref boxWeight);
            var hasWalls = reference.Walls.Count > 0 && seen.Walls.Count > 0;
            var hasBoxes = reference.Boxes.Count > 0 && seen.Boxes.Count > 0;
            if (hasWalls && hasBoxes)
                return 0.5 * (wallSum / wallWeight + boxSum / boxWeight);
            if (hasWalls)
                return wallSum / wallWeight;
            if (hasBoxes)
                return boxSum / boxWeight;
            return double.PositiveInfinity;
        }

        static void WallTerm(List<WallSegment> from, List<WallSegment> to, ref double sum, ref double weight)
        {
            foreach (var w in from)
            {
                var samples = Math.Max(2, (int)Math.Ceiling(w.Length / WallStep) + 1);
                for (var i = 0; i < samples; i++)
                {
                    var t = (double)i / (samples - 1);
                    var x = w.X0 + (w.X1 - w.X0) * t;
                    var z = w.Z0 + (w.Z1 - w.Z0) * t;
                    sum += Math.Min(Truncation, Nearest(to, x, z, out _, out _, out _, out _));
                    weight += 1;
                }
            }
        }

        static void BoxTerm(List<RoomBox> from, List<RoomBox> to, ref double sum, ref double weight)
        {
            foreach (var a in from)
            {
                var best = Truncation;
                foreach (var b in to)
                {
                    if (Math.Abs(a.Long - b.Long) > BoxSizeTolerance || Math.Abs(a.Short - b.Short) > BoxSizeTolerance)
                        continue;
                    var d = Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
                    if (d < best)
                        best = d;
                }
                sum += best;
                weight += 1;
            }
        }

        /// <summary>Distance from (x, z) to the closest wall (extended by the corner slack), its closest point and normal.</summary>
        static double Nearest(List<WallSegment> walls, double x, double z, out double qx, out double qz, out double nx,
            out double nz)
        {
            var best = double.PositiveInfinity;
            qx = qz = nx = nz = 0;
            foreach (var w in walls)
            {
                var length = w.Length;
                if (length < 1e-6)
                    continue;
                var ux = (w.X1 - w.X0) / length;
                var uz = (w.Z1 - w.Z0) / length;
                var s = (x - w.X0) * ux + (z - w.Z0) * uz;
                s = Math.Max(-TableGeometry.WallEndSlack, Math.Min(length + TableGeometry.WallEndSlack, s));
                var px = w.X0 + ux * s;
                var pz = w.Z0 + uz * s;
                var d = Math.Sqrt((x - px) * (x - px) + (z - pz) * (z - pz));
                if (d < best)
                {
                    best = d;
                    qx = px;
                    qz = pz;
                    nx = -uz;
                    nz = ux;
                }
            }
            return best;
        }

        // ------------------------------------------------------------------------------ fit

        /// <summary>
        /// The small move of the frame (in the frame's own space) that lays the reference's walls onto the seen ones:
        /// point-to-wall fit, a few iterations. False -- and no move -- when the walls cannot pin both directions (a
        /// single wall, or parallel ones), or when the move is too big to be scan noise.
        /// </summary>
        public static bool Refine(RoomSignature reference, RoomSignature seen, out Pose2 correction)
        {
            correction = Pose2.Identity;
            if (reference.Walls.Count == 0 || seen.Walls.Count == 0)
                return false;

            var samples = new List<(double x, double z)>();
            foreach (var w in reference.Walls)
            {
                var count = Math.Max(2, (int)Math.Ceiling(w.Length / WallStep) + 1);
                for (var i = 0; i < count; i++)
                {
                    var t = (double)i / (count - 1);
                    samples.Add((w.X0 + (w.X1 - w.X0) * t, w.Z0 + (w.Z1 - w.Z0) * t));
                }
            }

            var delta = Pose2.Identity;
            var pinned = false;
            for (var iteration = 0; iteration < 8; iteration++)
            {
                // Normal equations of (theta, tx, tz) for the point-to-wall residuals.
                double a00 = 0, a01 = 0, a02 = 0, a11 = 0, a12 = 0, a22 = 0, b0 = 0, b1 = 0, b2 = 0;
                double nxx = 0, nxz = 0, nzz = 0;
                var inliers = 0;
                foreach (var (sx, sz) in samples)
                {
                    var (px, pz) = delta.TransformPoint(sx, sz);
                    var d = Nearest(seen.Walls, px, pz, out var qx, out var qz, out var nx, out var nz);
                    if (d > FitInlier)
                        continue;
                    inliers++;
                    var e = (px - qx) * nx + (pz - qz) * nz;
                    var j0 = pz * nx - px * nz;   // d(point)/d(theta) = (pz, -px), per radian.
                    a00 += j0 * j0; a01 += j0 * nx; a02 += j0 * nz;
                    a11 += nx * nx; a12 += nx * nz; a22 += nz * nz;
                    b0 -= j0 * e; b1 -= nx * e; b2 -= nz * e;
                    nxx += nx * nx; nxz += nx * nz; nzz += nz * nz;
                }
                if (inliers < 12)
                    return false;

                // Both directions must be pinned: smallest eigenvalue of the normals' spread.
                var trace = nxx + nzz;
                var det = nxx * nzz - nxz * nxz;
                var smallest = trace / 2 - Math.Sqrt(Math.Max(0, trace * trace / 4 - det));
                if (smallest / inliers < 0.1)
                    return false;
                pinned = true;

                const double damping = 1e-6;
                if (!Solve3(a00 + damping, a01, a02, a11 + damping, a12, a22 + damping, b0, b1, b2,
                        out var theta, out var tx, out var tz))
                    return false;
                delta = new Pose2(tx, tz, theta * 180.0 / Math.PI).Compose(delta);
                if (Math.Abs(theta) < 1e-5 && Math.Abs(tx) < 1e-4 && Math.Abs(tz) < 1e-4)
                    break;
            }

            if (!pinned || Math.Sqrt(delta.X * delta.X + delta.Z * delta.Z) > MaxFitShift ||
                Math.Abs(Angles.Delta(delta.Yaw, 0)) > MaxFitTurn)
                return false;
            correction = delta;
            return true;
        }

        /// <summary>Symmetric 3x3 system, Cramer's rule.</summary>
        static bool Solve3(double a00, double a01, double a02, double a11, double a12, double a22, double b0, double b1,
            double b2, out double x0, out double x1, out double x2)
        {
            var det = a00 * (a11 * a22 - a12 * a12) - a01 * (a01 * a22 - a12 * a02) + a02 * (a01 * a12 - a11 * a02);
            x0 = x1 = x2 = 0;
            if (Math.Abs(det) < 1e-12)
                return false;
            x0 = (b0 * (a11 * a22 - a12 * a12) - a01 * (b1 * a22 - a12 * b2) + a02 * (b1 * a12 - a11 * b2)) / det;
            x1 = (a00 * (b1 * a22 - a12 * b2) - b0 * (a01 * a22 - a12 * a02) + a02 * (a01 * b2 - b1 * a02)) / det;
            x2 = (a00 * (a11 * b2 - b1 * a12) - a01 * (a01 * b2 - b1 * a02) + b0 * (a01 * a12 - a11 * a02)) / det;
            return true;
        }

        // ------------------------------------------------------------------------------ wire

        static readonly CultureInfo k_Invariant = CultureInfo.InvariantCulture;

        /// <summary><c>x0,z0,x1,z1;…#x,z,long,short;…</c> (walls, then boxes). No '|'.</summary>
        public string Encode()
        {
            var sb = new StringBuilder(Count * 24);
            for (var i = 0; i < Walls.Count; i++)
            {
                if (i > 0)
                    sb.Append(';');
                var w = Walls[i];
                sb.Append(F(w.X0)).Append(',').Append(F(w.Z0)).Append(',').Append(F(w.X1)).Append(',').Append(F(w.Z1));
            }
            sb.Append('#');
            for (var i = 0; i < Boxes.Count; i++)
            {
                if (i > 0)
                    sb.Append(';');
                var b = Boxes[i];
                sb.Append(F(b.X)).Append(',').Append(F(b.Z)).Append(',').Append(F(b.Long)).Append(',').Append(F(b.Short));
            }
            return sb.ToString();
        }

        public static bool TryDecode(string text, out RoomSignature signature)
        {
            signature = null;
            if (text == null)
                return false;
            var parts = text.Split('#');
            if (parts.Length != 2)
                return false;
            var result = new RoomSignature();
            if (!ReadGroups(parts[0], v => result.Walls.Add(new WallSegment(v[0], v[1], v[2], v[3]))) ||
                !ReadGroups(parts[1], v => result.Boxes.Add(new RoomBox { X = v[0], Z = v[1], Long = v[2], Short = v[3] })))
                return false;
            signature = result;
            return true;
        }

        static bool ReadGroups(string text, Action<double[]> add)
        {
            if (text.Length == 0)
                return true;
            foreach (var group in text.Split(';'))
            {
                var f = group.Split(',');
                if (f.Length != 4)
                    return false;
                var v = new double[4];
                for (var i = 0; i < 4; i++)
                    if (!double.TryParse(f[i], NumberStyles.Float, k_Invariant, out v[i]))
                        return false;
                add(v);
            }
            return true;
        }

        static string F(double value) => value.ToString("0.###", k_Invariant);
    }
}
