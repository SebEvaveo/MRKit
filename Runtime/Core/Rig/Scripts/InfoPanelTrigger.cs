using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace UnityEngine.XR.Templates.MRTTabletopAssets
{
    /// <summary>
    /// Makes an object open an <see cref="InfoPanel"/> when pinched (hand ray or near pinch) or
    /// selected with a controller. Pinching it again closes the panel. Needs a collider for the
    /// interactors to hit.
    /// </summary>
    [RequireComponent(typeof(XRSimpleInteractable))]
    public class InfoPanelTrigger : MonoBehaviour
    {
        [SerializeField]
        [Tooltip("Panel to open. Found in the scene when left empty.")]
        InfoPanel m_Panel;

        [SerializeField]
        InfoPanelContent m_Content = new();

        XRSimpleInteractable m_Interactable;

        public InfoPanelContent content => m_Content;

        void Awake()
        {
            m_Interactable = GetComponent<XRSimpleInteractable>();
            if (m_Panel == null)
                m_Panel = FindAnyObjectByType<InfoPanel>(FindObjectsInactive.Include);
            if (m_Panel == null)
                Debug.LogError($"InfoPanelTrigger on '{name}': no InfoPanel in the scene; nothing will open.", this);
        }

        void OnEnable() => m_Interactable.selectEntered.AddListener(OnSelectEntered);

        void OnDisable() => m_Interactable.selectEntered.RemoveListener(OnSelectEntered);

        void OnSelectEntered(SelectEnterEventArgs args)
        {
            if (m_Panel != null)
                m_Panel.Toggle(m_Content);
        }
    }
}
