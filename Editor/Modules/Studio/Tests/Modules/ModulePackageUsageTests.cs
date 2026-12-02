using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;

namespace Evaveo.MRKit.Editor.Tests
{
    sealed class ModulePackageUsageTests : ModuleTestFixture
    {
        readonly Dictionary<string, string> m_Installed = new() { ["com.a"] = "1.2.0" };

        string Installed(string name) => m_Installed.TryGetValue(name, out var v) ? v : null;

        [SetUp]
        public void SetUp()
        {
            Descriptors[0] = Descriptor("Fake.A", typeof(FakeAConfig), ModuleCategory.Content, new[] { "Fake.B" },
                new[] { Package("com.a", "1.0.0") });
            Descriptors[2] = Descriptor("Fake.C", typeof(FakeCConfig), ModuleCategory.Platform,
                packages: new[] { Package("com.a", "1.0.0"), Package("com.c", "2.0.0") });
            m_Installed["com.c"] = "2.0.0";
            foreach (var p in m_Installed) Packages.Installed[p.Key] = p.Value;
        }

        [TearDown]
        public void TearDown() => UnityEditor.SessionState.EraseString(PendingModuleAdd.Key);

        [Test]
        public void Compute_ListsUsersOfEachPackage()
        {
            XpModules.Add(Def, "Fake.A");
            var usage = ModulePackageUsage.Compute(Descriptors, new[] { Def }, Installed);
            Assert.AreEqual("com.a,com.c", string.Join(",", usage.Select(u => u.Name)));
            var a = usage.First(u => u.Name == "com.a");
            Assert.AreEqual("1.2.0", a.InstalledVersion);
            Assert.AreEqual(new[] { "TestXp/Fake.A", "TestXp/Fake.C" }, a.NeededBy.ToArray());
            Assert.AreEqual(new[] { "TestXp/Fake.C" }, usage.First(u => u.Name == "com.c").NeededBy.ToArray());
        }

        [Test]
        public void Compute_MarksUnusedWhenOnlyDisabledModulesNeedIt()
        {
            XpModules.Add(Def, "Fake.A");
            XpModules.Remove(Def, "Fake.C", false);
            var usage = ModulePackageUsage.Compute(Descriptors, new[] { Def }, Installed);
            Assert.IsTrue(usage.All(u => u.NeededBy.Count == 0), string.Join(";", usage.Select(u => u.Name + ":" + string.Join(",", u.NeededBy))));
        }

        [Test]
        public void Modules_UnavailableWhenPackageMissing()
        {
            m_Installed.Remove("com.c");
            var modules = ModulePackageUsage.Modules(Descriptors, Installed).ToDictionary(m => m.d.Id, m => m.available);
            Assert.IsTrue(modules["Fake.A"]);
            Assert.IsFalse(modules["Fake.C"]);
            m_Installed["com.c"] = "1.9.0";
            Assert.IsFalse(ModulePackageUsage.Modules(Descriptors, Installed).First(m => m.d.Id == "Fake.C").available, "version trop ancienne");
        }
    }
}
