using NUnit.Framework;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.UI.Tests
{
    public class MRWidgetsTests
    {
        static MRSelector Make()
        {
            var s = new MRSelector();
            s.SetOptions(new[] { "English", "Français", "العربية" });
            return s;
        }

        [Test] public void Selector_StartsOnFirst() => Assert.AreEqual(0, Make().Index);

        [Test]
        public void Selector_Next_Wraps()
        {
            var s = Make();
            s.Next(); s.Next(); s.Next();
            Assert.AreEqual(0, s.Index);
        }

        [Test]
        public void Selector_Previous_WrapsToLast()
        {
            var s = Make();
            s.Previous();
            Assert.AreEqual(2, s.Index);
        }

        [Test]
        public void Selector_ShowsCurrentLabel_AndRaisesChanged()
        {
            var s = Make();
            var got = -1;
            s.Changed += i => got = i;
            s.Next();
            Assert.AreEqual(1, got);
            Assert.AreEqual("Français", s.Q<Label>(className: MRSelector.ValueClass).text);
        }

        [Test]
        public void Selector_SetIndexWithoutNotify_DoesNotRaise()
        {
            var s = Make();
            var raised = false;
            s.Changed += _ => raised = true;
            s.SetIndexWithoutNotify(2);
            Assert.IsFalse(raised);
            Assert.AreEqual(2, s.Index);
        }

        [Test] public void Gauge_Low() => Assert.AreEqual(MRGauge.State.Low, MRGauge.StateOf(0.39f));
        [Test] public void Gauge_Mid() => Assert.AreEqual(MRGauge.State.Mid, MRGauge.StateOf(0.40f));
        [Test] public void Gauge_High() => Assert.AreEqual(MRGauge.State.High, MRGauge.StateOf(0.75f));

        [Test]
        public void Gauge_SetValue_SetsStateClassAndBar()
        {
            var g = new MRGauge();
            g.SetValue(0.8f);
            Assert.IsTrue(g.ClassListContains("mr-gauge--high"));
            Assert.IsFalse(g.ClassListContains("mr-gauge--low"));
            Assert.AreEqual(80f, g.Q(className: MRGauge.FillClass).style.width.value.value, 0.01f);
        }

        [Test]
        public void Gauge_Grey_HasNoState()
        {
            var g = new MRGauge();
            g.SetValue(0.8f);
            g.SetGrey();
            Assert.IsTrue(g.ClassListContains("mr-gauge--grey"));
            Assert.IsFalse(g.ClassListContains("mr-gauge--high"));
        }
    }
}
