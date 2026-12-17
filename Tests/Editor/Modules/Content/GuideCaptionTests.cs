using NUnit.Framework;

namespace Evaveo.MRKit.Content.Tests
{
    /// <summary>Bulle des guides : pages, apparition des mots au rythme de la voix.</summary>
    public class GuideCaptionTests
    {
        [Test]
        public void Empty_ShowsNothing()
        {
            var c = new GuideCaption("  ");
            Assert.IsTrue(c.IsEmpty);
            Assert.AreEqual(-1, c.At(0.5f).page);
        }

        [Test]
        public void ShortText_OnePage_RevealsWholeWordsThenAll()
        {
            var c = new GuideCaption("Bonjour et bienvenue au forum.");
            Assert.AreEqual(1, c.Pages.Count);
            var (page, visible) = c.At(0.2f, 0f);
            Assert.AreEqual(0, page);
            var shown = c.Pages[0].Substring(0, visible);
            Assert.IsTrue(visible == c.Pages[0].Length || c.Pages[0][visible] == ' ', "coupé en fin de mot : " + shown);
            Assert.AreEqual(c.Pages[0].Length, c.At(1f).visible);
        }

        [Test]
        public void LongText_SplitsOnSentences_PagesFollowProgress()
        {
            var text = "Voici le forum, cœur de la ville romaine. On y vend, on y juge, on y prie. " +
                       "Les marchands arrivent tôt le matin pour installer leurs étals sous les portiques.";
            var c = new GuideCaption(text, 80);
            Assert.Greater(c.Pages.Count, 1);
            StringAssert.EndsWith(".", c.Pages[0]);
            foreach (var p in c.Pages) Assert.LessOrEqual(p.Length, 80);
            Assert.AreEqual(0, c.At(0f).page);
            Assert.AreEqual(c.Pages.Count - 1, c.At(0.99f).page);
        }

        [Test]
        public void SilentDuration_FromLength_WithMinimum()
        {
            Assert.AreEqual(GuideCaption.MinSilentSeconds, new GuideCaption("Oui.").SilentSeconds);
            Assert.Greater(new GuideCaption(new string('a', 200)).SilentSeconds, 10f);
        }
    }
}
