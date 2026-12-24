using System;
using System.Collections.Generic;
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
    /// <para>
    /// Pause (<see cref="Hold"/>, ex. <see cref="OrbitFocusPause"/> quand on vise un astre) : le temps ralentit puis
    /// s'arrête, et repart de là. Dans une partie à plusieurs, <see cref="OrbitShare"/> partage l'heure et la pause
    /// (<see cref="Share"/>) : viser un astre arrête le système pour tout le monde, au même endroit.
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

        [Header("Pause")]
        [Tooltip("Durée (secondes) du ralenti jusqu'à l'arrêt, et de la reprise, quand le système est mis en pause.")]
        [Range(0f, 2f)] [SerializeField] float m_EaseSeconds = 0.35f;

        [Header("Rangement")]
        [Tooltip("Durée (secondes) pour ramener chaque astre à sa place du prefab (Gather), et pour repartir.")]
        [Range(0f, 5f)] [SerializeField] float m_GatherSeconds = 1.5f;

        static readonly DateTime k_Epoch = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        static readonly double k_EpochSeconds = new DateTimeOffset(k_Epoch).ToUnixTimeMilliseconds() / 1000.0;

        public float TimeScale { get => m_TimeScale; set => m_TimeScale = value; }

        readonly HashSet<object> m_Holds = new HashSet<object>();
        float m_Speed = 1f;
        double m_Lost;      // secondes de temps réel retirées par les pauses
        int m_Frame = -1;
        bool m_Shared;
        bool m_Placed;      // m_Seconds posé sur l'heure partagée (la 1re fois : tout de suite, sans glisser)
        long m_SharedNow;
        OrbitPause m_Pause;
        double m_Seconds;   // temps montré quand il est partagé

        /// <summary>Vitesse de rattrapage (par seconde) du petit écart laissé par le réseau après un arrêt ou une reprise.</summary>
        const double k_CatchUp = 4.0;

        /// <summary>Durée du ralenti, en ms.</summary>
        public long EaseMs => (long)(m_EaseSeconds * 1000f);

        /// <summary>Heure partagée et pause commune, données à chaque image par <see cref="OrbitShare"/>.</summary>
        public void Share(long nowMs, OrbitPause pause)
        {
            m_Shared = true;
            m_SharedNow = nowMs;
            m_Pause = pause;
        }

        /// <summary>Retour à l'heure et à la pause de ce casque.</summary>
        public void Unshare()
        {
            m_Shared = false;
            m_Placed = false;
        }

        /// <summary>Vrai tant qu'au moins un demandeur tient le système en pause.</summary>
        public bool Held => m_Holds.Count > 0;

        /// <summary>Met en pause (<paramref name="hold"/> vrai) ou relâche, pour <paramref name="owner"/> : le système
        /// reste arrêté tant qu'un demandeur le tient.</summary>
        public void Hold(object owner, bool hold)
        {
            if (owner == null) return;
            if (hold) m_Holds.Add(owner);
            else m_Holds.Remove(owner);
        }

        /// <summary>
        /// Range les astres : chacun glisse sur son orbite jusqu'à sa place du prefab et y reste (il tourne toujours sur lui-même),
        /// puis repart vers sa position du moment. Pour demander de toucher un astre : tous arrêtés, bien séparés, à la
        /// même place sur tous les casques. À brancher sur un état du contenu (<c>StateTarget</c>, <c>Entered</c>).
        /// </summary>
        public void Gather(bool gather) => Gathering = gather;

        /// <summary>Les astres sont rangés ou en train de l'être.</summary>
        public bool Gathering { get; private set; }

        /// <summary>0 = chaque astre à sa position du moment, 1 = tous à leur place du prefab.</summary>
        public float Gathered { get { Advance(); return Mathf.SmoothStep(0f, 1f, m_Gathered); } }

        float m_Gathered;

        /// <summary>
        /// Angle d'orbite montré (degrés, 0 = place du prefab) pendant le rangement. <paramref name="from"/> : angle au dernier
        /// changement de sens, <paramref name="lag"/> : retard sur l'angle vrai à ce moment, ramenés à 0.
        /// </summary>
        public static float GatheredAngle(bool gathering, float gathered, float live, float from, float lag) =>
            gathering ? from * (1f - gathered) : live - lag * gathered;

        /// <summary>Temps du système, en secondes (le même sur tous les casques tant que personne n'a mis en pause).</summary>
        public double Now
        {
            get
            {
                Advance();
                return (m_Shared ? m_Seconds : (DateTime.UtcNow - k_Epoch).TotalSeconds - m_Lost) * m_TimeScale;
            }
        }

        // Une fois par image : vitesse vers 0 (pause) ou 1, le temps « perdu » s'accumule pendant le ralenti et l'arrêt.
        void Advance()
        {
            if (m_Frame == Time.frameCount) return;
            m_Frame = Time.frameCount;
            var dt = Time.unscaledDeltaTime;
            var target = m_Holds.Count > 0 || (m_Shared && m_Pause.Paused) ? 0f : 1f;
            m_Speed = m_EaseSeconds <= 0f ? target : Mathf.MoveTowards(m_Speed, target, dt / m_EaseSeconds);
            m_Lost += (1f - m_Speed) * dt;
            if (m_Shared) Follow(dt);
            m_Gathered = m_GatherSeconds <= 0f ? (Gathering ? 1f : 0f) : Mathf.MoveTowards(m_Gathered, Gathering ? 1f : 0f, dt / m_GatherSeconds);
        }

        // Heure partagée : avance à la vitesse montrée (ralenti compris), puis glisse sur l'heure commune une fois le ralenti fini.
        void Follow(float dt)
        {
            var common = m_Pause.TimeAt(m_SharedNow) / 1000.0 - k_EpochSeconds;
            if (!m_Placed || Math.Abs(common - m_Seconds) > 5.0)
            {
                m_Placed = true;
                m_Seconds = common;
                return;
            }
            m_Seconds += m_Speed * dt;
            if (m_Speed <= 0f || m_Speed >= 1f)
                m_Seconds += (common - m_Seconds) * Math.Min(1.0, k_CatchUp * dt);
        }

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
