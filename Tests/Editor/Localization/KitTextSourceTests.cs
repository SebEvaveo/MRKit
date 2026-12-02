using Evaveo.MRKit.Core.Modules;
using Evaveo.MRKit.Localization;
using NUnit.Framework;

namespace Evaveo.MRKit.Localization.Tests
{
    public class KitTextSourceTests
    {
        [Test]
        public void TextSources_DefaultIsRaw_ThenLocalizationReplacesIt()
        {
            Assert.IsInstanceOf<KitTextSource>(TextSources.Current, "posé au chargement de l'Editor");
            Assert.AreEqual(ArabicShaper.ForTmp("مرحبا"), TextSources.Current.ForTmp("مرحبا"));
            Assert.AreEqual("repli", TextSources.Current.Get("Kit", "kit.no.such.key.ever", "repli"));
        }
    }
}
