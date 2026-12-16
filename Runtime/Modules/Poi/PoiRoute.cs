using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.Poi
{
    /// <summary>
    /// Un trajet fixe en tirets (le chemin de l'eau, d'une marchandise, d'une route) : la <see cref="PoiPath"/> de cet
    /// objet relie <see cref="m_Points"/> dans l'ordre tant que l'objet est actif. Montré / caché par l'activation de
    /// l'objet (ex. <c>show</c> / <c>hide</c> d'une entité du contenu dont c'est l'ancrage). Les points peuvent être des
    /// ancrages de la maquette ou des repères posés à la main.
    /// </summary>
    [RequireComponent(typeof(PoiPath))]
    public sealed class PoiRoute : MonoBehaviour
    {
        [Tooltip("Points du trajet, dans l'ordre (bases au sol, repère de la maquette).")]
        [SerializeField] List<Transform> m_Points = new();

        [Tooltip("Retracer à chaque image (points qui bougent) ; sinon une fois à l'activation.")]
        [SerializeField] bool m_Follow;

        PoiPath m_Path;
        readonly List<bool> m_Visible = new();
        readonly List<bool> m_Clear = new();

        PoiPath Path => m_Path != null ? m_Path : m_Path = GetComponent<PoiPath>();

        void OnEnable() => Draw();

        void OnDisable()
        {
            if (Path != null) Path.Hide();
        }

        void LateUpdate()
        {
            if (m_Follow) Draw();
        }

        /// <summary>Retrace le trajet entre les points actuels.</summary>
        public void Draw()
        {
            m_Visible.Clear();
            m_Clear.Clear();
            for (var i = 0; i < m_Points.Count; i++)
            {
                m_Visible.Add(true);
                // Garde autour des bouts et des points d'intérêt ; un simple repère de virage est traversé.
                var p = m_Points[i];
                m_Clear.Add(i == 0 || i == m_Points.Count - 1 || (p != null && p.GetComponentInChildren<PoiPoint>(true) != null));
            }
            Path.Show(m_Points, m_Visible, m_Clear);
        }
    }
}
