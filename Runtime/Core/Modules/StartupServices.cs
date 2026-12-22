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
        /// <summary>Un seul rôle (fiche, réseau) : pas de présentateur, un seul bouton qui rejoint le groupe.</summary>
        bool SingleRole { get; }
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

    /// <summary>Hauteur de la table vérifiée sur la vraie, une main posée à plat dessus (module de table).</summary>
    public interface ITableHeightCheck
    {
        /// <summary>Le plateau est sur une table scannée dont la hauteur n'a pas été vérifiée depuis le lancement.</summary>
        bool Needed { get; }

        /// <summary>Main tenue sur la table, de 0 à 1.</summary>
        float Progress { get; }

        /// <summary>Garder la hauteur du scan, sans la vérifier.</summary>
        void Skip();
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

    /// <summary>Les couleurs de l'XP (fiche : primaire, accent, fond), pour les éléments 3D du Kit.</summary>
    public readonly struct ThemePalette
    {
        public readonly Color Primary;
        public readonly Color Accent;
        public readonly Color Background;

        public ThemePalette(Color primary, Color accent, Color background)
        {
            Primary = primary;
            Accent = accent;
            Background = background;
        }

        /// <summary>Texte lisible sur le fond : clair sur fond sombre, sombre sur fond clair.</summary>
        public Color Text => Background.grayscale < 0.5f ? new Color(0.96f, 0.96f, 0.96f, 1f) : new Color(0.08f, 0.08f, 0.08f, 1f);
    }

    /// <summary>
    /// Élément 3D du Kit qui suit toute la palette de l'XP (étiquettes, puces, fonds), pas seulement la couleur primaire.
    /// Un composant du Kit qui l'implémente s'abonne à <see cref="MRThemePalette"/> : il prend la palette même s'il est
    /// créé après le démarrage (points d'un parcours posés par le contenu).
    /// </summary>
    public interface IThemePalette
    {
        void SetPalette(ThemePalette palette);
    }

    /// <summary>
    /// Palette de l'XP en cours, posée par le point d'entrée (<c>XpBootstrap</c>) dès que la fiche est lue et retirée à
    /// sa fin. Les éléments créés plus tard la lisent dans <see cref="Current"/> ; <see cref="Changed"/> suit un
    /// changement d'XP (Hub).
    /// </summary>
    public static class MRThemePalette
    {
        public static ThemePalette? Current { get; private set; }
        public static event Action<ThemePalette?> Changed;

        public static void Set(ThemePalette palette)
        {
            Current = palette;
            Changed?.Invoke(palette);
        }

        public static void Clear()
        {
            Current = null;
            Changed?.Invoke(null);
        }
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
