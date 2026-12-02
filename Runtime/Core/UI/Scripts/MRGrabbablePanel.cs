using System;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Root of a kit panel that the user can grab by its handle bar (ray or hand) and put anywhere. The
    /// <see cref="XRGrabInteractable"/> on this object only listens to the handle's collider, so clicks on the
    /// panel's buttons never grab it. Code that places panels on its own asks <see cref="Moved"/> first: once the
    /// user has put a panel somewhere, it stays there. The handle and body colliders follow the panel's size through
    /// <see cref="MRPanelColliders"/> (on the document).
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    public sealed class MRGrabbablePanel : MonoBehaviour
    {
        [Tooltip("While held, the panel stays upright and turned towards the viewer; the grabbed point stays on the hand / ray (MRUprightGrabTransformer).")]
        [SerializeField]
        bool m_Upright = true;

        XRGrabInteractable m_Grab;
        VisualElement m_Bar;
        int m_Hovers;

        /// <summary>True once the user has grabbed the panel (until <see cref="ForgetMove"/>).</summary>
        public bool Moved { get; private set; }

        /// <summary>True while a hand or a ray holds the panel.</summary>
        public bool Held => m_Grab != null && m_Grab.isSelected;

        /// <summary>Raised when the user grabs the panel.</summary>
        public event Action Grabbed;

        void Awake()
        {
            m_Grab = GetComponent<XRGrabInteractable>();
            m_Grab.selectEntered.AddListener(OnGrab);
            m_Grab.selectExited.AddListener(OnRelease);
            m_Grab.hoverEntered.AddListener(OnHoverEnter);
            m_Grab.hoverExited.AddListener(OnHoverExit);
            if (m_Upright)
            {
                // Upright and facing the viewer, the grabbed point kept exactly on the hand / ray: done inside XRI's
                // pipeline by a grab transformer, registered here so XRI never adds its default one for one hand.
                if (!TryGetComponent<MRUprightGrabTransformer>(out var upright))
                    upright = gameObject.AddComponent<MRUprightGrabTransformer>();
                m_Grab.AddSingleGrabTransformer(upright);
                m_Grab.trackRotation = true;   // The transformer gives the rotation; XRI must apply it.
            }
        }

        void OnDestroy()
        {
            if (m_Grab == null)
                return;
            m_Grab.selectEntered.RemoveListener(OnGrab);
            m_Grab.selectExited.RemoveListener(OnRelease);
            m_Grab.hoverEntered.RemoveListener(OnHoverEnter);
            m_Grab.hoverExited.RemoveListener(OnHoverExit);
        }

        void OnDisable()
        {
            m_Hovers = 0;
            ShowBar();
        }

        void OnGrab(SelectEnterEventArgs _)
        {
            Moved = true;
            ShowBar();
            Grabbed?.Invoke();
        }

        void OnRelease(SelectExitEventArgs _) => ShowBar();

        void OnHoverEnter(HoverEnterEventArgs _)
        {
            m_Hovers++;
            ShowBar();
        }

        void OnHoverExit(HoverExitEventArgs _)
        {
            m_Hovers = Mathf.Max(0, m_Hovers - 1);
            ShowBar();
        }

        /// <summary>
        /// The bar under the panel tells when it can be taken: lit while a ray or a hand is on the handle
        /// (<c>mr-grab--ready</c>), brighter while held (<c>mr-grab--held</c>). Without it nobody can tell whether the
        /// hand is close enough.
        /// </summary>
        void ShowBar()
        {
            if (m_Bar == null || m_Bar.panel == null)
            {
                var document = GetComponentInChildren<UIDocument>(true);
                m_Bar = document != null ? MRPanelColliders.Shallowest(document.rootVisualElement, "grab") : null;
                if (m_Bar == null)
                    return;
            }
            var held = m_Grab != null && m_Grab.isSelected;
            m_Bar.EnableInClassList("mr-grab--held", held);
            m_Bar.EnableInClassList("mr-grab--ready", !held && m_Hovers > 0);
        }

        /// <summary>Lets automatic placement take the panel again (e.g. a new content opens elsewhere).</summary>
        public void ForgetMove() => Moved = false;

        /// <summary>The grabbable root above <paramref name="part"/>, or the part itself if it is not in one.</summary>
        public static Transform RootOf(Component part)
        {
            var grabbable = part != null ? part.GetComponentInParent<MRGrabbablePanel>(true) : null;
            return grabbable != null ? grabbable.transform : part != null ? part.transform : null;
        }
    }
}
