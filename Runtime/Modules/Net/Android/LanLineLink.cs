using System;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;

namespace Evaveo.MRKit.Net
{
    /// <summary><see cref="ILineLink"/> du module réseau : enveloppe un <see cref="LanLink"/>.</summary>
    public sealed class LanLineLink : ILineLink
    {
        readonly LanLink m_Link;

        public LanLineLink(string service, int beaconPort, int tcpPort, Action<string> log) =>
            m_Link = new LanLink(service, beaconPort, tcpPort, log);

        public bool Connected => m_Link.State == LanState.Connected;
        public string HostAddress => m_Link.HostAddress;
        public void StartHost() => m_Link.StartHost();
        public void StartClient() => m_Link.StartClient();
        public void Stop() => m_Link.Stop();
        public void Send(string line) => m_Link.Send(line);
        public void Pump() => m_Link.Pump();
        public bool TryReceive(out int peer, out string line) => m_Link.TryReceive(out peer, out line);

        static ILineLink Make(string service, int beaconPort, int tcpPort, Action<string> log) =>
            new LanLineLink(service, beaconPort, tcpPort, log);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register() => LineLinks.Factory = Make;

#if UNITY_EDITOR
        // Fenêtre de réglage des mains hors Play.
        [UnityEditor.InitializeOnLoadMethod]
        static void RegisterInEditor() => LineLinks.Factory = Make;
#endif
    }
}
