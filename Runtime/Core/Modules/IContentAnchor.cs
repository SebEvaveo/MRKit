using UnityEngine;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>Où poser le contenu de l'XP : le plateau placé par un module, ou par défaut devant l'utilisateur.</summary>
    public interface IContentAnchor
    {
        Transform Anchor { get; }
    }

    /// <summary>La table réelle sous le contenu, mesurée par un module (taille, dessus dans le repère du plateau).</summary>
    public interface ITablePlacement
    {
        Vector2? Bounds { get; }

        Rect? Top { get; }
    }
}
