using System.Collections.Generic;
using Evaveo.MRKit.Core;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Outlines an interactable while a ray or a near hand targets it (hover colour) and while it is held (held
    /// colour), so the player sees what a pinch or a grab will take. Works on any <see cref="XRBaseInteractable"/>
    /// on the same object: add it in the prefab, or from code with <see cref="Attach"/>.
    /// <para>
    /// The outline is an extra material (inverted hull, shader <c>GodMode/Kit/Outline</c>) appended to each mesh
    /// renderer, removed as soon as the hover ends. Renderers of a nested outlined object are left to it. The
    /// materials are assets in <c>Kit/UI/Resources</c> (<c>MROutlineHover</c>, <c>MROutlineHeld</c>) unless set here.
    /// Limitation: on a multi-submesh renderer only the last submesh is outlined.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MROutline : MonoBehaviour
    {
        [Tooltip("Outline while targeted by a ray or approached by a hand. Empty = Resources/MROutlineHover.")]
        [SerializeField]
        Material m_Hover;

        [Tooltip("Outline while held. Empty = Resources/MROutlineHeld.")]
        [SerializeField]
        Material m_Held;

        readonly Dictionary<Renderer, Material[]> m_Outlined = new();
        XRBaseInteractable m_Interactable;
        Material m_Current;

        public static MROutline Attach(GameObject target) =>
            target.TryGetComponent<MROutline>(out var outline) ? outline : target.AddComponent<MROutline>();

        void Start()
        {
            // Start, not Awake: code that adds the interactable right after this component is still followed.
            m_Interactable = GetComponent<XRBaseInteractable>();
            if (m_Interactable == null)
            {
                SandboxLog.Warn($"outline: '{name}' has no interactable, nothing to follow");
                enabled = false;
                return;
            }
            if (m_Hover == null)
                m_Hover = Resources.Load<Material>("MROutlineHover");
            if (m_Held == null)
                m_Held = Resources.Load<Material>("MROutlineHeld");
            if (m_Hover == null || m_Held == null)
                SandboxLog.Error("outline: Resources/MROutlineHover or MROutlineHeld missing");

            m_Interactable.hoverEntered.AddListener(_ => Refresh());
            m_Interactable.hoverExited.AddListener(_ => Refresh());
            m_Interactable.selectEntered.AddListener(_ => Refresh());
            m_Interactable.selectExited.AddListener(_ => Refresh());
            Refresh();
        }

        void OnDisable() => Show(null);

        void OnEnable()
        {
            if (m_Interactable != null)
                Refresh();
        }

        void Refresh() =>
            Show(m_Interactable.isSelected ? m_Held : m_Interactable.isHovered ? m_Hover : null);

        void Show(Material outline)
        {
            if (outline == m_Current)
                return;

            foreach (var pair in m_Outlined)
                if (pair.Key != null)
                    pair.Key.sharedMaterials = pair.Value;
            m_Outlined.Clear();
            m_Current = outline;

            if (outline == null)
                return;

            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (!(r is MeshRenderer || r is SkinnedMeshRenderer) || r.GetComponentInParent<MROutline>() != this)
                    continue;
                if (r.GetComponent<TMPro.TMP_Text>() != null)
                    continue;

                var original = r.sharedMaterials;
                var withOutline = new Material[original.Length + 1];
                original.CopyTo(withOutline, 0);
                withOutline[original.Length] = outline;
                m_Outlined[r] = original;
                r.sharedMaterials = withOutline;
            }
        }
    }
}
