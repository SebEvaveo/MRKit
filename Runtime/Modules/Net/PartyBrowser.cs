using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace Evaveo.MRKit.Net
{
    /// <summary>
    /// Écoute les balises des hôtes d'une XP (<see cref="PartyBeacon"/>) et tient la liste des parties ouvertes autour de
    /// ce casque, pour le menu d'accueil. Une partie qui n'émet plus depuis <see cref="KeepMs"/> disparaît. L'écoute se
    /// fait sur un fil à part ; <see cref="Parties"/> se lit du fil principal.
    /// </summary>
    public sealed class PartyBrowser : IDisposable
    {
        /// <summary>Un peu plus de trois balises (une par seconde) : une balise perdue ne fait pas clignoter la liste.</summary>
        public const long KeepMs = 3500;

        const int k_RetryMs = 2000;

        static readonly Stopwatch s_Clock = Stopwatch.StartNew();

        readonly string m_Service;
        readonly int m_Port;
        readonly Func<long> m_Now;
        readonly object m_Lock = new object();
        readonly Dictionary<long, (PartyInfo info, long at)> m_Heard = new Dictionary<long, (PartyInfo, long)>();
        volatile int m_Generation;
        UdpClient m_Udp;

        public PartyBrowser(string service, int port = LanLink.DefaultBeaconPort, Func<long> now = null)
        {
            m_Service = service;
            m_Port = port;
            m_Now = now ?? (() => s_Clock.ElapsedMilliseconds);
        }

        public bool Running { get; private set; }

        /// <summary>Parties entendues récemment, dans un ordre stable (identifiant).</summary>
        public IReadOnlyList<PartyInfo> Parties
        {
            get
            {
                var now = m_Now();
                lock (m_Lock)
                    return m_Heard.Values.Where(h => now - h.at <= KeepMs).Select(h => h.info).OrderBy(p => p.Tag.Id).ToList();
            }
        }

        public void Start()
        {
            if (Running) return;
            Running = true;
            lock (m_Lock) m_Heard.Clear();
            var generation = ++m_Generation;
            new Thread(() => Listen(generation)) { IsBackground = true, Name = "party browser" }.Start();
        }

        public void Stop()
        {
            Running = false;
            m_Generation++;
            try { m_Udp?.Close(); } catch { /* déjà fermée */ }
            m_Udp = null;
        }

        public void Dispose() => Stop();

        /// <summary>Une balise reçue. Deux hôtes d'une même partie (reprise en cours) : le plus fort la représente (<see cref="PartyInfo.Beats"/>).</summary>
        internal void Hear(string beacon)
        {
            if (!PartyBeacon.TryParse(beacon, m_Service, out var party) || party.Tag.Id == 0)
                return;
            var now = m_Now();
            lock (m_Lock)
            {
                if (m_Heard.TryGetValue(party.Tag.Id, out var known) && known.info.Beats(party.Token, party.Headsets) && now - known.at <= KeepMs)
                    return;
                m_Heard[party.Tag.Id] = (party, now);
            }
        }

        void Listen(int generation)
        {
            while (generation == m_Generation)
            {
                UdpClient udp = null;
                try
                {
                    udp = new UdpClient();
                    udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                    udp.EnableBroadcast = true;
                    udp.Client.Bind(new IPEndPoint(IPAddress.Any, m_Port));
                    udp.Client.ReceiveTimeout = 250;
                    m_Udp = udp;
                    while (generation == m_Generation)
                    {
                        IPEndPoint from = null;
                        try { Hear(Encoding.UTF8.GetString(udp.Receive(ref from))); }
                        catch (SocketException e) when (e.SocketErrorCode is SocketError.TimedOut or SocketError.WouldBlock) { }
                    }
                }
                catch
                {
                    // Port indisponible, ou réseau tombé : on réessaie tant que le menu est ouvert.
                    if (generation == m_Generation) Thread.Sleep(k_RetryMs);
                }
                finally
                {
                    try { udp?.Close(); } catch { /* déjà fermée */ }
                }
            }
        }
    }
}
