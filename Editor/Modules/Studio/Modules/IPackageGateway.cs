using System.Collections.Generic;

namespace Evaveo.MRKit.Editor
{
    /// <summary>Accès aux paquets Unity du projet (réel : Package Manager ; tests : faux).</summary>
    internal interface IPackageGateway
    {
        /// <summary>Paquet installé en version au moins <paramref name="minVersion"/> (vide = toute version).</summary>
        bool IsInstalled(string name, string minVersion);

        /// <summary>Version installée, null si absent.</summary>
        string InstalledVersion(string name);

        /// <summary>Une installation est en cours.</summary>
        bool Busy { get; }

        /// <summary>Installe ces paquets (« nom@version » ou « nom ») en une seule résolution.</summary>
        void Install(IReadOnlyList<string> packageIds);

        /// <summary>Erreur de la dernière installation, null si aucune.</summary>
        string LastError { get; }
    }
}
