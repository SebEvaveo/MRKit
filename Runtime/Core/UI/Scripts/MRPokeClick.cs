using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Clicks a panel's button with the finger. XRI presses the UI Toolkit button when the finger pokes the panel, but
    /// cancels the press (no click) when the finger leaves the panel's collider, which is what a real finger does. This
    /// component clicks the button under the finger as soon as the poke selects the panel, and swallows the late
    /// pointer-up that XRI may still send for that same press. Ray clicks are left alone.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    [RequireComponent(typeof(XRSimpleInteractable))]
    public sealed class MRPokeClick : MonoBehaviour
    {
        [Tooltip("After a finger click, pointer-ups on the panel are ignored for this long (seconds), so one poke is one click.")]
        [SerializeField, Range(0.1f, 1f)]
        float m_Debounce = 0.5f;

        UIDocument m_Document;
        XRSimpleInteractable m_Interactable;
        VisualElement m_Root;
        float m_LastClick = -10f;

        void Awake()
        {
            m_Document = GetComponent<UIDocument>();
            m_Interactable = GetComponent<XRSimpleInteractable>();
        }

        void OnEnable()
        {
            m_Interactable.selectEntered.AddListener(OnSelect);
            m_Root = m_Document.rootVisualElement;
            m_Root?.RegisterCallback<PointerUpEvent>(OnPointerUp, TrickleDown.TrickleDown);
        }

        void OnDisable()
        {
            m_Interactable.selectEntered.RemoveListener(OnSelect);
            m_Root?.UnregisterCallback<PointerUpEvent>(OnPointerUp, TrickleDown.TrickleDown);
        }

        void OnSelect(SelectEnterEventArgs args)
        {
            if (Evaveo.MRKit.Desktop.DesktopMode.FlatScreen)
                return;   // écran plat (navigateur, PC, téléphone) : la souris ou le doigt cliquent eux-mêmes, aucun poke XR
            if (args.interactorObject is not XRPokeInteractor poke || m_Document.runtimePanel == null)
                return;
            // A panel with 3D keys: the keys are the buttons (pressed to the bottom of their travel), never this.
            if (TryGetComponent<MRKeyLayer>(out var keys) && keys.isActiveAndEnabled)
                return;
            // Panel coordinates are the document's local plane (1 unit = 100 px), centred, y up.
            var local = transform.InverseTransformPoint(poke.GetAttachTransform(null).position);
            var picked = m_Document.runtimePanel.Pick(new Vector2(local.x, local.y));
            var button = picked as Button ?? picked?.GetFirstAncestorOfType<Button>();
            if (button == null || !button.enabledInHierarchy)
                return;
            m_LastClick = Time.unscaledTime;
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        void OnPointerUp(PointerUpEvent evt)
        {
            if (Evaveo.MRKit.Desktop.DesktopMode.FlatScreen)
                return;   // jamais avaler un clic de souris
            if (Time.unscaledTime - m_LastClick < m_Debounce)
                evt.StopImmediatePropagation();
        }
    }
}
