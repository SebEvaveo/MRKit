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
        [Tooltip("Le décalage vertical place le bas du panneau (et non son centre) : le panneau ne recouvre jamais la cible.")]
        [SerializeField] bool m_BottomAligned;

        [Header("Fil vers la cible (optionnel)")]
        [Tooltip("Fil du bas du panneau à la cible (LineRenderer posé par SetTether). Vide = pas de fil.")]
        [SerializeField] LineRenderer m_Tether;

        static readonly int k_BaseColor = Shader.PropertyToID("_BaseColor");
        Collider[] m_Colliders;
        MRGrabbablePanel m_Grab;
        bool m_WasHeld;

        public Transform Target => m_Target;
        public Vector3 Offset { get => m_Offset; set => m_Offset = value; }

        /// <summary>
        /// Attache <paramref name="panel"/> à <paramref name="target"/> (décalage en mètres, repère du cap de la cible) ;
        /// le panneau ne suit plus la tête. Rappelé avec une autre cible : il la suit à son tour (cartel d'un autre point).
        /// </summary>
        public static MRPanelAnchor Attach(MRButtonPanel panel, Transform target, Vector3 offset, bool faceViewer = true,
            bool bottomAligned = false)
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
            anchor.m_BottomAligned = bottomAligned;
            anchor.Place();
            return anchor;
        }

        void Awake() => m_Grab = GetComponent<MRGrabbablePanel>();

        /// <summary>
        /// Fil du bas du panneau jusqu'à la cible (<paramref name="material"/> : un matériau du projet, teinté par
        /// <paramref name="color"/> via un bloc de propriétés). Matériau nul : fil retiré.
        /// </summary>
        public void SetTether(Material material, Color color, float width)
        {
            if (material == null)
            {
                if (m_Tether != null) m_Tether.enabled = false;
                return;
            }
            if (m_Tether == null)
            {
                var go = new GameObject("Tether");
                go.transform.SetParent(transform, false);
                m_Tether = go.AddComponent<LineRenderer>();
                m_Tether.useWorldSpace = true;
                m_Tether.positionCount = 2;
                m_Tether.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                m_Tether.receiveShadows = false;
                m_Tether.numCapVertices = 2;
            }
            m_Tether.enabled = true;
            m_Tether.sharedMaterial = material;
            m_Tether.widthMultiplier = width;
            var block = new MaterialPropertyBlock();
            block.SetColor(k_BaseColor, color);
            m_Tether.SetPropertyBlock(block);
            UpdateTether();
        }

        void OnDisable()
        {
            if (m_Tether != null) m_Tether.enabled = false;
        }

        void OnEnable()
        {
            if (m_Tether != null && m_Tether.sharedMaterial != null) m_Tether.enabled = true;
        }

        // Bas du panneau : le bas de ses colliders (poignée et corps, à la taille du panneau), sinon son centre.
        bool TryBottom(out Vector3 bottom, out float below)
        {
            m_Colliders ??= GetComponentsInChildren<Collider>(true);
            var any = false;
            var b = new Bounds();
            foreach (var c in m_Colliders)
            {
                if (c == null || !c.enabled || !c.gameObject.activeInHierarchy) continue;
                if (!any) { b = c.bounds; any = true; }
                else b.Encapsulate(c.bounds);
            }
            below = any ? Mathf.Max(0f, transform.position.y - b.min.y) : 0f;
            bottom = transform.position - Vector3.up * below;
            return any;
        }

        void UpdateTether()
        {
            if (m_Tether == null || !m_Tether.enabled || m_Target == null) return;
            TryBottom(out var bottom, out _);
            m_Tether.SetPosition(0, bottom);
            m_Tether.SetPosition(1, m_Target.position);
        }

        void LateUpdate()
        {
            if (m_Target == null)
                return;
            var held = m_Grab != null && m_Grab.Held;
            if (held)
            {
                m_WasHeld = true;
                UpdateTether();
                return;
            }
            if (m_WasHeld)
            {
                // Lâché : la nouvelle place devient le décalage, toujours par rapport à la cible.
                m_WasHeld = false;
                var at = transform.position;
                if (m_BottomAligned && TryBottom(out var low, out _)) at = low;
                m_Offset = MRPanelPlacement.OffsetOf(m_Target.position, m_Target.rotation, at);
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
            if (m_BottomAligned && TryBottom(out _, out var below))
                transform.position = position + Vector3.up * below;
            UpdateTether();
        }
    }
}
