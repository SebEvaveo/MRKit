using UnityEngine;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// Réglages de la vérification de hauteur (<see cref="TableHeightCheck"/>), dans <c>Resources</c> et non sur la fiche :
    /// un champ de plus sur la fiche rendrait incompatibles les XP déjà publiées.
    /// </summary>
    [CreateAssetMenu(menuName = "MRKit/Réglages de hauteur de table")]
    public sealed class TableHeightSettings : ScriptableObject
    {
        [Tooltip("Demander la main sur la table à chaque lancement (casques dont le scan passe par une source propre : PICO).")]
        public bool Ask = true;
        [Tooltip("Rayon du bout du doigt (m) : du centre de l'articulation à la peau posée sur la table.")]
        [Min(0f)] public float TipRadius = 0.008f;
        [Tooltip("Écart maximal de hauteur (m) entre les quatre bouts de doigts : main à plat.")]
        [Min(0.005f)] public float MaxSpread = 0.03f;
        [Tooltip("Mouvement vertical (m) toléré pendant la mesure.")]
        [Min(0.002f)] public float StillHeight = 0.01f;
        [Tooltip("Glissement (m) toléré pendant la mesure.")]
        [Min(0.005f)] public float StillSlide = 0.03f;
        [Tooltip("Paume à l'horizontale : 1 = parfaitement à plat.")]
        [Range(0.5f, 1f)] public float PalmDown = 0.8f;
        [Tooltip("Durée (s) main immobile, à moins de Near d'une hauteur donnée par le scan.")]
        [Min(0.2f)] public float HoldNear = 1f;
        [Tooltip("Durée (s) main immobile, loin des hauteurs du scan.")]
        [Min(0.2f)] public float HoldFar = 2.5f;
        [Tooltip("Distance (m) à une hauteur du scan sous laquelle la durée courte suffit.")]
        [Min(0.01f)] public float Near = 0.08f;
        [Tooltip("Au-delà de cette distance (m) de toute hauteur du scan, ce n'est pas la table.")]
        [Min(0.1f)] public float MaxOff = 0.6f;
    }
}
