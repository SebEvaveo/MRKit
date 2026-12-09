using NUnit.Framework;

namespace Evaveo.MRKit.Editor.Tests
{
    [XpTabForModule("Fake.A", Label = "Faux A")]
    sealed class FakeATab { }

    [XpTabForModule("Studio.Absent")]
    sealed class NoDescriptorTab { }

    sealed class PlainTab { }

    [XpTabForModule("Fake.A", AlwaysVisible = true)]
    sealed class AlwaysTab { }

    sealed class ModuleGateTests : ModuleTestFixture
    {
        [Test]
        public void IsOn_TrueOnlyWhenEnabled()
        {
            Assert.IsFalse(ModuleGate.IsOn(Def, "Fake.A"), "absent de la fiche");
            XpModules.Add(Def, "Fake.A");
            Assert.IsTrue(ModuleGate.IsOn(Def, "Fake.A"));
            XpModules.Remove(Def, "Fake.A", false);
            Assert.IsFalse(ModuleGate.IsOn(Def, "Fake.A"));
        }

        [Test]
        public void TabVisible_WhenModuleHasNoDescriptor()
        {
            Assert.IsTrue(ModuleGate.IsOn(Def, "Studio.Absent"));
            Assert.IsTrue(ModuleGate.TabVisible(typeof(NoDescriptorTab), Def));
        }

        [Test]
        public void TabVisible_FalseWhenModuleDisabled()
        {
            XpModules.Add(Def, "Fake.A");
            Assert.IsTrue(ModuleGate.TabVisible(typeof(FakeATab), Def));
            XpModules.Remove(Def, "Fake.A", false);
            Assert.IsFalse(ModuleGate.TabVisible(typeof(FakeATab), Def));
        }

        [Test]
        public void TabVisible_AlwaysVisible_EvenWithoutModule()
        {
            Assert.IsFalse(ModuleGate.IsOn(Def, "Fake.A"), "absent de la fiche");
            Assert.IsTrue(ModuleGate.TabVisible(typeof(AlwaysTab), Def));
        }

        [Test]
        public void TabVisible_TrueWithoutAttribute() => Assert.IsTrue(ModuleGate.TabVisible(typeof(PlainTab), Def));

        [Test]
        public void NullXp_ShowsEverything()
        {
            Assert.IsTrue(ModuleGate.IsOn(null, "Fake.A"));
            Assert.IsTrue(ModuleGate.TabVisible(typeof(FakeATab), null));
        }
    }
}
