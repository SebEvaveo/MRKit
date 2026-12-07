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
        [Tooltip("Billboard : tourné vers le visiteur à chaque image. Décoché (défaut) : orientation fixe dans le repère " +
                 "de la cible (m_LocalRotation), choisie une fois à l'attache — le panneau ne bouge plus quand on tourne autour.")]
        [SerializeField] bool m_FaceViewer;
        [Tooltip("Orientation fixe, dans le repère du cap de la cible (sans billboard).")]
        [SerializeField] Quaternion m_LocalRotation = Quaternion.identity;
        [Tooltip("Le décalage vertical place le bas du panneau (et non son centre) : le panneau ne recouvre jamais la cible.")]
        [SerializeField] bool m_BottomAligned;

        [Header("Fil vers la cible (optionnel)")]
        [Tooltip("Fil du bas du panneau à la cible (LineRenderer posé par SetTether). Vide = pas de fil.")]
        [SerializeField] LineRenderer m_Tether;

        static readonly int k_BaseColor = Shader.PropertyToID("_BaseColor");
        Collider[] m_Colliders;
        Transform m_TetherEnd;
        MRGrabbablePanel m_Grab;
        bool m_WasHeld;

        public Transform Target => m_Target;
        public Vector3 Offset { get => m_Offset; set => m_Offset = value; }

        /// <summary>
        /// Attache <paramref name="panel"/> à <paramref name="target"/> (décalage en mètres, repère du cap de la cible) ;
        /// le panneau ne suit plus la tête. Rappelé avec une autre cible : il la suit à son tour (cartel d'un autre point).
        /// </summary>
        public static MRPanelAnchor Attach(MRButtonPanel panel, Transform target, Vector3 offset, bool faceViewer = false,
            bool bottomAligned = false, Quaternion? localRotation = null)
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
            anchor.m_LocalRotation = localRotation ?? anchor.FacingNow(target, offset);
            anchor.Place();
            return anchor;
        }

        /// <summary>
        /// Preset Kit « pupitre au bord du plateau » (comme Experis) : au bord de <paramref name="frame"/> côté visiteur,
        /// <paramref name="along"/> en fraction de la demi-largeur, marge et hauteur en mètres, face au visiteur et incliné
        /// de <paramref name="tilt"/> degrés ; fixe dans le repère du plateau (il suit le plateau, pas la tête).
        /// </summary>
        public static MRPanelAnchor AttachToEdge(MRButtonPanel panel, Transform board, MRBoardFrame frame, float along,
            float margin, float height, float tilt, bool faceViewer = false) =>
            Attach(panel, board, frame.At(along, margin, height), faceViewer, false, frame.EdgeRotation(tilt));

        // Face au visiteur tel qu'il est maintenant, exprimé dans le repère du cap de la cible : figé ensuite.
        Quaternion FacingNow(Transform target, Vector3 offset)
        {
            var camera = XrUiSetup.ResolveCamera();
            var yaw = MRPanelPlacement.Yaw(target.rotation);
            var position = target.position + yaw * offset;
            var facing = camera != null ? Vector3.ProjectOnPlane(position - camera.transform.position, Vector3.up) : yaw * Vector3.forward;
            if (facing.sqrMagnitude < 1e-4f) facing = yaw * Vector3.forward;
            return Quaternion.Inverse(yaw) * Quaternion.LookRotation(facing.normalized, Vector3.up);
        }

        void Awake() => m_Grab = GetComponent<MRGrabbablePanel>();

        /// <summary>
        /// Fil du bas du panneau jusqu'à la cible (<paramref name="material"/> : un matériau du projet, teinté par
        /// <paramref name="color"/> via un bloc de propriétés). Matériau nul : fil retiré.
        /// </summary>
        public void SetTether(Material material, Color color, float width, Transform end = null)
        {
            m_TetherEnd = end;
            if (material == null)
            {
                if (m_Tether != null)
                {
                    m_Tether.enabled = false;
                    m_Tether.sharedMaterial = null;   // OnEnable ne le rallume plus
                }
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
            Physics.SyncTransforms();   // bornes des colliders à jour de la pose qu'on vient de donner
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
            m_Tether.SetPosition(1, (m_TetherEnd != null ? m_TetherEnd : m_Target).position);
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
                m_LocalRotation = Quaternion.Inverse(MRPanelPlacement.Yaw(m_Target.rotation)) * transform.rotation;
                if (m_Grab != null) m_Grab.ForgetMove();
            }
            Place();
        }

        void Place()
        {
            if (m_Target == null)
                return;
            Vector3 position;
            Quaternion rotation;
            if (m_FaceViewer)
            {
                var camera = XrUiSetup.ResolveCamera();
                var head = camera != null ? camera.transform.position : (Vector3?)null;
                MRPanelPlacement.Anchored(m_Target.position, m_Target.rotation, m_Offset, head, out position, out rotation);
            }
            else
            {
                var yaw = MRPanelPlacement.Yaw(m_Target.rotation);
                position = m_Target.position + yaw * m_Offset;
                rotation = yaw * m_LocalRotation;
            }
            transform.SetPositionAndRotation(position, rotation);
            if (m_BottomAligned && TryBottom(out _, out var below))
                transform.position = position + Vector3.up * below;
            UpdateTether();
        }
    }
}
