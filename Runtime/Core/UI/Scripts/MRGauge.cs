using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// A gauge: label, bar, and a state shown by a pictogram and a word as well as the colour (never the colour alone).
    /// States: low under 40 %, mid from 40 %, high from 75 % (BYMP §10); « grey » when the gauge has nothing to measure.
    /// Usable in UXML (<c>&lt;Evaveo.MRKit.UI.MRGauge name="balance" /&gt;</c>).
    /// </summary>
    [UxmlElement]
    public partial class MRGauge : VisualElement
    {
        public enum State { Low, Mid, High }

        public const string UssClass = "mr-gauge";
        public const string LabelClass = "mr-gauge__label";
        public const string TrackClass = "mr-gauge__track";
        public const string FillClass = "mr-gauge__fill";
        public const string IconClass = "mr-gauge__icon";
        public const string WordClass = "mr-gauge__word";

        const float k_Mid = 0.40f;
        const float k_High = 0.75f;
        static readonly string[] k_States = { "mr-gauge--low", "mr-gauge--mid", "mr-gauge--high", "mr-gauge--grey" };

        readonly Label m_Label;
        readonly VisualElement m_Fill;
        readonly Label m_Word;

        public MRGauge()
        {
            AddToClassList(UssClass);
            m_Label = new Label();
            m_Label.AddToClassList(LabelClass);
            var track = new VisualElement();
            track.AddToClassList(TrackClass);
            m_Fill = new VisualElement();
            m_Fill.AddToClassList(FillClass);
            track.Add(m_Fill);
            var icon = new VisualElement();
            icon.AddToClassList(IconClass);
            m_Word = new Label();
            m_Word.AddToClassList(WordClass);
            Add(m_Label);
            Add(track);
            Add(icon);
            Add(m_Word);
            SetValue(0f);
        }

        public static State StateOf(float value) => value >= k_High ? State.High : value >= k_Mid ? State.Mid : State.Low;

        /// <summary>The gauge's name (« Équilibre »), already in the reader's language.</summary>
        public Label Label => m_Label;

        /// <summary>The state word (« Presque »), already in the reader's language.</summary>
        public Label Word => m_Word;

        public void SetValue(float value)
        {
            value = Mathf.Clamp01(value);
            m_Fill.style.width = Length.Percent(value * 100f);
            Mark((int)StateOf(value));
        }

        /// <summary>Nothing to measure (e.g. no food with a season): grey, empty, no state.</summary>
        public void SetGrey()
        {
            m_Fill.style.width = Length.Percent(0f);
            Mark(3);
        }

        void Mark(int state)
        {
            for (var i = 0; i < k_States.Length; i++)
                EnableInClassList(k_States[i], i == state);
        }
    }
}
