using UnityEngine;

namespace Evaveo.MRKit.Lighting
{
    /// <summary>
    /// Pas cuit (Kit Lighting, 2026-12-08) : ce qui est sous cet objet bouge ou s'anime (personnages, bateaux qui
    /// tanguent…). La cuisson ne lui donne ni lightmap ni ombre cuite : il reste éclairé et ombré en temps réel.
    /// Tout le reste du plateau est cuit et porte son ombre dans le shadowmask. Ce qui est sous un <see cref="Animator"/>
    /// est traité pareil sans marqueur.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("MRKit/Pas cuit (objet mobile)")]
    public sealed class BakeExclude : MonoBehaviour
    {
        /// <summary>Le renderer bouge : sous un <see cref="BakeExclude"/> ou un <see cref="Animator"/>.</summary>
        public static bool IsMobile(Component c) =>
            c != null && (c.GetComponentInParent<BakeExclude>(true) != null || c.GetComponentInParent<Animator>(true) != null);
    }
}
