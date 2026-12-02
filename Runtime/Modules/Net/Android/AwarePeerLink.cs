using Evaveo.MRKit.Core;
using System.Collections.Generic;

namespace Evaveo.MRKit.Net
{
    /// <summary>
    /// <see cref="IPeerTransport"/> over the Wi-Fi Aware (NAN) data path of <see cref="WifiAwareLink"/>.
    /// <para>
    /// The Java side owns the sockets and threads; this only drains its inbox once per frame
    /// (<see cref="Pump"/>) and hands the lines to the session, so the session code never touches JNI.
    /// </para>
    /// </summary>
    public sealed class AwarePeerLink : IPeerTransport
    {
        readonly WifiAwareLink m_Aware;
        readonly Queue<(int peer, string line)> m_Inbox = new();
        readonly List<int> m_Peers = new();
        string m_LastPeers = string.Empty;

        public AwarePeerLink(WifiAwareLink aware)
        {
            m_Aware = aware;
        }

        public IReadOnlyCollection<int> Peers => m_Peers;

        public WifiAwareLink Aware => m_Aware;

        public void StartHost() => m_Aware.StartHost();

        public void StartClient() => m_Aware.StartClient();

        public void Stop() => m_Aware.Stop();

        public void Dispose() => Stop();

        public void Send(string line) => m_Aware.SendLine(line);

        public bool TryReceive(out int peer, out string line)
        {
            if (m_Inbox.Count == 0)
            {
                peer = 0;
                line = null;
                return false;
            }

            (peer, line) = m_Inbox.Dequeue();
            return true;
        }

        /// <summary>Call once per frame, before ticking the session.</summary>
        public void Pump()
        {
            var peers = m_Aware.Peers();
            if (peers != m_LastPeers)
            {
                m_LastPeers = peers;
                m_Peers.Clear();
                foreach (var token in peers.Split(','))
                {
                    if (int.TryParse(token, out var number))
                        m_Peers.Add(number);
                }
                SandboxLog.Info($"classroom: NAN peers now [{peers}]");
            }

            var dump = m_Aware.PollLines();
            if (string.IsNullOrEmpty(dump))
                return;

            foreach (var entry in dump.Split('\n'))
            {
                var tab = entry.IndexOf('\t');
                if (tab <= 0 || !int.TryParse(entry.Substring(0, tab), out var peer))
                    continue;
                m_Inbox.Enqueue((peer, entry.Substring(tab + 1)));
            }
        }
    }
}
