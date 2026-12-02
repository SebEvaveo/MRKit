using UnityEngine;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>
    /// Ancre par défaut du contenu quand aucun module de placement n'est activé : devant l'utilisateur, à une hauteur
    /// donnée au-dessus du sol, tournée vers lui.
    /// </summary>
    public sealed class FrontAnchor : IContentAnchor
    {
        readonly float m_Distance;
        readonly float m_Height;

        public FrontAnchor(Transform anchor, float distance, float height)
        {
            Anchor = anchor;
            m_Distance = distance;
            m_Height = height;
        }

        public Transform Anchor { get; }

        public void PlaceInFront(Vector3 headPosition, Vector3 headForward)
        {
            var forward = Vector3.ProjectOnPlane(headForward, Vector3.up);
            if (forward.sqrMagnitude < 1e-6f) forward = Vector3.forward;
            forward.Normalize();
            var position = headPosition + forward * m_Distance;
            position.y = m_Height;
            Anchor.SetPositionAndRotation(position, Quaternion.LookRotation(-forward, Vector3.up));
        }
    }
}
