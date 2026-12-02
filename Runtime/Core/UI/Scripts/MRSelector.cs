using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// ‹ value › — a choice among a few options with two arrows, safer than a drop-down when pinching in XR. Usable in
    /// UXML (<c>&lt;Evaveo.MRKit.UI.MRSelector name="language" /&gt;</c>); the screen fills the options from code.
    /// </summary>
    [UxmlElement]
    public partial class MRSelector : VisualElement
    {
        public const string UssClass = "mr-selector";
        public const string ValueClass = "mr-selector__value";
        public const string ArrowClass = "mr-selector__arrow";

        readonly Label m_Value;
        readonly List<string> m_Options = new();

        /// <summary>The chosen option changed (by the arrows).</summary>
        public event Action<int> Changed;

        public int Index { get; private set; }

        public MRSelector()
        {
            AddToClassList(UssClass);
            var previous = new Button(Previous) { text = "‹" };
            previous.AddToClassList("mr-button");
            previous.AddToClassList(ArrowClass);
            m_Value = new Label();
            m_Value.AddToClassList(ValueClass);
            m_Value.style.unityTextGenerator = TextGeneratorType.Advanced;
            var next = new Button(Next) { text = "›" };
            next.AddToClassList("mr-button");
            next.AddToClassList(ArrowClass);
            Add(previous);
            Add(m_Value);
            Add(next);
        }

        /// <summary>Replaces the option labels (e.g. after a language change), keeping the index when it still exists.</summary>
        public void SetOptions(IEnumerable<string> labels)
        {
            m_Options.Clear();
            m_Options.AddRange(labels);
            Index = m_Options.Count == 0 ? 0 : Mathf.Clamp(Index, 0, m_Options.Count - 1);
            Show();
        }

        public void SetIndexWithoutNotify(int index)
        {
            Index = m_Options.Count == 0 ? 0 : (index % m_Options.Count + m_Options.Count) % m_Options.Count;
            Show();
        }

        public void Next() => Move(1);

        public void Previous() => Move(-1);

        void Move(int step)
        {
            if (m_Options.Count == 0)
                return;
            SetIndexWithoutNotify(Index + step);
            Changed?.Invoke(Index);
        }

        void Show() => m_Value.text = m_Options.Count == 0 ? "" : m_Options[Index];
    }
}
