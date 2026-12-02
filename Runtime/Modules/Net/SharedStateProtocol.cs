using System;
using System.Globalization;
using System.Text;

namespace Evaveo.MRKit.Net
{
    /// <summary>
    /// Lines of the shared state: <c>S|seq|key|value</c> (host: a value), <c>Q|key|value</c> (participant: a request),
    /// <c>E|seq|token|ms</c> (host: end of a full snapshot, with the host's token so peers can tell two hosts apart, and
    /// the host's clock in milliseconds, see <see cref="SharedClock"/>; older hosts send <c>E|seq|token</c>).
    /// Values are escaped (<c>\</c> → <c>\\</c>, <c>|</c> → <c>\p</c>, newline → <c>\n</c>, carriage return → <c>\r</c>,
    /// since LanLink's ReadLine also splits on CR); keys only accept <c>[a-z0-9._-]</c>.
    /// </summary>
    public static class SharedStateProtocol
    {
        public static string EncodeSet(int seq, string key, string value)
        {
            CheckKey(key);
            return "S|" + seq.ToString(CultureInfo.InvariantCulture) + "|" + key + "|" + Escape(value);
        }

        public static string EncodeRequest(string key, string value)
        {
            CheckKey(key);
            return "Q|" + key + "|" + Escape(value);
        }

        public static string EncodeSnapshotEnd(int seq) => EncodeSnapshotEnd(seq, 0L);

        public static string EncodeSnapshotEnd(int seq, long hostToken) =>
            "E|" + seq.ToString(CultureInfo.InvariantCulture) + "|" + hostToken.ToString(CultureInfo.InvariantCulture);

        /// <summary>Snapshot end carrying the host's clock (<paramref name="hostMs"/>, ms; 0 = none).</summary>
        public static string EncodeSnapshotEnd(int seq, long hostToken, long hostMs) =>
            hostMs == 0 ? EncodeSnapshotEnd(seq, hostToken)
                : EncodeSnapshotEnd(seq, hostToken) + "|" + hostMs.ToString(CultureInfo.InvariantCulture);

        public static bool TryDecodeSet(string line, out int seq, out string key, out string value)
        {
            seq = 0; key = null; value = null;
            if (line == null || !line.StartsWith("S|", StringComparison.Ordinal))
                return false;
            var parts = line.Split('|');
            if (parts.Length != 4 || !IsKey(parts[2]) || !TryParseInt(parts[1], out seq))
                return false;
            key = parts[2];
            return TryUnescape(parts[3], out value);
        }

        public static bool TryDecodeRequest(string line, out string key, out string value)
        {
            key = null; value = null;
            if (line == null || !line.StartsWith("Q|", StringComparison.Ordinal))
                return false;
            var parts = line.Split('|');
            if (parts.Length != 3 || !IsKey(parts[1]))
                return false;
            key = parts[1];
            return TryUnescape(parts[2], out value);
        }

        /// <summary>Token is 0 when the line carries none.</summary>
        public static bool TryDecodeSnapshotEnd(string line, out int seq, out long hostToken) =>
            TryDecodeSnapshotEnd(line, out seq, out hostToken, out _);

        /// <summary>Token and clock are 0 when the line carries none.</summary>
        public static bool TryDecodeSnapshotEnd(string line, out int seq, out long hostToken, out long hostMs)
        {
            seq = 0; hostToken = 0; hostMs = 0;
            if (line == null || !line.StartsWith("E|", StringComparison.Ordinal))
                return false;
            var parts = line.Split('|');
            if (parts.Length < 2 || parts.Length > 4 || !TryParseInt(parts[1], out seq))
                return false;
            if (parts.Length >= 3 && !long.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out hostToken))
                return false;
            return parts.Length < 4 || long.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out hostMs);
        }

        public static bool IsKey(string key)
        {
            if (string.IsNullOrEmpty(key))
                return false;
            foreach (var c in key)
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.' || c == '_' || c == '-'))
                    return false;
            return true;
        }

        internal static void CheckKey(string key)
        {
            if (!IsKey(key))
                throw new ArgumentException($"Shared state key '{key}' must match [a-z0-9._-]+", nameof(key));
        }

        static bool TryParseInt(string s, out int v) =>
            int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v);

        static string Escape(string value)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;
            var sb = new StringBuilder(value.Length + 8);
            foreach (var c in value)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '|': sb.Append("\\p"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }

        static bool TryUnescape(string s, out string value)
        {
            value = null;
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                var c = s[i];
                if (c != '\\') { sb.Append(c); continue; }
                if (++i >= s.Length)
                    return false;
                switch (s[i])
                {
                    case '\\': sb.Append('\\'); break;
                    case 'p': sb.Append('|'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    default: return false;
                }
            }
            value = sb.ToString();
            return true;
        }
    }
}
