using UnityEngine;
using UnityEngine.InputSystem;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Bouton « Ma place » (Kit, tiré d'Egypte le 2026-12-08) : ramène le joueur à sa place prévue autour de la table, après un déplacement,
    /// une téléportation, ou un casque mis en route ailleurs. La place = <see cref="m_Spot"/> s'il est renseigné, sinon la
    /// pose du rig telle qu'elle est posée dans la scène (relevée au démarrage, avant tout déplacement) : la tête vient à
    /// la verticale de ce point, regard dans son axe. C'est le rig (<see cref="m_Origin"/>) qui bouge : lacet + translation
    /// horizontale, jamais d'inclinaison ni de hauteur (la hauteur reste celle de la tête réelle).
    /// <para>
    /// Avant (même jour) : la place était la tête 1 s après le Play ; un casque mis après coup (posé sur la table au
    /// lancement) ramenait à l'endroit où il était posé, pas devant la table.
    /// </para>
    /// <para>
    /// Branché sur un onglet de la barre « Carte » (<see cref="m_TabBar"/>, index <see cref="m_TabIndex"/>) : la barre est
    /// un <c>MRTabBar</c> du Kit ; <c>BoardZoomPan</c> n'a pas d'action pour cet index (None) et l'éteint après l'appui.
    /// </para>
    /// <para>
    /// Aussi sur la manette (2026-11-26), pour revenir sans être devant la table : boutons B et Y par défaut
    /// (<see cref="m_Bindings"/>, chemins Input System ; libres dans les actions XRI du projet).
    /// </para>
    /// </summary>
    public sealed class MRRigReset : MonoBehaviour
    {
        [SerializeField, Tooltip("Racine du rig VR (XR Origin) : c'est elle qu'on déplace.")] Transform m_Origin;
        [SerializeField, Tooltip("Caméra de la tête (enfant du rig).")] Transform m_Head;
        [SerializeField, Tooltip("Place cible (position au sol + cap). Vide = la pose du rig dans la scène, au démarrage.")] Transform m_Spot;
        [SerializeField, Tooltip("Barre d'onglets qui porte le bouton.")] MRTabBar m_TabBar;
        [SerializeField, Tooltip("Index de l'onglet « Ma place » dans la barre.")] int m_TabIndex = 7;
        [SerializeField, Tooltip("Boutons de manette (chemins Input System). Défaut : B (droite) et Y (gauche).")]
        string[] m_Bindings = { "<XRController>{RightHand}/secondaryButton", "<XRController>{LeftHand}/secondaryButton" };

        InputAction m_Button;

        bool m_HasHome;
        Vector3 m_HomePos;
        float m_HomeYaw;

        void Awake()
        {
            // pose du rig posée dans la scène, avant toute téléportation ou recentrage
            if (m_Origin == null) return;
            m_HomePos = m_Origin.position;
            m_HomeYaw = Yaw(m_Origin.forward);
            m_HasHome = true;
        }

        void OnEnable()
        {
            if (m_TabBar != null) m_TabBar.TabSelected += OnTab;
            m_Button = new InputAction("Ma place", InputActionType.Button);
            foreach (var b in m_Bindings)
                if (!string.IsNullOrEmpty(b))
                    m_Button.AddBinding(b);
            m_Button.performed += OnButton;
            m_Button.Enable();
        }

        void OnButton(InputAction.CallbackContext _) => ResetPlace();

        void OnDisable()
        {
            if (m_TabBar != null) m_TabBar.TabSelected -= OnTab;
            if (m_Button != null)
            {
                m_Button.performed -= OnButton;
                m_Button.Dispose();
                m_Button = null;
            }
        }

        void OnTab(int index)
        {
            if (index == m_TabIndex)
                ResetPlace();
        }

        static float Yaw(Vector3 forward) => Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;

        /// <summary>Ramène la tête à la place de départ (position horizontale et cap).</summary>
        [ContextMenu("Ma place")]
        public void ResetPlace()
        {
            if (m_Origin == null || m_Head == null)
                return;
            Vector3 targetPos;
            float targetYaw;
            if (m_Spot != null) { targetPos = m_Spot.position; targetYaw = Yaw(m_Spot.forward); }
            else if (m_HasHome) { targetPos = m_HomePos; targetYaw = m_HomeYaw; }
            else return;

            // 1. cap : tourner le rig autour de la tête
            float delta = Mathf.DeltaAngle(Yaw(m_Head.forward), targetYaw);
            m_Origin.RotateAround(m_Head.position, Vector3.up, delta);
            // 2. position : glisser le rig à plat pour que la tête tombe sur la place
            var move = targetPos - m_Head.position;
            move.y = 0f;
            m_Origin.position += move;
        }
    }
}
