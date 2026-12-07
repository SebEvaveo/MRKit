using Evaveo.MRKit.Core;
using Evaveo.MRKit.Flow;
using UnityEngine;

namespace Evaveo.MRKit.Plateau3D
{
    /// <summary>
    /// Partie de contenu d'une XP Plateau 3D (lancée par <c>XpContent</c>) : lie la maquette (<see cref="CarteBoard"/>
    /// du plateau) à l'état partagé et monte la visite (<see cref="Plateau3DVisit"/> : menu, frise, cartels). Tous les
    /// textes viennent de la carte et des packs ; aucune ligne de code propre à l'XP.
    /// </summary>
    public sealed class Plateau3DContent : MonoBehaviour, IXpContent
    {
        [Tooltip("Interface de visite ; vide = celle de cet objet.")]
        [SerializeField] Plateau3DVisit m_Visit;

        CarteBoard m_Board;

        public void Begin(XpContext ctx)
        {
            m_Board = ctx.Board != null ? ctx.Board.GetComponentInChildren<CarteBoard>(true) : null;
            if (m_Board == null) { MRKitLog.Error("plateau3d: pas de CarteBoard sur le plateau"); return; }
            m_Board.Bind(ctx);
            if (m_Visit == null) m_Visit = GetComponent<Plateau3DVisit>();
            if (m_Visit != null) m_Visit.Begin(m_Board, ctx);
            else MRKitLog.Error("plateau3d: pas de Plateau3DVisit sur l'objet du contenu");
        }

        public void End()
        {
            if (m_Visit != null) m_Visit.End();
            if (m_Board != null) m_Board.Bind(null);
            m_Board = null;
        }
    }
}
