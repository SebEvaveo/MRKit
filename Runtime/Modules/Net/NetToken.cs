using System;

namespace Evaveo.MRKit.Net
{
    /// <summary>
    /// Identity of a host on the wire. When two hosts hear each other, the lower token gives way (HostElection, LanLink).
    /// The bootstrap draws one with <see cref="New"/> and passes the SAME value to <see cref="HostElection"/>,
    /// <see cref="HostSession"/> and the link; a token left at 0 is replaced by a random non-zero one, so two defaults never tie.
    /// </summary>
    public static class NetToken
    {
        /// <summary>Set on the token of a headset whose user CHOSE to host (the presenter). A participant that took over
        /// has no such bit, so when the presenter comes back it wins and the takeover host joins it.</summary>
        public const long PresenterBit = 1L << 62;

        static readonly Random s_Random = new Random(Guid.NewGuid().GetHashCode());

        /// <summary>A random token, above every non-presenter token when <paramref name="presenter"/>.</summary>
        public static long New(bool presenter) => presenter ? New() | PresenterBit : New();

        public static bool IsPresenter(long token) => (token & PresenterBit) != 0;

        public static long New()
        {
            lock (s_Random)
            {
                long t;
                do t = ((long)s_Random.Next() << 31) ^ s_Random.Next();
                while (t == 0);
                return t;
            }
        }

        internal static long OrNew(long token) => token != 0 ? token : New();
    }
}
