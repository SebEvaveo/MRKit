using UnityEngine;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Trait de rappel (Kit, 2026-11-10) entre un panneau et ce qu'il décrit (ex. la fiche d'un monument et son point
    /// d'intérêt) : un <see cref="LineRenderer"/> en espace monde, mis à jour chaque image, visible en Editor.
    /// Sans extrémité, le trait est masqué.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(LineRenderer))]
    public sealed class MRLeaderLine : MonoBehaviour
    {
        [SerializeField] Transform m_From;
        [Tooltip("Décalage du départ, dans le repère de « De » (ex. bord du panneau).")]
        [SerializeField] Vector3 m_FromOffset;
        [SerializeField] Transform m_To;
        [SerializeField] Vector3 m_ToOffset;

        LineRenderer m_Line;

        public void SetEnds(Transform from, Transform to)
        {
            m_From = from;
            m_To = to;
        }

        void OnEnable()
        {
            m_Line = GetComponent<LineRenderer>();
            m_Line.useWorldSpace = true;
            m_Line.positionCount = 2;
        }

        void LateUpdate()
        {
            if (m_Line == null)
                return;
            bool shown = m_From != null && m_To != null && m_From.gameObject.activeInHierarchy && m_To.gameObject.activeInHierarchy;
            m_Line.enabled = shown;
            if (!shown)
                return;
            m_Line.SetPosition(0, m_From.TransformPoint(m_FromOffset));
            m_Line.SetPosition(1, m_To.TransformPoint(m_ToOffset));
        }
    }
}
