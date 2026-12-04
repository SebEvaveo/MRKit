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

        /// <summary>Retour à la vue d'ensemble.</summary>
        void ResetFocus();
    }
}
