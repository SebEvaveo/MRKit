using System;
using UnityEngine;

namespace Evaveo.MRKit.Diorama
{
    /// <summary>
    /// Horloge d'un système en orbite (maquette du système solaire…), posée sur le plateau ; les <see cref="OrbitMotion"/>
    /// la trouvent dans leurs parents. Elle compresse les durées réelles pour rester lisibles sans perdre leurs rapports :
    /// durée montrée = durée de référence montrée × (durée réelle / durée réelle de référence) ^ exposant. Exposant 1 =
    /// proportions réelles, 0,5 = écarts ramenés à leur racine carrée (Mercure / Neptune : 684 → 26), 0 = tout pareil.
    /// L'ordre et le sens restent toujours ceux du réel.
    /// <para>
    /// Le temps vient de l'horloge UTC (secondes depuis une date fixe) : chaque casque calcule la même position au même
    /// instant, sans rien échanger sur le réseau (horloges des casques synchronisées par le système).
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OrbitClock : MonoBehaviour
    {
        [Header("Révolutions (orbites)")]
        [Tooltip("Durée réelle de référence d'une orbite, en jours (365,25 = année terrestre).")]
        [SerializeField] float m_OrbitReferenceDays = 365.25f;
        [Tooltip("Durée montrée pour cette orbite de référence, en secondes.")]
        [SerializeField] float m_OrbitReferenceSeconds = 20f;

        [Header("Rotations (sur soi)")]
        [Tooltip("Durée réelle de référence d'un tour sur soi, en heures (23,93 = jour sidéral terrestre).")]
        [SerializeField] float m_SpinReferenceHours = 23.93f;
        [Tooltip("Durée montrée pour ce tour de référence, en secondes.")]
        [SerializeField] float m_SpinReferenceSeconds = 4f;

        [Header("Compression")]
        [Tooltip("1 = rapports réels ; 0,5 = écarts ramenés à leur racine carrée ; 0 = toutes les durées égales.")]
        [Range(0f, 1f)] [SerializeField] float m_Exponent = 0.5f;
        [Tooltip("Vitesse du temps (0 = figé, 1 = normal). Changer cette valeur en jeu fait sauter les positions.")]
        [SerializeField] float m_TimeScale = 1f;

        static readonly DateTime k_Epoch = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public float TimeScale { get => m_TimeScale; set => m_TimeScale = value; }

        /// <summary>Temps du système, en secondes (le même sur tous les casques).</summary>
        public double Now => (DateTime.UtcNow - k_Epoch).TotalSeconds * m_TimeScale;

        /// <summary>Durée montrée d'une orbite de <paramref name="realDays"/> jours (signe gardé ; 0 = immobile).</summary>
        public double OrbitSeconds(double realDays) => Compress(realDays, m_OrbitReferenceDays, m_OrbitReferenceSeconds, m_Exponent);

        /// <summary>Durée montrée d'un tour sur soi de <paramref name="realHours"/> heures (négatif = rétrograde).</summary>
        public double SpinSeconds(double realHours) => Compress(realHours, m_SpinReferenceHours, m_SpinReferenceSeconds, m_Exponent);

        /// <summary>Durée montrée = refShown × (|real| / refReal) ^ exponent, avec le signe de <paramref name="real"/>.</summary>
        public static double Compress(double real, double refReal, double refShown, double exponent)
        {
            if (real == 0 || refReal <= 0) return 0;
            return Math.Sign(real) * refShown * Math.Pow(Math.Abs(real) / refReal, exponent);
        }

        /// <summary>Angle (degrés, 0-360) atteint au temps <paramref name="t"/> par un mouvement de période <paramref name="period"/> s.</summary>
        public static float Angle(double t, double period, float phase = 0f)
        {
            if (period == 0) return phase;
            double turns = t / period;
            turns -= Math.Floor(turns);
            return (float)((turns * 360.0 + phase) % 360.0);
        }
    }
}
