using NUnit.Framework;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Net.Tests
{
    public class HostElectionTests
    {
        [Test]
        public void TwoClientsDoNotBothHost()
        {
            var a = new HostElection(2f, 1f, 4f, 1);
            var b = new HostElection(2f, 1f, 4f, 2);
            a.Begin(NetRole.Participant);
            b.Begin(NetRole.Participant);
            float since = 0f;
            bool someoneHosts = false;
            for (int i = 0; i < 200; i++)
            {
                since = someoneHosts ? 0f : since + 0.1f;
                var ra = a.Tick(0.1f, someoneHosts && a.Role != NetRole.Host, since);
                if (ra == NetAction.StartHost) someoneHosts = true;
                var rb = b.Tick(0.1f, someoneHosts && b.Role != NetRole.Host, someoneHosts ? 0f : since);
                if (rb == NetAction.StartHost) someoneHosts = true;
            }
            Assert.IsTrue(someoneHosts);
            Assert.IsTrue((a.Role == NetRole.Host) ^ (b.Role == NetRole.Host), $"a={a.Role} b={b.Role}");
            Assert.IsTrue(a.Role == NetRole.Participant || b.Role == NetRole.Participant);
        }

        [Test]
        public void RivalHostsResolveToOne()
        {
            var low = new HostElection(2f, 1f, 4f, 1, 5);
            var high = new HostElection(2f, 1f, 4f, 2, 9);
            low.Begin(NetRole.Host);
            high.Begin(NetRole.Host);
            Assert.AreEqual(NetAction.None, high.RivalHostHeard(5));
            Assert.AreEqual(NetAction.StartParticipant, low.RivalHostHeard(9));
            Assert.AreEqual(NetRole.Participant, low.Role);
            Assert.AreEqual(NetRole.Host, high.Role);
        }

        [Test]
        public void ChosenRoleSkipsSearch()
        {
            var e = new HostElection(2f, 1f, 4f, 1);
            Assert.AreEqual(NetAction.StartHost, e.Begin(NetRole.Host));
            Assert.AreEqual(NetRole.Host, e.Role);
        }

        [Test]
        public void ThePresenterOutranksAnyTakeoverHost()
        {
            for (var i = 0; i < 200; i++)
            {
                var presenter = NetToken.New(presenter: true);
                var takeover = NetToken.New(presenter: false);
                Assert.IsTrue(NetToken.IsPresenter(presenter));
                Assert.IsFalse(NetToken.IsPresenter(takeover));
                var guest = new HostElection(8f, 1f, 3f, i, takeover);
                guest.Begin(NetRole.Host);
                Assert.AreEqual(NetAction.StartParticipant, guest.RivalHostHeard(presenter), "the takeover host joins the presenter");
                var back = new HostElection(8f, 1f, 3f, i, presenter);
                back.Begin(NetRole.Host);
                Assert.AreEqual(NetAction.None, back.RivalHostHeard(takeover), "the presenter stays host");
            }
        }
    }
}
