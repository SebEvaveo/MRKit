using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Panneau de debug VR (Kit, 2026-12-08) : une ligne par réglage de <see cref="MRDebugTweaks"/> — nom, −, curseur, +,
    /// valeur. Le gabarit (<c>MRDebugPanel.uxml</c>) ne porte que le cadre ; les lignes viennent du registre. Les boutons
    /// marchent au doigt et au rayon, le curseur au rayon (événements de pointeur de XRI). Outil de test, pas une
    /// interface de produit.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class MRDebugPanel : MonoBehaviour
    {
        [SerializeField]
        string m_Title = "Debug";

        sealed class Row
        {
            public MRDebugTweaks.Tweak Tweak;
            public Slider Slider;
            public Label Value;
            public float Shown = float.NaN;
        }

        UIDocument m_Document;
        readonly List<Row> m_Rows = new();
        bool m_Dirty = true;

        void OnEnable()
        {
            m_Document = GetComponent<UIDocument>();
            MRDebugTweaks.Changed += MarkDirty;
            m_Dirty = true;
        }

        void OnDisable() => MRDebugTweaks.Changed -= MarkDirty;

        void MarkDirty() => m_Dirty = true;

        void Update()
        {
            if (m_Dirty) Rebuild();
            foreach (var row in m_Rows) Sync(row);        // une valeur changée ailleurs se voit aussi
        }

        void Rebuild()
        {
            var root = m_Document != null ? m_Document.rootVisualElement : null;
            if (root == null) return;
            m_Dirty = false;
            var title = root.Q<Label>("title");
            if (title != null) title.text = m_Title;
            var list = root.Q<VisualElement>("rows");
            if (list == null) return;
            list.Clear();
            m_Rows.Clear();
            if (MRDebugTweaks.All.Count == 0)
            {
                list.Add(new Label("Aucun réglage déclaré.") { name = "empty" });
                return;
            }
            foreach (var tweak in MRDebugTweaks.All)
            {
                var row = new Row { Tweak = tweak };
                var line = new VisualElement { name = "row" };
                line.style.flexDirection = FlexDirection.Row;
                line.style.alignItems = Align.Center;
                line.style.marginBottom = 18;

                var name = new Label(tweak.Label) { name = "label" };
                name.style.width = 320;
                name.style.whiteSpace = WhiteSpace.Normal;

                var minus = new Button(() => Nudge(row, -1)) { text = "−" };
                minus.AddToClassList("mr-button");
                minus.AddToClassList("mr-button--round");

                row.Slider = new Slider(tweak.Min, tweak.Max) { name = "slider" };
                row.Slider.style.flexGrow = 1;
                row.Slider.style.marginLeft = 12;
                row.Slider.style.marginRight = 12;
                row.Slider.RegisterValueChangedCallback(e => { tweak.Apply(e.newValue); Sync(row); });

                var plus = new Button(() => Nudge(row, +1)) { text = "+" };
                plus.AddToClassList("mr-button");
                plus.AddToClassList("mr-button--round");

                row.Value = new Label { name = "value" };
                row.Value.style.width = 140;
                row.Value.style.unityTextAlign = TextAnchor.MiddleRight;

                line.Add(name);
                line.Add(minus);
                line.Add(row.Slider);
                line.Add(plus);
                line.Add(row.Value);
                list.Add(line);
                m_Rows.Add(row);
                Sync(row);
            }
        }

        static void Nudge(Row row, int direction)
        {
            var t = row.Tweak;
            var step = t.Step > 0f ? t.Step : (t.Max - t.Min) / 20f;
            t.Apply(t.Value + direction * step);
            Sync(row);
        }

        static void Sync(Row row)
        {
            var v = row.Tweak.Value;
            if (Mathf.Approximately(v, row.Shown)) return;
            row.Shown = v;
            row.Slider?.SetValueWithoutNotify(v);
            if (row.Value != null) row.Value.text = v.ToString(row.Tweak.Format);
        }
    }
}
