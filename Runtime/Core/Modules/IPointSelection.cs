using System;
using System.Collections.Generic;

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
    /// Un module qui montre des points peut n'en montrer que certains à la demande d'un autre (les points à voir du pas en
    /// cours d'un scénario). Enregistré dans <c>XpContext.Services</c> (ex. la visite Plateau 3D).
    /// </summary>
    public interface IPointFilter
    {
        /// <summary>Ne montre que les points <paramref name="ids"/> (null : tous, comme sans filtre).</summary>
        void ShowOnly(ICollection<string> ids);

        /// <summary>Ferme le point ouvert (fenêtre, zoom) : vue d'ensemble, ex. en entrant dans un autre pas.</summary>
        void CloseOpen();
    }

    /// <summary>
    /// Un module qui montre des points peut leur faire « attirer l'œil » à la demande d'un autre (voir <see cref="IPointFilter"/>
    /// pour n'en montrer que certains).
    /// </summary>
    public interface IPointAttention
    {
        /// <summary>Allume (vrai) ou éteint l'effet d'attention du point <paramref name="id"/> ; id inconnu ignoré.</summary>
        void SetAttention(string id, bool on);
    }
}
