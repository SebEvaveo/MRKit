using System.Globalization;

namespace Evaveo.MRKit.Net
{
    /// <summary>
    /// Une partie : un groupe de casques sur la même XP. <see cref="Id"/> la sépare des autres groupes du même Wi-Fi ;
    /// <see cref="Color"/> (indice) est son nom à l'écran (« table bleue »). Id 0 = pas de partie : un seul groupe par XP.
    /// </summary>
    public readonly struct PartyTag
    {
        public PartyTag(long id, int color)
        {
            Id = id;
            Color = color;
        }

        public long Id { get; }

        public int Color { get; }
    }

    /// <summary>Une partie entendue sur le réseau (balise de son hôte).</summary>
    public readonly struct PartyInfo
    {
        public PartyInfo(PartyTag tag, long token, int port, int headsets, bool started)
        {
            Tag = tag;
            Token = token;
            Port = port;
            Headsets = headsets;
            Started = started;
        }

        public PartyTag Tag { get; }

        /// <summary>Jeton de l'hôte : le plus haut gagne dans une même partie.</summary>
        public long Token { get; }

        /// <summary>Port TCP de l'hôte.</summary>
        public int Port { get; }

        /// <summary>Casques dans la partie, hôte compris.</summary>
        public int Headsets { get; }

        /// <summary>Le créateur a appuyé sur « Commencer ».</summary>
        public bool Started { get; }

        /// <summary>
        /// Entre deux hôtes d'une même partie, celui-ci l'emporte-t-il ? D'abord celui qui a du monde : un casque isolé qui
        /// s'est cru seul rejoint le groupe, jamais l'inverse. À égalité, le jeton le plus haut (<see cref="NetToken"/>).
        /// </summary>
        public bool Beats(long token, int headsets)
        {
            var group = Tag.Id != 0 && Headsets > 1;
            var otherGroup = Tag.Id != 0 && headsets > 1;
            return group != otherGroup ? group : Token > token;
        }
    }

    /// <summary>
    /// Balise UDP d'un hôte : <c>GMLAN|service|token|port</c>, suivie pour une partie de <c>|id|couleur|casques|commencée</c>.
    /// Une version du Kit d'avant les parties n'accepte que quatre champs : elle ignore donc les parties. Logique pure.
    /// </summary>
    public static class PartyBeacon
    {
        const string k_Tag = "GMLAN";

        public static string Encode(string service, in PartyInfo p)
        {
            var head = string.Join("|", k_Tag, service, Text(p.Token), Text(p.Port));
            return p.Tag.Id == 0 ? head
                : string.Join("|", head, Text(p.Tag.Id), Text(p.Tag.Color), Text(p.Headsets), p.Started ? "1" : "0");
        }

        public static bool TryParse(string text, string service, out PartyInfo party)
        {
            party = default;
            var f = (text ?? string.Empty).Split('|');
            if ((f.Length != 4 && f.Length != 8) || f[0] != k_Tag || f[1] != service || !Long(f[2], out var token) || !Int(f[3], out var port))
                return false;
            if (f.Length == 4)
            {
                party = new PartyInfo(default, token, port, 1, false);
                return true;
            }
            if (!Long(f[4], out var id) || id == 0 || !Int(f[5], out var color) || !Int(f[6], out var headsets))
                return false;
            party = new PartyInfo(new PartyTag(id, color), token, port, headsets, f[7] == "1");
            return true;
        }

        static string Text(long value) => value.ToString(CultureInfo.InvariantCulture);
        static bool Long(string s, out long v) => long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v);
        static bool Int(string s, out int v) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v);
    }
}
