using Evaveo.MRKit.Core.Modules;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// The one tooltip of the scene: a short text above what the player hovers or holds, in UI Toolkit world space
    /// (every language shows, Arabic included, which TextMeshPro cannot join). Styled by the Kit theme
    /// (<c>.mr-tooltip</c> in <c>Theme.uss</c>), so a per-XP theme restyles it too.
    /// <para>
    /// Call <see cref="Configure"/> once (world-space panel settings, usually the Kit's <c>MRPanelSettings</c>), then
    /// <see cref="Show"/> / <see cref="Hide"/> from the hovered objects; the owner passed to <see cref="Show"/> is the
    /// only one that can hide it, so two objects hovered in turn do not hide each other's tooltip.
    /// </para>
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class MRTooltip : MonoBehaviour
    {
        public const string UssClass = "mr-tooltip";

        /// <summary>Width of the panel in panel pixels; the tooltip's metres come from <see cref="Configure"/>.</summary>
        const float k_PanelWidth = 600f;

        static PanelSettings s_Panel;
        static float s_Width = 0.3f;
        static float s_PixelsPerUnit = 100f;
        static MRTooltip s_Instance;

        UIDocument m_Document;
        Label m_Label;
        Object m_Owner;

        /// <summary>
        /// World-space panel settings of the tooltip, its width in metres, and the panel's pixels per unit
        /// (<c>MRPanelSettings</c>: 100). Without a panel the tooltip stays off.
        /// </summary>
        public static void Configure(PanelSettings panel, float widthMetres = 0.3f, float pixelsPerUnit = 100f)
        {
            s_Panel = panel;
            s_Width = Mathf.Max(0.01f, widthMetres);
            s_PixelsPerUnit = Mathf.Max(1f, pixelsPerUnit);
            if (s_Instance != null)
                s_Instance.Apply();
        }

        public static void Show(Object owner, string text, Vector3 position, Quaternion rotation)
        {
            var t = Instance();
            if (t == null)
                return;
            t.m_Owner = owner;
            t.gameObject.SetActive(true);
            t.transform.SetPositionAndRotation(position, rotation);
            // Hiding deactivates the object: the UIDocument rebuilds its tree when it comes back, and the old label
            // is no longer in it. Build again whenever the label is detached.
            if (t.m_Label == null || t.m_Label.panel == null)
                t.Build();
            if (t.m_Label == null)
                return;
            t.m_Label.text = text;
            t.m_Label.languageDirection = TextSources.Current.IsRtl ? LanguageDirection.RTL : LanguageDirection.LTR;
        }

        /// <summary>Hides the tooltip if <paramref name="owner"/> is the one showing it.</summary>
        public static void Hide(Object owner)
        {
            if (s_Instance != null && s_Instance.m_Owner == owner)
            {
                s_Instance.m_Owner = null;
                s_Instance.gameObject.SetActive(false);
            }
        }

        /// <summary>The tooltip's label, styled by the theme (<see cref="UssClass"/>), advanced text generator.</summary>
        public static Label CreateLabel()
        {
            var label = new Label();
            label.AddToClassList(UssClass);
            label.style.unityTextGenerator = TextGeneratorType.Advanced;   // Arabic shaping, right-to-left.
            return label;
        }

        static MRTooltip Instance()
        {
            if (s_Instance != null)
                return s_Instance;
            if (s_Panel == null)
                return null;
            var go = new GameObject("MR Tooltip", typeof(UIDocument), typeof(MRTooltip));
            s_Instance = go.GetComponent<MRTooltip>();
            return s_Instance;
        }

        void Awake()
        {
            m_Document = GetComponent<UIDocument>();
            Apply();
        }

        void Apply()
        {
            if (m_Document == null)
                return;
            m_Document.panelSettings = s_Panel;
            // Panel pixels → metres: the tooltip is s_Width metres wide whatever the panel's pixels per unit.
            transform.localScale = Vector3.one * (s_Width * s_PixelsPerUnit / k_PanelWidth);
        }

        void Build()
        {
            var root = m_Document.rootVisualElement;
            if (root == null)
                return;
            root.style.width = k_PanelWidth;
            m_Label = CreateLabel();
            root.Add(m_Label);
        }

        void OnDestroy()
        {
            if (s_Instance == this)
                s_Instance = null;
        }
    }
}
