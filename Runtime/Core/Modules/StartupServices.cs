using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>Choix du rôle au démarrage (module réseau) : libellés des boutons et choix.</summary>
    public interface IRoleChoice
    {
        string HostLabel { get; }
        string ParticipantLabel { get; }
        void Choose(NetRole role);
    }

    /// <summary>Cap de la table donné en pinçant deux coins (module de colocalisation).</summary>
    public interface ICornerPicking
    {
        bool NeedsCorners { get; }

        /// <summary>Coins déjà pincés (0, 1).</summary>
        int Picked { get; }

        void RestartCorners();

        /// <summary>Redonner le cap (menu de l'XP, panneau d'accueil).</summary>
        void Reorient();
    }

    /// <summary>Où le plateau est posé (module de table) : « Table », « Front »… ; null tant qu'il ne l'est pas.</summary>
    public interface IBoardSurface
    {
        string Surface { get; }
    }

    /// <summary>Élément de contenu qui prend la couleur primaire de l'XP (points d'intérêt, chemins).</summary>
    public interface IThemeTint
    {
        void SetColor(Color color);
    }

    /// <summary>
    /// Moments du démarrage auxquels un module se branche sans être sur la fiche (variante navigateur) : le panneau
    /// d'accueil est prêt, le contenu commence sur son plateau. Levés par le point d'entrée.
    /// </summary>
    public static class StartupEvents
    {
        public static event Action<UIDocument> WelcomePanelReady;

        /// <summary>(objet du point d'entrée, plateau).</summary>
        public static event Action<GameObject, Transform> ContentStarted;

        public static void RaiseWelcomePanelReady(UIDocument panel) => WelcomePanelReady?.Invoke(panel);

        public static void RaiseContentStarted(GameObject host, Transform board) => ContentStarted?.Invoke(host, board);
    }

    /// <summary>Ids des étapes de démarrage du Kit (espace de noms distinct des ids de modules).</summary>
    public static class StartupStepIds
    {
        public const string Permissions = "permissions";
        public const string Table = "table";
        public const string Role = "role";
        public const string Coloc = "coloc";
        public const string Content = "content";
    }
}
