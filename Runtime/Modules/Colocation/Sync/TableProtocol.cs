using System.Globalization;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// Wire format of the table alignment, on the same line link as the classroom (one text line per
    /// message, fields separated by '|', invariant numbers).
    /// <list type="bullet">
    /// <item><c>T|rev|long|short|d+x|d-x|d+z|d-z|gridOffset|boardX|boardZ|boardYaw|boardHeight[|room]</c> (gridOffset: NaN when no walls; room: <see cref="RoomSignature.Encode"/>) — host → participants, the table reference.</item>
    /// <item><c>C|rev|status|error|margin</c> — participant → host, "this is how I matched revision rev".</item>
    /// </list>
    /// </summary>
    public static class TableProtocol
    {
        static readonly CultureInfo k_Invariant = CultureInfo.InvariantCulture;

        public static string EncodeReference(TableReference r)
        {
            var line = string.Join("|",
                "T", r.Revision.ToString(k_Invariant), F(r.LongSide), F(r.ShortSide),
                F(r.WallDistances[0]), F(r.WallDistances[1]), F(r.WallDistances[2]), F(r.WallDistances[3]), F(r.GridOffset),
                F(r.Board.X), F(r.Board.Z), F(r.Board.Yaw), F(r.BoardHeight));
            return r.Room != null ? line + "|" + r.Room.Encode() : line;
        }

        public static bool TryDecodeReference(string line, out TableReference reference)
        {
            reference = null;
            var f = Split(line, 'T', 13) ?? Split(line, 'T', 14);
            if (f == null || !int.TryParse(f[1], NumberStyles.Integer, k_Invariant, out var revision))
                return false;
            RoomSignature room = null;
            if (f.Length == 14 && !RoomSignature.TryDecode(f[13], out room))
                return false;

            var v = new double[11];
            for (var i = 0; i < 11; i++)
            {
                if (!double.TryParse(f[i + 2], NumberStyles.Float, k_Invariant, out v[i]))
                    return false;
            }

            reference = new TableReference
            {
                Revision = revision,
                LongSide = v[0],
                ShortSide = v[1],
                WallDistances = new[] { v[2], v[3], v[4], v[5] },
                GridOffset = v[6],
                Board = new Pose2(v[7], v[8], v[9]),
                BoardHeight = v[10],
                Room = room,
            };
            return true;
        }

        public static string EncodeAck(int revision, ColocalisationStatus status, double error, double margin) =>
            string.Join("|", "C", revision.ToString(k_Invariant), ((int)status).ToString(k_Invariant), F(error),
                F(double.IsInfinity(margin) ? 99 : margin));

        public static bool TryDecodeAck(string line, out int revision, out ColocalisationStatus status, out double error, out double margin)
        {
            revision = 0;
            status = ColocalisationStatus.Waiting;
            error = margin = 0;
            var f = Split(line, 'C', 5);
            if (f == null ||
                !int.TryParse(f[1], NumberStyles.Integer, k_Invariant, out revision) ||
                !int.TryParse(f[2], NumberStyles.Integer, k_Invariant, out var s) ||
                !double.TryParse(f[3], NumberStyles.Float, k_Invariant, out error) ||
                !double.TryParse(f[4], NumberStyles.Float, k_Invariant, out margin))
                return false;
            status = (ColocalisationStatus)s;
            return true;
        }

        static string F(double value) => double.IsNaN(value) ? "NaN" : value.ToString("0.###", k_Invariant);

        static string[] Split(string line, char tag, int count)
        {
            // The tag is "T|" / "C|", not just the first letter: an XP line such as "CA|…" is not ours.
            if (string.IsNullOrEmpty(line) || line.Length < 2 || line[0] != tag || line[1] != '|')
                return null;
            var fields = line.Trim().Split('|');
            return fields.Length == count ? fields : null;
        }
    }
}
