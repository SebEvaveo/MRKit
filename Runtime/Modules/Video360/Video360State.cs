using System;
using System.Globalization;

namespace Evaveo.MRKit.Video360
{
    /// <summary>
    /// What a 360 player shows: which clip, playing or paused, at what time. An XP that wants every headset to see
    /// the same thing puts <see cref="Encode"/> in its shared state (host only) and hands what it receives to
    /// <c>MRVideo360Player.Apply</c>. Clock-free: the time is the one the sender read when it sent the state.
    /// </summary>
    public struct Video360State : IEquatable<Video360State>
    {
        /// <summary>Clip name or path (file in StreamingAssets, or URL). Empty: nothing shown, immersion closed.</summary>
        public string Clip;
        public bool Playing;
        /// <summary>Position in the clip, in seconds, when the state was sent.</summary>
        public double Time;

        public static readonly Video360State Closed = new Video360State { Clip = "" };

        public bool IsOpen => !string.IsNullOrEmpty(Clip);

        /// <summary><c>playing|time|clip</c> (clip last: it may contain '|').</summary>
        public string Encode() =>
            (Playing ? "1" : "0") + "|" + Time.ToString("0.###", CultureInfo.InvariantCulture) + "|" + (Clip ?? "");

        public static bool TryDecode(string text, out Video360State state)
        {
            state = Closed;
            if (string.IsNullOrEmpty(text))
                return false;
            var parts = text.Split(new[] { '|' }, 3);
            if (parts.Length != 3 || (parts[0] != "0" && parts[0] != "1")
                || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var time) || time < 0)
                return false;
            state = new Video360State { Playing = parts[0] == "1", Time = time, Clip = parts[2] };
            return true;
        }

        /// <summary>Where the clip should be <paramref name="elapsed"/> seconds after this state was received.</summary>
        public double TimeAfter(double elapsed) => Playing ? Time + Math.Max(0, elapsed) : Time;

        /// <summary>True when a player at <paramref name="actual"/> drifted more than <paramref name="tolerance"/>
        /// seconds from <paramref name="expected"/> and must seek.</summary>
        public static bool NeedsSeek(double actual, double expected, double tolerance) =>
            Math.Abs(actual - expected) > tolerance;

        /// <summary>
        /// Drift correction without a seek loop: seek only when the player is more than <paramref name="tolerance"/>
        /// seconds off (a real jump, not a decoder catching up: each seek flushes it, black frame included) and not
        /// within <paramref name="cooldown"/> seconds of the last seek.
        /// </summary>
        public static bool ShouldSeek(double actual, double expected, double tolerance, double sinceLastSeek, double cooldown) =>
            sinceLastSeek >= cooldown && NeedsSeek(actual, expected, tolerance);

        public bool Equals(Video360State o) => Clip == o.Clip && Playing == o.Playing && Time.Equals(o.Time);
        public override bool Equals(object obj) => obj is Video360State s && Equals(s);
        public override int GetHashCode() => (Clip ?? "").GetHashCode() ^ Playing.GetHashCode() ^ Time.GetHashCode();
    }
}
