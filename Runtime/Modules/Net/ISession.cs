using Evaveo.MRKit.Core.Modules;
namespace Evaveo.MRKit.Net
{
    /// <summary>
    /// La session réseau d'une expérience, telle que le contenu et les autres modules la voient : le rôle tenu
    /// maintenant (il change si l'hôte disparaît et qu'un participant reprend la main) et la session active, hôte ou
    /// participant (null en solo ou pendant une recherche).
    /// </summary>
    public interface ISession
    {
        NetRole Role { get; }

        HostSession Host { get; }

        ParticipantSession Participant { get; }
    }
}
