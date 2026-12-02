using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Fills the empty media panel layout (<c>MRMediaPanel.uxml</c>): title, text, one picture (a photo or a
    /// video's render texture, letterboxed), a caption and a row of actions. The XP drives it from code and
    /// listens to <see cref="ActionClicked"/>; it never builds UI.
    /// <para>
    /// Optional parts (2026-11-10, Egypte info card) : a subtitle (<c>subtitle</c>), a header icon (<c>header-icon</c>)
    /// and one key figure (<c>figure</c> = <c>figure-icon</c> + <c>figure-value</c> + <c>figure-caption</c>). They are
    /// looked up by name and only used when the layout has them: a layout without them (the kit's
    /// <c>MRMediaPanel.uxml</c>, Experis) behaves exactly as before.
    /// </para>
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class MRMediaPanel : MonoBehaviour
    {
        /// <summary>Raised with the action's index when one of the action buttons is clicked.</summary>
        public event Action<int> ActionClicked;

        UIDocument m_Document;
        Label m_Title, m_Body, m_Caption;
        Image m_Picture;
        // optional parts (null when the layout does not have them)
        Label m_Subtitle, m_FigureValue, m_FigureCaption;
        Image m_HeaderIcon, m_FigureIcon;
        VisualElement m_Figure;
        VisualElement m_Actions;
        readonly List<Button> m_ActionButtons = new();
        List<MRPanel.Entry> m_Entries = new();

        void OnEnable()
        {
            m_Document = GetComponent<UIDocument>();
            var root = m_Document.rootVisualElement;
            if (root == null)
                return;
            m_Title = root.Q<Label>("title");
            m_Body = root.Q<Label>("body");
            m_Caption = root.Q<Label>("caption");
            m_Picture = root.Q<Image>("picture");
            m_Picture.scaleMode = ScaleMode.ScaleToFit;
            m_Actions = root.Q<VisualElement>("actions");
            m_Subtitle = root.Q<Label>("subtitle");
            m_HeaderIcon = root.Q<Image>("header-icon");
            m_Figure = root.Q<VisualElement>("figure");
            m_FigureIcon = root.Q<Image>("figure-icon");
            m_FigureValue = root.Q<Label>("figure-value");
            m_FigureCaption = root.Q<Label>("figure-caption");
            if (m_HeaderIcon != null) m_HeaderIcon.scaleMode = ScaleMode.ScaleToFit;
            if (m_FigureIcon != null) m_FigureIcon.scaleMode = ScaleMode.ScaleToFit;
            BuildActions();
        }

        /// <summary>Subtitle under the title (layouts with a <c>subtitle</c> label only); empty hides it.</summary>
        public void SetSubtitle(string subtitle)
        {
            if (m_Subtitle == null)
                return;
            m_Subtitle.text = subtitle;
            m_Subtitle.style.display = string.IsNullOrEmpty(subtitle) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        /// <summary>Small icon before the title (layouts with a <c>header-icon</c> image only); null hides it.</summary>
        public void SetHeaderIcon(Texture icon)
        {
            if (m_HeaderIcon == null)
                return;
            m_HeaderIcon.image = icon;
            m_HeaderIcon.style.display = icon == null ? DisplayStyle.None : DisplayStyle.Flex;
        }

        /// <summary>
        /// One key figure, e.g. icon + « 146,6 m » + « hauteur d'origine » (layouts with a <c>figure</c> block only);
        /// an empty value hides the block.
        /// </summary>
        public void SetFigure(Texture icon, string value, string caption)
        {
            if (m_Figure == null)
                return;
            m_Figure.style.display = string.IsNullOrEmpty(value) ? DisplayStyle.None : DisplayStyle.Flex;
            if (m_FigureIcon != null)
            {
                m_FigureIcon.image = icon;
                m_FigureIcon.style.display = icon == null ? DisplayStyle.None : DisplayStyle.Flex;
            }
            if (m_FigureValue != null) m_FigureValue.text = value;
            if (m_FigureCaption != null) m_FigureCaption.text = caption;
        }

        public void SetContent(string title, string body)
        {
            if (m_Title == null)
                return;
            m_Title.text = title;
            m_Body.text = body;
        }

        /// <summary>The photo or the video texture; null shows an empty dark frame.</summary>
        public void SetPicture(Texture texture)
        {
            if (m_Picture != null)
                m_Picture.image = texture;
        }

        /// <summary>Shows or hides the picture's frame (a text-only card has none).</summary>
        public void SetPictureVisible(bool visible)
        {
            var frame = m_Picture?.parent;
            if (frame != null)
                frame.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        public void SetCaption(string caption)
        {
            if (m_Caption != null)
                m_Caption.text = caption;
        }

        public void SetActions(IList<MRPanel.Entry> actions)
        {
            m_Entries = new List<MRPanel.Entry>(actions);
            BuildActions();
        }

        public void SetActionLabel(int index, string label)
        {
            if (index >= 0 && index < m_ActionButtons.Count)
                m_ActionButtons[index].text = label;
        }

        void BuildActions()
        {
            if (m_Actions == null)
                return;
            m_Actions.Clear();
            m_ActionButtons.Clear();
            for (var i = 0; i < m_Entries.Count; i++)
            {
                var index = i;
                var entry = m_Entries[i];
                var button = new Button(() => ActionClicked?.Invoke(index)) { text = entry.Label };
                button.AddToClassList("mr-button");
                if (entry.Primary)
                    button.AddToClassList("mr-button--primary");
                button.SetEnabled(!entry.Disabled);
                m_Actions.Add(button);
                m_ActionButtons.Add(button);
            }
        }
    }
}
