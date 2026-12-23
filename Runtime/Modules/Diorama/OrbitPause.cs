using System.Globalization;

namespace Evaveo.MRKit.Diorama
{
    /// <summary>
    /// Pause d'un système en orbite, dite en temps partagé (ms) pour que tous les casques d'une partie montrent les astres au
    /// même endroit : le temps retiré par les pauses finies, et l'instant où le système s'est arrêté (0 = il tourne).
    /// L'arrêt et la reprise sont doux : l'instant visé est celui où un ralenti régulier s'arrête vraiment (la moitié de sa
    /// durée plus tard). Logique pure.
    /// </summary>
    public readonly struct OrbitPause
    {
        public OrbitPause(long lostMs, long pausedAtMs)
        {
            LostMs = lostMs;
            PausedAtMs = pausedAtMs;
        }

        public long LostMs { get; }

        public long PausedAtMs { get; }

        public bool Paused => PausedAtMs != 0;

        public OrbitPause Stop(long nowMs, long easeMs) => Paused ? this : new OrbitPause(LostMs, nowMs + easeMs / 2);

        public OrbitPause Resume(long nowMs, long easeMs) =>
            Paused ? new OrbitPause(LostMs + (nowMs + easeMs / 2 - PausedAtMs), 0) : this;

        /// <summary>Temps du système à l'instant <paramref name="nowMs"/>, une fois le ralenti fini.</summary>
        public long TimeAt(long nowMs) => (Paused ? PausedAtMs : nowMs) - LostMs;

        public string Encode() => LostMs.ToString(CultureInfo.InvariantCulture) + ";" + PausedAtMs.ToString(CultureInfo.InvariantCulture);

        public static bool TryDecode(string text, out OrbitPause pause)
        {
            pause = default;
            var f = (text ?? string.Empty).Split(';');
            if (f.Length != 2 || !long.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var lost)
                || !long.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var at))
                return false;
            pause = new OrbitPause(lost, at);
            return true;
        }
    }
}
