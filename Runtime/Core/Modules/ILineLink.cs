using System;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>
    /// Lien texte ligne à ligne entre deux machines du réseau local (balise + TCP). Fourni par le module réseau ; un
    /// module qui en a besoin sans dépendre du réseau (réglage des mains en direct) passe par <see cref="LineLinks"/>.
    /// </summary>
    public interface ILineLink
    {
        bool Connected { get; }
        string HostAddress { get; }
        void StartHost();
        void StartClient();
        void Stop();
        void Send(string line);
        void Pump();
        bool TryReceive(out int peer, out string line);
    }

    /// <summary>Fabrique de <see cref="ILineLink"/>, posée par le module réseau au chargement.</summary>
    public static class LineLinks
    {
        /// <summary>(service, port de balise, port TCP, journal) → lien ; null tant qu'aucun module réseau n'est chargé.</summary>
        public static Func<string, int, int, Action<string>, ILineLink> Factory { get; set; }

        public static ILineLink Create(string service, int beaconPort, int tcpPort, Action<string> log)
        {
            if (Factory == null)
                throw new InvalidOperationException("LineLinks : aucun module réseau n'a fourni de lien (module Net absent).");
            return Factory(service, beaconPort, tcpPort, log);
        }
    }
}
