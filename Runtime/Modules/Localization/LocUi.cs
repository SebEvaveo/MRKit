using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Localization
{
    /// <summary>
    /// Binds UI Toolkit text to a table key: the text follows the language (refreshed on <see cref="KitLoc.Changed"/>
    /// while the element is on a panel), right-to-left for Arabic, and always drawn by the advanced text generator —
    /// the one that joins Arabic letters. The font of the language (sheet of the XP, else the language's) is applied when
    /// one is given. Localised text never goes through TextMeshPro (for TMP: <see cref="LocTmp"/>).
    /// </summary>
    public static class LocUi
    {
        /// <summary>Shows <paramref name="key"/> of <paramref name="table"/> on <paramref name="element"/>, now and on every language change.</summary>
        public static LocBinding Bind(this TextElement element, string table, string key, Func<(string name, object value)[]> args = null)
        {
            if (element.userData is LocBinding old)
                old.Detach();
            var binding = new LocBinding(element, () => KitLoc.Get(table, key, args?.Invoke() ?? Array.Empty<(string, object)>()), () => KitLoc.IsRtl,
                () => KitLoc.UiFont);
            element.userData = binding;
            binding.Attach();
            return binding;
        }

        /// <summary>Sets the direction of a whole panel (layout mirrors in Arabic) and the language's font if it has one.</summary>
        public static void ApplyDirection(VisualElement root)
        {
            root.languageDirection = KitLoc.IsRtl ? LanguageDirection.RTL : LanguageDirection.LTR;
            var font = KitLoc.UiFont;
            root.style.unityFontDefinition = font != null ? FontDefinition.FromSDFFont(font) : StyleKeyword.Null;
        }
    }

    /// <summary>One text element following one key. Testable without Unity Localization: text and direction are given.</summary>
    public sealed class LocBinding
    {
        readonly TextElement m_Element;
        readonly Func<string> m_Text;
        readonly Func<bool> m_Rtl;
        readonly Func<UnityEngine.TextCore.Text.FontAsset> m_Font;
        bool m_Subscribed;

        public LocBinding(TextElement element, Func<string> text, Func<bool> rtl, Func<UnityEngine.TextCore.Text.FontAsset> font = null)
        {
            m_Element = element;
            m_Text = text;
            m_Rtl = rtl;
            m_Font = font;
        }

        public void Refresh()
        {
            m_Element.style.unityTextGenerator = TextGeneratorType.Advanced;
            m_Element.languageDirection = m_Rtl() ? LanguageDirection.RTL : LanguageDirection.LTR;
            if (m_Font != null)
            {
                var font = m_Font();
                m_Element.style.unityFontDefinition = font != null ? FontDefinition.FromSDFFont(font) : StyleKeyword.Null;
            }
            m_Element.text = m_Text();
        }

        internal void Attach()
        {
            m_Element.RegisterCallback<AttachToPanelEvent>(OnAttach);
            m_Element.RegisterCallback<DetachFromPanelEvent>(OnDetach);
            if (m_Element.panel != null)
                Subscribe();
            Refresh();
        }

        internal void Detach()
        {
            m_Element.UnregisterCallback<AttachToPanelEvent>(OnAttach);
            m_Element.UnregisterCallback<DetachFromPanelEvent>(OnDetach);
            Unsubscribe();
        }

        void OnAttach(AttachToPanelEvent _) { Subscribe(); Refresh(); }
        void OnDetach(DetachFromPanelEvent _) => Unsubscribe();

        void Subscribe()
        {
            if (m_Subscribed)
                return;
            KitLoc.Changed += Refresh;
            m_Subscribed = true;
        }

        void Unsubscribe()
        {
            if (!m_Subscribed)
                return;
            KitLoc.Changed -= Refresh;
            m_Subscribed = false;
        }
    }
}
