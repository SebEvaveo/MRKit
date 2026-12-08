using UnityEngine;

namespace Evaveo.MRKit.Behaviour
{
    /// <summary>
    /// Roulis et tangage d'un bateau à l'arrêt (Kit, 2026-12-08) : l'objet se balance sur place autour de sa rotation
    /// de repos, deux sinusoïdes de périodes différentes (jamais deux fois le même mouvement d'affilée). Ni déplacement
    /// ni changement de cap : la position, le cap et l'échelle posés dans la scène restent ceux de l'instance.
    /// <para>
    /// En Play seulement (hors Play, l'objet reste tel qu'il est posé, rien n'est enregistré dans la scène) ; la
    /// rotation de repos est relue à chaque activation et rendue à la désactivation. Le pivot est l'origine de
    /// l'objet : la ligne de flottaison du modèle. Décaler <see cref="m_Phase"/> d'un bateau à l'autre pour qu'ils ne
    /// se balancent pas ensemble.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("MRKit/Roulis de bateau")]
    public sealed class BoatRock : MonoBehaviour
    {
        public enum Axis { X, Z }

        [SerializeField, Tooltip("Axe de la longueur du bateau (espace local) : le roulis tourne autour, le tangage autour de l'autre.")]
        Axis m_Length = Axis.X;
        [SerializeField, Tooltip("Roulis : amplitude (degrés) et période (secondes).")]
        Vector2 m_Roll = new Vector2(3f, 4.2f);
        [SerializeField, Tooltip("Tangage : amplitude (degrés) et période (secondes).")]
        Vector2 m_Pitch = new Vector2(1.2f, 5.7f);
        [SerializeField, Tooltip("Décalage dans le temps (secondes), différent pour chaque bateau.")]
        float m_Phase;

        Quaternion m_Rest;

        /// <summary>Angles (degrés) autour des axes locaux X et Z au temps <paramref name="time"/>.</summary>
        public static Vector3 Angles(float time, Axis length, Vector2 roll, Vector2 pitch)
        {
            float r = Wave(time, roll), p = Wave(time, pitch);
            return length == Axis.X ? new Vector3(r, 0f, p) : new Vector3(p, 0f, r);
        }

        static float Wave(float time, Vector2 ampPeriod) =>
            ampPeriod.y > 0f ? ampPeriod.x * Mathf.Sin(2f * Mathf.PI * time / ampPeriod.y) : 0f;

        void OnEnable() => m_Rest = transform.localRotation;

        void OnDisable() => transform.localRotation = m_Rest;

        void Update()
        {
            var a = Angles(Time.time + m_Phase, m_Length, m_Roll, m_Pitch);
            transform.localRotation = m_Rest * Quaternion.Euler(a);
        }
    }
}
