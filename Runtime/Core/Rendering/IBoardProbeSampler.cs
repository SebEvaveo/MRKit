using UnityEngine;
using UnityEngine.Rendering;

namespace Evaveo.MRKit.Core
{
    /// <summary>
    /// Éclairage par probes d'un plateau qui bouge (Kit, 2026-12-17) : donne la lumière des probes cuites avec le plateau
    /// en un point du monde, tournée de la rotation actuelle du plateau. Implémenté par <c>BoardLightProbes</c> (Lighting),
    /// lu par ce qui dessine sans renderer (<c>Graphics.RenderMesh</c> : balisage de chantier…) et ne peut donc pas être
    /// suivi par lui. Interface du Core pour qu'aucun module n'ait à référencer Lighting : la trouver par
    /// <c>GetComponentInParent&lt;IBoardProbeSampler&gt;()</c>.
    /// </summary>
    public interface IBoardProbeSampler
    {
        /// <summary>
        /// Lumière au point <paramref name="worldPosition"/>. Faux si la variante montrée n'a pas de probes : garder
        /// alors l'éclairage par défaut.
        /// </summary>
        bool TrySample(Vector3 worldPosition, out SphericalHarmonicsL2 sh);
    }
}
