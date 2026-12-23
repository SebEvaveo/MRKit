using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace Evaveo.MRKit.Net
{
    public enum LanState
    {
        Idle,
        /// <summary>Host: listening for headsets and announcing itself.</summary>
        Hosting,
        /// <summary>Client: listening for a host's announcement.</summary>
        Searching,
        /// <summary>Client: connected to a host.</summary>
        Connected,
    }

    /// <summary>
    /// <see cref="IPeerLink"/> over an ordinary Wi-Fi network (a router or a phone hotspot, no
    /// internet needed), for headsets without Wi-Fi Aware: Horizon OS builds from late 2026 no longer
    /// declare <c>android.hardware.wifi.aware</c>.
    /// <list type="bullet">
    /// <item>The host announces itself with a UDP broadcast beacon every second (<see cref="PartyBeacon"/>).</item>
    /// <item>Groups on the same network are kept apart by their <see cref="PartyTag"/>: a link only hears its own party.</item>
    /// <item>A client listens for it and connects over TCP; nobody types an IP address.</item>
    /// <item>Messages are UTF-8 text lines, as on the Aware link; the host numbers its clients 1, 2, 3..., a client sees its host as 0.</item>
    /// <item>Two hosts that hear each other: the one with the LOWER token sees <see cref="RivalHostSeen"/> and should become a
    /// client (same rule as <see cref="HostElection.RivalHostHeard"/>: the higher token wins).</item>
    /// <item>A searching client listens about a second after the first beacon and joins the host with the highest token.</item>
    /// <item><see cref="LivenessTimeoutMs"/> (opt-in): a client drops a host silent that long, and a host whose main thread
    /// stopped calling <see cref="Pump"/> (app paused, headset off) stops announcing itself.</item>
    /// </list>
    /// Sockets live on background threads; everything received is queued for the main thread.
    /// </summary>
    public sealed class LanLink : IPeerTransport
    {
        public const int DefaultBeaconPort = 47801;
        public const int DefaultTcpPort = 47802;
        readonly string m_Service;
        readonly int m_BeaconPort;
        readonly int m_TcpPort;
        readonly Action<string> m_Log;
        readonly ConcurrentQueue<(int peer, string line)> m_Inbox = new();
        readonly ConcurrentQueue<string> m_LogQueue = new();
        readonly Dictionary<int, Peer> m_Peers = new();
        readonly object m_Lock = new();
        readonly long m_Token;
        readonly PartyTag m_Party;
        volatile bool m_Started;

        const int k_BeaconListenMs = 1200;   // A little over one beacon period: every host is heard once.

        volatile bool m_Running;
        volatile int m_Generation;
        long m_LastPumpMs = -1;              // Main thread's last Pump (Interlocked); -1 = never pumped.
        long m_RivalToken;
        static readonly System.Diagnostics.Stopwatch s_Clock = System.Diagnostics.Stopwatch.StartNew();
        int m_NextPeer = 1;
        TcpListener m_Listener;
        UdpClient m_Beacon;
        Peer m_Host;
        IPEndPoint m_FixedHost;

        sealed class Peer
        {
            public int Number;
            public TcpClient Client;
            public StreamWriter Writer;
        }

        /// <param name="service">Only beacons with the same service name are answered (one per app).</param>
        /// <param name="log">Optional diagnostics, called on the main thread from <see cref="Pump"/>.</param>
        /// <param name="token">Host priority (higher wins when two hosts meet); random when 0.</param>
        /// <param name="party">Only hosts of the same party are joined, or seen as rivals. Default: one group per service.</param>
        public LanLink(string service, int beaconPort = DefaultBeaconPort, int tcpPort = DefaultTcpPort, Action<string> log = null, long token = 0,
            PartyTag party = default)
        {
            m_Party = party;
            m_Service = service;
            m_BeaconPort = beaconPort;
            m_TcpPort = tcpPort;
            m_Log = log;
            m_Token = token != 0 ? token : (long)(new Random().NextDouble() * (long.MaxValue / 2)) + 1;
        }

        public LanState State { get; private set; } = LanState.Idle;

        /// <summary>Host: the TCP port actually listened on (useful when created with port 0).</summary>
        public int ListeningPort { get; private set; }

        /// <summary>Host address of the current connection, for display.</summary>
        public string HostAddress { get; private set; } = string.Empty;

        /// <summary>Host only: another host with a higher token is announcing on this network; this one should join it.</summary>
        public bool RivalHostSeen { get; private set; }

        /// <summary>Token of the stronger host behind <see cref="RivalHostSeen"/> (0 when none).</summary>
        public long RivalToken => Interlocked.Read(ref m_RivalToken);

        /// <summary>
        /// 0 (default): no liveness check. Above 0, in milliseconds: a client whose host sent nothing for that long drops
        /// the connection and looks for a host again (a paused host keeps its TCP socket open, nothing else would notice);
        /// a host whose main thread has not called <see cref="Pump"/> for that long stops its beacons, so nobody joins a
        /// paused host. Needs a host that sends something more often than that (HostSession: a snapshot every second).
        /// </summary>
        public int LivenessTimeoutMs { get; set; }

        public long Token => m_Token;

        /// <summary>Host: told in the beacon, shown on the other headsets' menu (the creator pressed « Start »).</summary>
        public bool Started { get => m_Started; set => m_Started = value; }

        public IReadOnlyCollection<int> Peers
        {
            get
            {
                lock (m_Lock)
                {
                    if (State == LanState.Connected)
                        return new[] { 0 };
                    return new List<int>(m_Peers.Keys);
                }
            }
        }

        // ------------------------------------------------------------------ roles

        public void StartHost()
        {
            Stop();
            m_Running = true;
            var generation = ++m_Generation;
            RivalHostSeen = false;
            Interlocked.Exchange(ref m_RivalToken, 0);
            m_Listener = new TcpListener(IPAddress.Any, m_TcpPort);
            m_Listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            m_Listener.Start();
            ListeningPort = ((IPEndPoint)m_Listener.LocalEndpoint).Port;
            State = LanState.Hosting;
            Log($"lan: HOST on TCP {ListeningPort}, beacon on UDP {m_BeaconPort} (token {m_Token})");
            Spawn(() => AcceptLoop(generation), "lan accept");
            Spawn(() => AnnounceLoop(generation), "lan announce");
            Spawn(() => ListenBeacons(generation), "lan beacons");
        }

        /// <param name="fixedHost">Skip discovery and connect straight to this endpoint (tests, or a known host).</param>
        public void StartClient(IPEndPoint fixedHost = null)
        {
            Stop();
            m_Running = true;
            var generation = ++m_Generation;
            m_FixedHost = fixedHost;
            State = LanState.Searching;
            Log(fixedHost == null ? $"lan: CLIENT, looking for a host on UDP {m_BeaconPort}" : $"lan: CLIENT, connecting to {fixedHost}");
            if (fixedHost != null)
                Spawn(() => Connect(generation, fixedHost), "lan connect");
            else
                Spawn(() => ListenBeacons(generation), "lan beacons");
        }

        public void Stop()
        {
            m_Running = false;
            m_Generation++;
            try { m_Listener?.Stop(); } catch { /* already closed */ }
            try { m_Beacon?.Close(); } catch { /* already closed */ }
            m_Listener = null;
            m_Beacon = null;
            lock (m_Lock)
            {
                DropPeers();
                if (m_Host != null)
                    Close(m_Host);
                m_Host = null;
            }
            if (State != LanState.Idle)
                Log("lan: stopped");
            State = LanState.Idle;
            HostAddress = string.Empty;
            RivalHostSeen = false;
            Interlocked.Exchange(ref m_RivalToken, 0);
        }

        void IPeerTransport.StartClient() => StartClient();

        public void Dispose() => Stop();

        // ------------------------------------------------------------------ lines

        public void Send(string line)
        {
            if (string.IsNullOrEmpty(line))
                return;
            List<Peer> targets;
            lock (m_Lock)
            {
                targets = State == LanState.Connected && m_Host != null ? new List<Peer> { m_Host } : new List<Peer>(m_Peers.Values);
            }
            foreach (var p in targets)
            {
                try
                {
                    lock (p)
                    {
                        p.Writer.Write(line);
                        p.Writer.Write('\n');
                        p.Writer.Flush();
                    }
                }
                catch (Exception e)
                {
                    LogAsync($"lan: send to #{p.Number} failed ({e.Message}), dropping it");
                    Drop(p);
                }
            }
        }

        public bool TryReceive(out int peer, out string line)
        {
            if (m_Inbox.TryDequeue(out var entry))
            {
                (peer, line) = entry;
                return true;
            }
            peer = 0;
            line = null;
            return false;
        }

        /// <summary>Main thread, once per frame: flushes the diagnostics written by the socket threads.</summary>
        public void Pump()
        {
            var now = s_Clock.ElapsedMilliseconds;
            var last = Interlocked.Exchange(ref m_LastPumpMs, now);
            // Back from a pause longer than the clients wait: they are all gone, even if their goodbye never got here.
            // Counted, they would make this host look like the group to the one that took over (PartyInfo.Beats).
            if (LivenessTimeoutMs > 0 && last >= 0 && now - last >= LivenessTimeoutMs)
                DropPeers();
            while (m_LogQueue.TryDequeue(out var message))
                m_Log?.Invoke(message);
        }

        void DropPeers()
        {
            lock (m_Lock)
            {
                foreach (var p in m_Peers.Values)
                    Close(p);
                m_Peers.Clear();
            }
        }

        // ------------------------------------------------------------------ host

        void AcceptLoop(int generation)
        {
            var listener = m_Listener;
            while (Alive(generation))
            {
                TcpClient client;
                try
                {
                    client = listener.AcceptTcpClient();
                }
                catch
                {
                    return;   // Listener stopped.
                }
                client.NoDelay = true;
                Peer peer;
                lock (m_Lock)
                {
                    peer = new Peer { Number = m_NextPeer++, Client = client, Writer = NewWriter(client) };
                    m_Peers[peer.Number] = peer;
                }
                LogAsync($"lan: headset #{peer.Number} connected from {client.Client.RemoteEndPoint}");
                Spawn(() => ReadLoop(generation, peer, peer.Number), "lan read");
            }
        }

        void AnnounceLoop(int generation)
        {
            using var udp = new UdpClient();
            udp.EnableBroadcast = true;
            while (Alive(generation))
            {
                if (!MainThreadAlive())
                {
                    Thread.Sleep(250);   // Paused app: its HostSession sends nothing, nobody should join it.
                    continue;
                }
                int headsets;
                lock (m_Lock) headsets = m_Peers.Count + 1;
                var payload = Encoding.UTF8.GetBytes(PartyBeacon.Encode(m_Service,
                    new PartyInfo(m_Party, m_Token, ListeningPort, headsets, m_Started)));
                foreach (var address in BroadcastAddresses())
                {
                    try
                    {
                        udp.Send(payload, payload.Length, new IPEndPoint(address, m_BeaconPort));
                    }
                    catch
                    {
                        // An interface without a route: the others still go out.
                    }
                }
                Thread.Sleep(1000);
            }
        }

        // ------------------------------------------------------------------ discovery

        void ListenBeacons(int generation)
        {
            UdpClient udp;
            try
            {
                udp = new UdpClient();
                udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                udp.EnableBroadcast = true;
                udp.Client.Bind(new IPEndPoint(IPAddress.Any, m_BeaconPort));
                m_Beacon = udp;
            }
            catch (Exception e)
            {
                LogAsync($"lan: cannot listen on UDP {m_BeaconPort}: {e.Message}");
                return;
            }

            // Searching: the best host heard so far (highest token) and when to stop listening for others.
            IPEndPoint best = null;
            PartyInfo bestInfo = default;
            long decideAt = 0;
            udp.Client.ReceiveTimeout = 250;   // Wakes up to close the listening window even when nothing arrives.

            while (Alive(generation))
            {
                if (best != null && s_Clock.ElapsedMilliseconds >= decideAt && State == LanState.Searching)
                {
                    try { udp.Close(); } catch { /* fine */ }
                    Connect(generation, best);
                    return;
                }

                IPEndPoint from = null;
                byte[] data;
                try
                {
                    data = udp.Receive(ref from);
                }
                catch (SocketException e) when (e.SocketErrorCode is SocketError.TimedOut or SocketError.WouldBlock)
                {
                    continue;
                }
                catch
                {
                    return;   // Socket closed by Stop().
                }
                if (!PartyBeacon.TryParse(Encoding.UTF8.GetString(data), m_Service, out var heard) || heard.Tag.Id != m_Party.Id || heard.Token == m_Token)
                    continue;
                var token = heard.Token;

                if (State == LanState.Hosting)
                {
                    // The stronger host wins (PartyInfo.Beats): this one, the weaker, should join it.
                    int headsets;
                    lock (m_Lock) headsets = m_Peers.Count + 1;
                    if (!RivalHostSeen && heard.Beats(m_Token, headsets))
                    {
                        Interlocked.Exchange(ref m_RivalToken, token);
                        RivalHostSeen = true;
                        LogAsync($"lan: stronger host at {from.Address} (token {token}, {heard.Headsets} headsets; here {m_Token}, {headsets}): this one should join it");
                    }
                    continue;
                }

                if (State == LanState.Searching && (best == null || heard.Beats(bestInfo.Token, bestInfo.Headsets)))
                {
                    if (best == null)
                        decideAt = s_Clock.ElapsedMilliseconds + k_BeaconListenMs;
                    best = new IPEndPoint(from.Address, heard.Port);
                    bestInfo = heard;
                }
            }
        }

        /// <summary>Host beacons: false while the main thread has stopped pumping (only with <see cref="LivenessTimeoutMs"/>).</summary>
        bool MainThreadAlive()
        {
            var last = Interlocked.Read(ref m_LastPumpMs);
            return LivenessTimeoutMs <= 0 || last < 0 || s_Clock.ElapsedMilliseconds - last < LivenessTimeoutMs;
        }

        void Connect(int generation, IPEndPoint host)
        {
            try
            {
                var client = new TcpClient { NoDelay = true };
                client.Connect(host);
                // A paused host keeps its socket open and sends nothing: without this the client waits on it forever.
                if (LivenessTimeoutMs > 0)
                    client.ReceiveTimeout = LivenessTimeoutMs;
                var peer = new Peer { Number = 0, Client = client, Writer = NewWriter(client) };
                lock (m_Lock)
                {
                    if (!Alive(generation))
                    {
                        Close(peer);
                        return;
                    }
                    m_Host = peer;
                }
                HostAddress = host.ToString();
                State = LanState.Connected;
                LogAsync($"lan: connected to the host at {host}");
                ReadLoop(generation, peer, 0);
            }
            catch (Exception e)
            {
                LogAsync($"lan: could not connect to {host}: {e.Message}");
            }

            // Lost or refused: look for a host again (the election decides whether to give up).
            if (Alive(generation))
            {
                State = LanState.Searching;
                HostAddress = string.Empty;
                Thread.Sleep(500);
                if (m_FixedHost != null)
                    Spawn(() => Connect(generation, m_FixedHost), "lan connect");
                else
                    Spawn(() => ListenBeacons(generation), "lan beacons");
            }
        }

        // ------------------------------------------------------------------ shared

        void ReadLoop(int generation, Peer peer, int number)
        {
            try
            {
                using var reader = new StreamReader(peer.Client.GetStream(), new UTF8Encoding(false));
                while (Alive(generation))
                {
                    var line = reader.ReadLine();
                    if (line == null)
                        break;
                    if (line.Length > 0)
                        m_Inbox.Enqueue((number, line));
                }
            }
            catch (IOException e) when (number == 0 && e.InnerException is SocketException { SocketErrorCode: SocketError.TimedOut or SocketError.WouldBlock })
            {
                LogAsync($"lan: host silent for {LivenessTimeoutMs} ms, looking for a host again");
            }
            catch
            {
                // Connection reset or closed by Stop().
            }
            if (Alive(generation))
                LogAsync(number == 0 ? "lan: host connection lost" : $"lan: headset #{number} left");
            Drop(peer);
        }

        void Drop(Peer peer)
        {
            lock (m_Lock)
            {
                if (peer.Number != 0)
                    m_Peers.Remove(peer.Number);
                else if (m_Host == peer)
                    m_Host = null;
            }
            Close(peer);
        }

        static void Close(Peer peer)
        {
            try { peer.Client?.Close(); } catch { /* already closed */ }
        }

        static StreamWriter NewWriter(TcpClient client) => new(client.GetStream(), new UTF8Encoding(false)) { AutoFlush = false };

        bool Alive(int generation) => m_Running && generation == m_Generation;

        static void Spawn(ThreadStart body, string name) => new Thread(body) { IsBackground = true, Name = name }.Start();

        void Log(string message) => m_Log?.Invoke(message);

        void LogAsync(string message) => m_LogQueue.Enqueue(message);

        /// <summary>The limited broadcast plus each IPv4 interface's own subnet broadcast (some APs drop one or the other).</summary>
        static IEnumerable<IPAddress> BroadcastAddresses()
        {
            // The loopback broadcast too: Windows does not loop a real broadcast back to the sender's
            // machine, so without it two links on one PC (the tests, the Editor) never meet.
            var result = new List<IPAddress> { IPAddress.Broadcast, IPAddress.Parse("127.255.255.255") };
            try
            {
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                        continue;
                    foreach (var ua in nic.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork || ua.IPv4Mask == null)
                            continue;
                        var ip = ua.Address.GetAddressBytes();
                        var mask = ua.IPv4Mask.GetAddressBytes();
                        var broadcast = new byte[4];
                        for (var i = 0; i < 4; i++)
                            broadcast[i] = (byte)(ip[i] | ~mask[i]);
                        result.Add(new IPAddress(broadcast));
                    }
                }
            }
            catch
            {
                // Interface enumeration is not available everywhere: the limited broadcast still goes out.
            }
            return result;
        }
    }
}
