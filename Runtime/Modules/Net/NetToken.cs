using System;

namespace Evaveo.MRKit.Net
{
    /// <summary>
    /// Identity of a host on the wire. When two hosts of a party hear each other, the lower token gives way (HostElection,
    /// LanLink). A token is, from the strongest bits down:
    /// <list type="bullet">
    /// <item>its <b>term</b>: 1 for the headset that opened the party, then one more at each takeover. The host with the
    /// most recent state therefore always wins: a host that was away joins it instead of taking the group back in time;</item>
    /// <item>the <b>presenter</b> bit: at the same term, the headset that leads wins;</item>
    /// <item>a random part, never zero.</item>
    /// </list>
    /// <see cref="NetSession"/> draws one each time it hosts and passes the SAME value to the election, the session and the link.
    /// </summary>
    public static class NetToken
    {
        const int k_TermShift = 44;
        const long k_RandomMask = (1L << 43) - 1;

        /// <summary>Highest term (18 bits); later takeovers stay on it.</summary>
        public const int MaxTerm = (1 << 18) - 1;

        /// <summary>Set on the token of a headset that leads the session.</summary>
        public const long PresenterBit = 1L << 43;

        static readonly Random s_Random = new Random(Guid.NewGuid().GetHashCode());

        /// <summary>A random token of <paramref name="term"/>, above every non-presenter token of that term when <paramref name="presenter"/>.</summary>
        public static long New(bool presenter, int term = 0) =>
            New() | (presenter ? PresenterBit : 0L) | ((long)Math.Min(Math.Max(term, 0), MaxTerm) << k_TermShift);

        public static bool IsPresenter(long token) => (token & PresenterBit) != 0;

        public static int Term(long token) => (int)((token >> k_TermShift) & MaxTerm);

        public static long New()
        {
            lock (s_Random)
            {
                long t;
                do t = (((long)s_Random.Next() << 31) ^ s_Random.Next()) & k_RandomMask;
                while (t == 0);
                return t;
            }
        }

        internal static long OrNew(long token) => token != 0 ? token : New();
    }
}
