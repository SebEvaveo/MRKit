using System;
using UnityEngine;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>
    /// Cible posée sur un coin de la table pour en donner le cap (colocalisation). Implémentée par un composant du
    /// prefab de cible (ex. <c>PoiPoint</c> du module Poi) : le module Colocation n'a pas à le connaître.
    /// </summary>
    public interface ICornerTarget : IThemeTint
    {
        /// <summary>Levé quand l'utilisateur choisit la cible (rayon ou toucher).</summary>
        event Action Picked;

        void SetLabel(string text);
    }
}
