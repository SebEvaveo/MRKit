using System.Linq;
using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;

namespace Evaveo.MRKit.Editor.Tests
{
    sealed class CatalogFilterTests : ModuleTestFixture
    {
        string Visible(string query = "", ModuleCategory? category = null) =>
            string.Join(",", CatalogFilter.Visible(Descriptors, Def, query, category).Select(d => d.Id));

        [Test]
        public void Visible_ExcludesActiveAndObsolete()
        {
            Descriptors.Add(Descriptor("Fake.Old", typeof(FakeCConfig), ModuleCategory.Tools, obsolete: true));
            XpModules.Add(Def, "Fake.B");
            XpModules.Remove(Def, "Fake.B", false);
            XpModules.Add(Def, "Fake.C");
            Assert.AreEqual("Fake.A,Fake.B,Fake.X,Fake.Y", Visible(), "C actif, B désactivé (réactivable), Old obsolète");
        }

        [Test]
        public void Visible_SearchesKeywords_IgnoringAccents()
        {
            Descriptors.Add(Descriptor("Fake.Eye", typeof(FakeCConfig), ModuleCategory.Interaction, keywords: new[] { "Eye Tracking", "regard" }));
            Descriptors.Add(Descriptor("Fake.Media", typeof(FakeCConfig), ModuleCategory.Media, description: "Lecture de Medias et vidéos"));
            Assert.AreEqual("Fake.Eye", Visible("eye tracking"));
            Assert.AreEqual("Fake.Media", Visible("médias"));
            Assert.AreEqual("Fake.Media", Visible("VIDEO"));
            Assert.AreEqual("Fake.A", Visible("faux a"), "nom affiché");
        }

        [Test]
        public void Visible_FiltersByCategory() => Assert.AreEqual("Fake.X,Fake.Y", Visible("", ModuleCategory.Tools));

        [Test]
        public void WillAlsoAdd_ListsMissingRequirementsOnly()
        {
            var a = Descriptors[0];
            Assert.AreEqual("Ajoutera aussi : Faux B, Faux C", CatalogFilter.WillAlsoAdd(a, Def));
            XpModules.Add(Def, "Fake.C");
            Assert.AreEqual("Ajoutera aussi : Faux B", CatalogFilter.WillAlsoAdd(a, Def));
            Assert.AreEqual("", CatalogFilter.WillAlsoAdd(Descriptors[2], Def));
        }

        [Test]
        public void WillInstall_ListsMissingPackagesOnly()
        {
            var d = Descriptor("Fake.C", typeof(FakeCConfig), ModuleCategory.Platform,
                packages: new[] { Package("com.unity.localization", "1.5.0"), Package("com.test.here", "") });
            Packages.Installed["com.test.here"] = "3.0.0";
            Assert.AreEqual("Installera : com.unity.localization@1.5.0", CatalogFilter.WillInstall(d));
            Packages.Installed["com.unity.localization"] = "1.5.2";
            Assert.AreEqual("", CatalogFilter.WillInstall(d));
        }
    }
}
