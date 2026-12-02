using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;
using Evaveo.MRKit.Net;
using Evaveo.MRKit.Net.Tests;
using NUnit.Framework;

namespace Evaveo.MRKit.Flow.Tests
{
    public class XpContextTests
    {
        sealed class RejectBad : IXpRequestValidator
        {
            public bool Validate(string key, string value) => value != "bad";
        }

        [Test]
        public void ValidatorRejectsParticipantRequest()
        {
            var ctx = new XpContext(null, null) { Validator = new RejectBad() };
            var net = new FakeLinkPair();
            var host = new HostSession(net.Host, new SharedState(), ctx.Validate);
            var part = new ParticipantSession(net.AddParticipant());

            part.Request("exp.pole", "bad");
            part.Request("exp.season", "winter");
            host.Tick(0f);
            Assert.IsFalse(host.State.TryGet("exp.pole", out _));
            Assert.IsTrue(host.State.TryGet("exp.season", out _));

            ctx.Validator = null;   // Default: accept all.
            part.Request("exp.pole", "bad");
            host.Tick(0f);
            Assert.IsTrue(host.State.TryGet("exp.pole", out _));
        }

        [Test]
        public void RoleChangedRaisedAfterSwap()
        {
            var ctx = new XpContext(null, null);
            var net = new FakeLinkPair();
            var host = new HostSession(net.Host, new SharedState(), null);
            var part = new ParticipantSession(net.AddParticipant());
            var seen = new List<string>();
            ctx.RoleChanged += r => seen.Add(r + ":" + ctx.IsHost + ctx.IsParticipant);
            var pair = XpTestContexts.Pair(ctx);

            pair.Swap(null, part);        // Joined as participant.
            pair.Swap(null, null);        // Dropped (no event).
            pair.Swap(host, null);        // Takeover.
            pair.Swap(null, part);        // Step-down.

            CollectionAssert.AreEqual(new[] { "Participant:FalseTrue", "Host:TrueFalse", "Participant:FalseTrue" }, seen);
            Assert.AreEqual(NetRole.Participant, ctx.Role);
        }

        [Test]
        public void ExtraLinesRouteAndSend()
        {
            var ctx = new XpContext(null, null);
            Assert.IsFalse(ctx.SendLine("V|1"), "Solo: nobody to send to");
            var got = new List<string>();
            ctx.RouteExtra((peer, line) => { got.Add(peer + ":" + line); return true; });

            var net = new FakeLinkPair();
            var host = new HostSession(net.Host, new SharedState(), null);
            host.RouteExtra(ctx.HandleExtra);
            var part = new ParticipantSession(net.AddParticipant());
            var partCtx = new XpContext(null, null);
            var partGot = new List<string>();
            partCtx.RouteExtra((peer, line) => { partGot.Add(line); return true; });
            part.RouteExtra(partCtx.HandleExtra);
            XpTestContexts.Pair(ctx).Swap(host, null);
            XpTestContexts.Pair(partCtx).Swap(null, part);

            Assert.IsTrue(partCtx.SendLine("R|zoom"));
            host.Tick(0f);
            Assert.IsTrue(ctx.SendLine("V|2"));
            part.Tick(0f);
            CollectionAssert.AreEqual(new[] { "1:R|zoom" }, got);
            CollectionAssert.AreEqual(new[] { "V|2" }, partGot);
        }

        [Test]
        public void TableBoundsComeFromTheSource()
        {
            var ctx = new XpContext(null, null);
            Assert.IsNull(ctx.TableBounds, "no source: no table");
            UnityEngine.Vector2? size = null;
            ctx.SetTableBoundsSource(() => size);
            Assert.IsNull(ctx.TableBounds);
            size = new UnityEngine.Vector2(1.2f, 0.8f);
            Assert.AreEqual(new UnityEngine.Vector2(1.2f, 0.8f), ctx.TableBounds, "read again on each access");
        }

        sealed class FakeAnchor : IContentAnchor
        {
            public UnityEngine.Transform Anchor { get; set; }
        }

        sealed class FakePlacement : ITablePlacement
        {
            public UnityEngine.Vector2? Bounds { get; set; }
            public UnityEngine.Rect? Top { get; set; }
        }

        [Test]
        public void Board_ComesFromContentAnchor()
        {
            var services = new MRContext();
            var anchor = new FakeAnchor();
            services.Register<IContentAnchor>(anchor);
            var ctx = new XpContext(null, services);
            Assert.AreSame(services, ctx.Services);
            Assert.IsNull(ctx.Board, "anchor not placed yet");

            var go = new UnityEngine.GameObject("Board");
            try
            {
                anchor.Anchor = go.transform;
                Assert.AreSame(go.transform, ctx.Board, "read again on each access");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void TableBounds_ComesFromTablePlacement()
        {
            var services = new MRContext();
            var placement = new FakePlacement();
            services.Register<ITablePlacement>(placement);
            var ctx = new XpContext(null, services);
            ctx.SetTableBoundsSource(() => new UnityEngine.Vector2(9f, 9f));   // Ignored: the service wins.
            Assert.IsNull(ctx.TableBounds);
            Assert.IsNull(ctx.TableTop);

            placement.Bounds = new UnityEngine.Vector2(1.2f, 0.8f);
            placement.Top = new UnityEngine.Rect(-0.6f, -0.4f, 1.2f, 0.8f);
            Assert.AreEqual(new UnityEngine.Vector2(1.2f, 0.8f), ctx.TableBounds);
            Assert.AreEqual(new UnityEngine.Rect(-0.6f, -0.4f, 1.2f, 0.8f), ctx.TableTop);
        }
    }
}
