using UnityEngine;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Tient un panneau du Kit attaché à une cible du monde (le plateau, un point d'intérêt) au lieu de la tête : le
    /// panneau reste à <see cref="Offset"/> de la cible, dans le repère de son cap (le plateau tourne, le panneau suit),
    /// debout et tourné vers le visiteur. Déplacé à la main, il garde sa nouvelle place par rapport à la cible.
    /// Posé sur la racine saisissable du panneau par <see cref="Attach"/>.
    /// </summary>
    public sealed class MRPanelAnchor : MonoBehaviour
    {
        [Tooltip("Cible suivie (plateau, point d'intérêt).")]
        [SerializeField] Transform m_Target;
        [Tooltip("Décalage en mètres dans le repère du cap de la cible (x droite, y haut, z avant).")]
        [SerializeField] Vector3 m_Offset;
        [Tooltip("Tourné vers le visiteur (sinon : le cap de la cible).")]
        [SerializeField] bool m_FaceViewer = true;

        MRGrabbablePanel m_Grab;
        bool m_WasHeld;

        public Transform Target => m_Target;
        public Vector3 Offset { get => m_Offset; set => m_Offset = value; }

        /// <summary>
        /// Attache <paramref name="panel"/> à <paramref name="target"/> (décalage en mètres, repère du cap de la cible) ;
        /// le panneau ne suit plus la tête. Rappelé avec une autre cible : il la suit à son tour (cartel d'un autre point).
        /// </summary>
        public static MRPanelAnchor Attach(MRButtonPanel panel, Transform target, Vector3 offset, bool faceViewer = true)
        {
            if (panel == null || target == null)
                return null;
            panel.Follow = false;
            var root = MRGrabbablePanel.RootOf(panel);
            if (!root.TryGetComponent(out MRPanelAnchor anchor))
                anchor = root.gameObject.AddComponent<MRPanelAnchor>();
            anchor.m_Target = target;
            anchor.m_Offset = offset;
            anchor.m_FaceViewer = faceViewer;
            anchor.Place();
            return anchor;
        }

        void Awake() => m_Grab = GetComponent<MRGrabbablePanel>();

        void LateUpdate()
        {
            if (m_Target == null)
                return;
            var held = m_Grab != null && m_Grab.Held;
            if (held)
            {
                m_WasHeld = true;
                return;
            }
            if (m_WasHeld)
            {
                // Lâché : la nouvelle place devient le décalage, toujours par rapport à la cible.
                m_WasHeld = false;
                m_Offset = MRPanelPlacement.OffsetOf(m_Target.position, m_Target.rotation, transform.position);
                if (m_Grab != null) m_Grab.ForgetMove();
            }
            Place();
        }

        void Place()
        {
            if (m_Target == null)
                return;
            var camera = XrUiSetup.ResolveCamera();
            var head = camera != null ? camera.transform.position : (Vector3?)null;
            MRPanelPlacement.Anchored(m_Target.position, m_Target.rotation, m_Offset, m_FaceViewer ? head : null,
                out var position, out var rotation);
            transform.SetPositionAndRotation(position, rotation);
        }
    }
}
