using System;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>
    /// Un module qui montre des points touchables (ex. la visite Plateau 3D) annonce le point ouvert sur ce casque, pour
    /// qu'un autre module (le scénario d'une XP en données) y réagisse sans dépendre de lui. Enregistré dans
    /// <c>XpContext.Services</c>.
    /// </summary>
    public interface IPointSelection
    {
        /// <summary>Identifiant du point ouvert (ex. « D01 »).</summary>
        event Action<string> PointSelected;
    }

    /// <summary>
    /// Un module qui montre des points peut leur faire « attirer l'œil » à la demande d'un autre (points à voir, point
    /// désigné par un guide). Enregistré dans <c>XpContext.Services</c> (ex. la visite Plateau 3D).
    /// </summary>
    public interface IPointAttention
    {
        /// <summary>Allume (vrai) ou éteint l'effet d'attention du point <paramref name="id"/> ; id inconnu ignoré.</summary>
        void SetAttention(string id, bool on);
    }
}
