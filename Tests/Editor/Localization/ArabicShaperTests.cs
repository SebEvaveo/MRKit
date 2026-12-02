using NUnit.Framework;

namespace Evaveo.MRKit.Localization.Tests
{
    /// <summary>Arabic for TextMeshPro: joined letters, lam-alef, right-to-left order, other scripts untouched.</summary>
    public class ArabicShaperTests
    {
        [Test]
        public void NoArabic_Unchanged()
        {
            Assert.AreEqual("Ξεκίνα", ArabicShaper.ForTmp("Ξεκίνα"));
            Assert.AreEqual("Ħobż integrali", ArabicShaper.ForTmp("Ħobż integrali"));
            Assert.AreEqual("", ArabicShaper.ForTmp(""));
            Assert.IsNull(ArabicShaper.ForTmp(null));
        }

        [Test]
        public void Letters_TakeTheirJoiningForm()
        {
            // ابدأ: alef isolated, ba initial, dal final, alef-hamza isolated (dal does not join forward).
            Assert.AreEqual("ﺍﺑﺪﺃ", ArabicShaper.Join("ابدأ"));
            // A dual-joining letter between two others: medial.
            Assert.AreEqual("ﺗﺒﺎ", ArabicShaper.Join("تبا"));
        }

        [Test]
        public void LamAlef_IsOneLigature()
        {
            Assert.AreEqual("ﻻ", ArabicShaper.Join("لا"));
            // سلام: sin initial, lam-alef final (joined to sin), mim isolated (alef does not join forward).
            Assert.AreEqual("ﺳﻼﻡ", ArabicShaper.Join("سلام"));
        }

        [Test]
        public void Line_IsInVisualOrder_NumbersKeepTheirs()
        {
            Assert.AreEqual("ﺃﺪﺑﺍ", ArabicShaper.ForTmp("ابدأ"));
            // « من 12 »: the number stays readable, at the left end (the end of a right-to-left line).
            var shaped = ArabicShaper.ForTmp("من 12");
            Assert.IsTrue(shaped.StartsWith("12"), shaped);
            Assert.IsTrue(ArabicShaper.ForTmp("(أ)").StartsWith("("), "brackets are mirrored");
        }
    }
}
