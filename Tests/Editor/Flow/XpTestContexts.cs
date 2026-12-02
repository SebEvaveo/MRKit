using Evaveo.MRKit.Net;

namespace Evaveo.MRKit.Flow.Tests
{
    /// <summary>
    /// Builds <see cref="XpContext"/>s wired like <see cref="XpBootstrap"/> does, for the tests of an XP's content
    /// (two headsets over a <c>FakeLinkPair</c>, a takeover, or Solo).
    /// </summary>
    public static class XpTestContexts
    {
        public static XpContext Solo() => new XpContext(null, null);

        /// <summary>A host session on <paramref name="link"/>, seeded with <paramref name="seed"/>, validated by
        /// <paramref name="validator"/>, and swapped into <paramref name="ctx"/> (new context when null).</summary>
        public static HostSession Host(IPeerLink link, IXpRequestValidator validator, out XpContext ctx,
            SharedState seed = null, XpContext existing = null)
        {
            ctx = existing ?? new XpContext(null, null);
            ctx.Validator = validator;
            var host = new HostSession(link, seed ?? new SharedState(), ctx.Validate);
            host.RouteExtra(ctx.HandleExtra);
            Pair(ctx).Swap(host, null);
            return host;
        }

        public static ParticipantSession Participant(IPeerLink link, out XpContext ctx)
        {
            ctx = new XpContext(null, null);
            var participant = new ParticipantSession(link);
            participant.RouteExtra(ctx.HandleExtra);
            Pair(ctx).Swap(null, participant);
            return participant;
        }

        /// <summary>La paire de sessions que suit ce contexte (créée au premier appel).</summary>
        public static SessionPair Pair(XpContext ctx)
        {
            if (ctx.Session is SessionPair pair) return pair;
            pair = new SessionPair();
            ctx.UseSession(pair);
            return pair;
        }
    }
}
