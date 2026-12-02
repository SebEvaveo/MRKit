using System;
using System.Collections.Generic;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Pure state of a button panel: a title, a status line, text lines and buttons whose labels are recomputed on
    /// demand (toggles, counters). No Unity types, so it is tested without a scene; <see cref="MRButtonPanel"/> only draws it.
    /// </summary>
    public sealed class MRButtonPanelModel
    {
        public sealed class Button
        {
            public Func<string> Label;
            public Action OnClick;
            public bool Hot;
            public bool Enabled = true;
            /// <summary>Last evaluated label (null until the first <see cref="MRButtonPanelModel.Evaluate"/>).</summary>
            public string Shown;
        }

        public sealed class Line
        {
            public Func<string> Text;
            public string Shown;
        }

        readonly List<Button> m_Buttons = new();
        readonly List<Line> m_Lines = new();

        public string Title { get; set; } = "";
        public Func<string> Status { get; set; }
        /// <summary>Last evaluated status (null until the first evaluation).</summary>
        public string ShownStatus { get; private set; }
        public IReadOnlyList<Button> Buttons => m_Buttons;
        public IReadOnlyList<Line> Lines => m_Lines;

        /// <summary>Called with a message when a click handler throws (the button must survive it).</summary>
        public Action<string> OnError { get; set; }

        /// <summary>Raised when buttons or lines were added or removed: the view rebuilds.</summary>
        public event Action StructureChanged;

        public void Clear()
        {
            m_Buttons.Clear();
            m_Lines.Clear();
            StructureChanged?.Invoke();
        }

        public int AddButton(Func<string> label, Action onClick, bool hot = false)
        {
            m_Buttons.Add(new Button { Label = label ?? (() => ""), OnClick = onClick, Hot = hot });
            StructureChanged?.Invoke();
            return m_Buttons.Count - 1;
        }

        public int AddLine(Func<string> text)
        {
            m_Lines.Add(new Line { Text = text ?? (() => "") });
            StructureChanged?.Invoke();
            return m_Lines.Count - 1;
        }

        /// <summary>Runs the button's handler. False if the index is invalid or the button disabled.</summary>
        public bool Click(int index)
        {
            if (index < 0 || index >= m_Buttons.Count || !m_Buttons[index].Enabled)
                return false;
            var button = m_Buttons[index];
            try
            {
                button.OnClick?.Invoke();
            }
            catch (Exception e)
            {
                OnError?.Invoke($"button '{button.Shown}' threw: {e.Message}");
            }
            return true;
        }

        /// <summary>Forgets the shown texts so the next <see cref="Evaluate"/> reports everything as changed.</summary>
        public void Invalidate()
        {
            foreach (var button in m_Buttons)
                button.Shown = null;
            foreach (var line in m_Lines)
                line.Shown = null;
            ShownStatus = null;
        }

        /// <summary>Recomputes every dynamic text; true if at least one changed (the view then redraws).</summary>
        public bool Evaluate()
        {
            var changed = false;
            foreach (var button in m_Buttons)
            {
                var value = button.Label() ?? "";
                if (button.Shown != value) { button.Shown = value; changed = true; }
            }
            foreach (var line in m_Lines)
            {
                var value = line.Text() ?? "";
                if (line.Shown != value) { line.Shown = value; changed = true; }
            }
            var status = Status != null ? Status() ?? "" : "";
            if (ShownStatus != status) { ShownStatus = status; changed = true; }
            return changed;
        }
    }
}
