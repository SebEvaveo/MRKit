using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using Evaveo.MRKit.Net;
using NUnit.Framework;

namespace Evaveo.MRKit.Net.Tests
{
    /// <summary>The local Wi-Fi link on this machine's loopback: real sockets, short timeouts.</summary>
    public class LanLinkTests
    {
        readonly List<LanLink> m_Links = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var l in m_Links)
                l.Stop();
            m_Links.Clear();
        }

        LanLink New(int beaconPort, long token = 0)
        {
            var link = new LanLink("test", beaconPort, tcpPort: 0, token: token);
            m_Links.Add(link);
            return link;
        }

        static bool WaitFor(Func<bool> condition, int milliseconds = 4000)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < milliseconds)
            {
                if (condition())
                    return true;
                System.Threading.Thread.Sleep(20);
            }
            return condition();
        }

        static string Receive(LanLink link, out int peer)
        {
            string line = null;
            var p = -1;
            WaitFor(() => link.TryReceive(out p, out line));
            peer = p;
            return line;
        }

        [Test]
        public void HostAndClient_ExchangeLines_BothWays()
        {
            var host = New(48101);
            host.StartHost();
            var client = New(48101);
            client.StartClient(new IPEndPoint(IPAddress.Loopback, host.ListeningPort));

            Assert.IsTrue(WaitFor(() => client.State == LanState.Connected && host.Peers.Count == 1), "client never connected");
            CollectionAssert.AreEqual(new[] { 0 }, client.Peers);

            client.Send("R|3|1|2|0|1");
            Assert.AreEqual("R|3|1|2|0|1", Receive(host, out var from));
            Assert.AreEqual(1, from);

            host.Send("V|7|3|1|2|0|1");
            Assert.AreEqual("V|7|3|1|2|0|1", Receive(client, out var hostPeer));
            Assert.AreEqual(0, hostPeer);
        }

        [Test]
        public void TwoClients_GetTheirOwnNumbers_AndBothHearTheHost()
        {
            var host = New(48102);
            host.StartHost();
            var a = New(48102);
            var b = New(48102);
            a.StartClient(new IPEndPoint(IPAddress.Loopback, host.ListeningPort));
            b.StartClient(new IPEndPoint(IPAddress.Loopback, host.ListeningPort));
            Assert.IsTrue(WaitFor(() => host.Peers.Count == 2), "both clients should be connected");

            host.Send("hello");
            Assert.AreEqual("hello", Receive(a, out _));
            Assert.AreEqual("hello", Receive(b, out _));

            b.Send("from b");
            Receive(host, out var peer);
            CollectionAssert.Contains(host.Peers, peer);
        }

        [Test]
        public void HostGone_ClientSearchesAgain()
        {
            var host = New(48103);
            host.StartHost();
            var client = New(48103);
            client.StartClient(new IPEndPoint(IPAddress.Loopback, host.ListeningPort));
            Assert.IsTrue(WaitFor(() => client.State == LanState.Connected));

            host.Stop();
            Assert.IsTrue(WaitFor(() => client.State == LanState.Searching), "the client should notice the host left");
        }

        [Test]
        public void Client_FindsTheHost_FromItsBeacon()
        {
            var host = New(48104);
            host.StartHost();
            var client = New(48104);
            client.StartClient();   // No address given: discovery only.
            Assert.IsTrue(WaitFor(() => client.State == LanState.Connected, 6000),
                "no beacon received (a firewall blocking UDP broadcast on this PC also fails this test)");
        }

        [Test]
        public void TwoHosts_TheLowerTokenSeesItsStrongerRival()
        {
            var low = New(48105, token: 10);
            var high = New(48105, token: 20);
            low.StartHost();
            high.StartHost();
            Assert.IsTrue(WaitFor(() => low.RivalHostSeen, 6000), "the lower token should hear the higher one");
            Assert.AreEqual(20, low.RivalToken);
            Assert.IsFalse(high.RivalHostSeen, "the stronger host stays host (same rule as HostElection)");
        }

        [Test]
        public void Client_JoinsTheStrongestOfTwoHosts()
        {
            var low = New(48106, token: 10);
            var high = New(48106, token: 20);
            low.StartHost();
            high.StartHost();
            var client = New(48106);
            client.StartClient();
            Assert.IsTrue(WaitFor(() => client.State == LanState.Connected, 6000), "no beacon received");
            Assert.IsTrue(WaitFor(() => high.Peers.Count == 1, 2000), "the client should join the higher token");
            Assert.AreEqual(0, low.Peers.Count);
        }

        [Test]
        public void Liveness_ClientDropsASilentHost()
        {
            var host = New(48107);
            host.StartHost();
            var client = New(48107);
            client.LivenessTimeoutMs = 500;
            client.StartClient(new IPEndPoint(IPAddress.Loopback, host.ListeningPort));
            Assert.IsTrue(WaitFor(() => client.State == LanState.Connected));
            // The host sends nothing (a paused app keeps its socket open).
            Assert.IsTrue(WaitFor(() => client.State == LanState.Searching, 3000), "a silent host should be dropped");
        }

        [Test]
        public void Liveness_ClientKeepsAHostThatTalks()
        {
            var host = New(48108);
            host.StartHost();
            var client = New(48108);
            client.LivenessTimeoutMs = 500;
            client.StartClient(new IPEndPoint(IPAddress.Loopback, host.ListeningPort));
            Assert.IsTrue(WaitFor(() => client.State == LanState.Connected));
            for (var i = 0; i < 10; i++)
            {
                host.Send("beat");
                System.Threading.Thread.Sleep(150);
            }
            Assert.AreEqual(LanState.Connected, client.State);
        }

        [Test]
        public void Liveness_APausedHostStopsAnnouncing()
        {
            var host = New(48109);
            host.LivenessTimeoutMs = 300;
            host.StartHost();
            host.Pump();                            // Its main thread ran once, then stops (app paused).
            System.Threading.Thread.Sleep(600);
            var client = New(48109);
            client.StartClient();
            Assert.IsFalse(WaitFor(() => client.State == LanState.Connected, 2500), "nobody should join a paused host");
            host.Pump();                            // Resumed: it announces again.
            Assert.IsTrue(WaitFor(() => client.State == LanState.Connected, 6000), "the resumed host should be found");
        }
    }
}
