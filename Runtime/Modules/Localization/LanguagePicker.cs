using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Localization
{
    /// <summary>
    /// A row of buttons, one per language, each written in its own language (English, Ελληνικά, العربية…). The
    /// default constructor lists the languages the current XP offers (<see cref="KitLoc.Available"/>) and switches
    /// <see cref="KitLoc"/>; it hides itself when there is nothing to choose (language forced by the sheet, or only one).
    /// The chosen one carries the class <c>loc-picker__current</c>.
    /// </summary>
    public sealed class LanguagePicker : VisualElement
    {
        public const string UssClass = "loc-picker";
        public const string CurrentClass = "loc-picker__current";

        readonly Action<string> m_OnPick;
        readonly Dictionary<string, Button> m_Buttons = new();

        public LanguagePicker() : this(KitLoc.Available, KitLoc.Set)
        {
            RegisterCallback<AttachToPanelEvent>(_ => { KitLoc.Changed += Mark; Mark(); });
            style.display = KitLoc.CanChoose ? DisplayStyle.Flex : DisplayStyle.None;
            RegisterCallback<DetachFromPanelEvent>(_ => KitLoc.Changed -= Mark);
        }

        public LanguagePicker(IEnumerable<string> codes, Action<string> onPick)
        {
            m_OnPick = onPick;
            AddToClassList(UssClass);
            style.flexDirection = FlexDirection.Row;
            style.flexWrap = Wrap.Wrap;
            foreach (var code in codes)
            {
                var c = code;
                var b = new Button(() => Pick(c)) { text = LocRules.NativeName(c) };
                b.style.unityTextGenerator = TextGeneratorType.Advanced;
                m_Buttons[c] = b;
                Add(b);
            }
        }

        public void Pick(string code) => m_OnPick?.Invoke(code);

        void Mark()
        {
            style.display = KitLoc.CanChoose ? DisplayStyle.Flex : DisplayStyle.None;
            foreach (var (code, b) in m_Buttons)
                b.EnableInClassList(CurrentClass, code == KitLoc.Current);
        }
    }
}
