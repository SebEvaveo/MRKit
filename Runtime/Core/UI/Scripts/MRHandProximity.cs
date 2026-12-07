using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// One input at a time per hand: while the hand is close to something it can touch or grab (a panel, its handle,
    /// a point on the board), the far ray of the hand is switched off, so the finger and the ray never fight over the
    /// same panel. The ray comes back once the hand moves away. Put it on the hand's interaction group.
    /// </summary>
    public sealed class MRHandProximity : MonoBehaviour
    {
        [Tooltip("The hand's ray (and near grab) interactor: its far casting is switched off near interactables.")]
        [SerializeField]
        NearFarInteractor m_NearFar;

        [Tooltip("Where the hand is measured from (the finger tip). Empty: the Near-Far interactor itself.")]
        [SerializeField]
        Transform m_Tip;

        [Tooltip("Distance (metres) from an interactable under which the ray is off.")]
        [SerializeField, Range(0.02f, 0.4f)]
        float m_Radius = 0.12f;

        [Tooltip("Extra distance before the ray comes back, so it does not flicker at the edge.")]
        [SerializeField, Range(0f, 0.2f)]
        float m_Hysteresis = 0.04f;

        [Tooltip("Physics layers of the interactables' colliders.")]
        [SerializeField]
        LayerMask m_Layers = 1;

        readonly Collider[] m_Hits = new Collider[16];
        bool m_Near;
        // The hand's aim guard owns far casting (aim valid and not near): near is handed to it. No guard (controller):
        // far casting is written here.
        UnityEngine.XR.Templates.MRTTabletopAssets.HandAimRayGuard m_Guard;

        void Awake()
        {
            if (m_NearFar != null && m_NearFar.transform.parent != null)
                m_Guard = m_NearFar.transform.parent.GetComponentInChildren<UnityEngine.XR.Templates.MRTTabletopAssets.HandAimRayGuard>(true);
        }

        void OnDisable()
        {
            m_Near = false;
            Apply();
        }

        void Update()
        {
            if (m_NearFar == null || !m_NearFar.isActiveAndEnabled)
                return;
            // Never cut the ray in the middle of something it is holding.
            if (m_NearFar.hasSelection && m_NearFar.enableFarCasting)
                return;
            var tip = m_Tip != null ? m_Tip.position : m_NearFar.transform.position;
            var near = Touchable(tip, m_Near ? m_Radius + m_Hysteresis : m_Radius);
            if (near == m_Near)
                return;
            m_Near = near;
            Apply();
        }

        void Apply()
        {
            if (m_Guard != null)
                m_Guard.FarSuppressed = m_Near;
            else if (m_NearFar != null)
                m_NearFar.enableFarCasting = !m_Near;
        }

        bool Touchable(Vector3 tip, float radius)
        {
            var manager = m_NearFar.interactionManager;
            if (manager == null)
                return false;
            var count = Physics.OverlapSphereNonAlloc(tip, radius, m_Hits, m_Layers, QueryTriggerInteraction.Collide);
            for (var i = 0; i < count; i++)
            {
                if (manager.TryGetInteractableForCollider(m_Hits[i], out var interactable) && interactable is Component c && c.gameObject.activeInHierarchy)
                    return true;
            }
            return false;
        }
    }
}
