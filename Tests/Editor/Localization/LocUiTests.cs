using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Localization.Tests
{
    public class LocUiTests
    {
        [Test]
        public void Refresh_WritesText()
        {
            var label = new Label();
            var text = "Start";
            var b = new LocBinding(label, () => text, () => false);
            b.Refresh();
            Assert.AreEqual("Start", label.text);
            text = "Commencer";
            b.Refresh();
            Assert.AreEqual("Commencer", label.text);
        }

        [Test]
        public void Refresh_Rtl_SetsDirection()
        {
            var label = new Label();
            var rtl = true;
            var b = new LocBinding(label, () => "نص", () => rtl);
            b.Refresh();
            Assert.AreEqual(LanguageDirection.RTL, label.languageDirection);
            rtl = false;
            b.Refresh();
            Assert.AreEqual(LanguageDirection.LTR, label.languageDirection);
        }

        [Test]
        public void Refresh_UsesAdvancedTextGenerator()
        {
            var label = new Label();
            new LocBinding(label, () => "x", () => false).Refresh();
            Assert.AreEqual(TextGeneratorType.Advanced, label.style.unityTextGenerator.value);
        }

        [Test] public void NativeName_Arabic() => Assert.AreEqual("العربية", LocRules.NativeName("ar"));
        [Test] public void NativeName_Greek() => Assert.AreEqual("Ελληνικά", LocRules.NativeName("el"));
        [Test] public void NativeName_Unknown_IsCode() => Assert.AreEqual("xx", LocRules.NativeName("xx"));

        [Test]
        public void Picker_HasOneButtonPerLanguage()
        {
            var picker = new LanguagePicker(new[] { "en", "fr", "ar" }, _ => { });
            Assert.AreEqual(3, picker.Query<Button>().ToList().Count);
        }

        [Test]
        public void Picker_Click_ReportsCode()
        {
            string picked = null;
            var picker = new LanguagePicker(new[] { "en", "ar" }, c => picked = c);
            picker.Pick("ar");
            Assert.AreEqual("ar", picked);
        }
    }
}
