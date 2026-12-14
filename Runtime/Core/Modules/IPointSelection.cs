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
}
