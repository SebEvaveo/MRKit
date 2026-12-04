using UnityEngine;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>
    /// Zoom d'une maquette sur un endroit, posé sur la maquette (ex. <c>BoardZoomPan</c> du module Table) et piloté par
    /// le contenu (module Content : composant <c>focus</c>, clés <c>xp.focus</c> / <c>xp.zoom</c>). Vue locale : chaque
    /// casque l'applique d'après l'état partagé.
    /// </summary>
    public interface IBoardFocus
    {
        /// <summary>Centre la maquette sur <paramref name="target"/> (un objet de la maquette) au zoom donné (1 = repos).</summary>
        void Focus(Transform target, double zoom);

        /// <summary>
        /// Idem, coupé à la forme d'une zone : <paramref name="shape"/> (un renderer de la maquette, vu de dessus) et
        /// <paramref name="extensions"/> (boîtes gardées en plus), au lieu de la seule fenêtre de la table. Forme nulle =
        /// <see cref="Focus(Transform, double)"/>.
        /// </summary>
        void Focus(Transform target, double zoom, Renderer shape, System.Collections.Generic.IReadOnlyList<BoxCollider> extensions);

        /// <summary>Retour à la vue d'ensemble.</summary>
        void ResetFocus();
    }
}
