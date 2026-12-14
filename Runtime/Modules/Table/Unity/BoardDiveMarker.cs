using UnityEngine;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// Repère de plongée (<see cref="BoardDive.DiveAt"/>) qui porte ses propres réglages : chaque endroit de la maquette a
    /// l'échelle de ses modèles (un bâtiment grossi ×6 ne se plonge pas comme un autre ×2). Sans ce composant, le repère
    /// prend les réglages de <see cref="BoardDive"/>.
    /// </summary>
    public sealed class BoardDiveMarker : MonoBehaviour
    {
        [Tooltip("Facteur de plongée ici = 1 / échelle (monde) des modèles autour du repère. 0 = celui de BoardDive.")]
        [SerializeField, Min(0f)] float m_Scale;
        [Tooltip("Facteur des personnages grossis une fois plongé ici. 0 = celui de BoardDive.")]
        [SerializeField, Range(0f, 1f)] float m_OversizedFactor;

        public float Scale => m_Scale;
        public float OversizedFactor => m_OversizedFactor;
    }
}
