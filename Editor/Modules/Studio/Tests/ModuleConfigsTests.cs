using System;
using System.Linq;
using System.Reflection;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;
using UnityEditor;

namespace Evaveo.MRKit.Editor.Tests
{
    /// <summary>Les configs des modules du Kit, lues par réflexion (pas de lien vers leurs assemblies).</summary>
    public class ModuleConfigsTests
    {
        static Type[] KitConfigs() => TypeCache.GetTypesDerivedFrom<ModuleConfig>()
            .Where(t => !t.IsAbstract && t.Namespace != null && t.Namespace.StartsWith("Evaveo.MRKit")
                        && !t.Assembly.GetName().Name.Contains(".Tests"))
            .ToArray();

        static ModuleConfig Create(string typeName)
        {
            var type = KitConfigs().SingleOrDefault(t => t.Name == typeName);
            Assert.IsNotNull(type, typeName + " absent");
            return (ModuleConfig)Activator.CreateInstance(type);
        }

        static object Get(object o, string property) =>
            o.GetType().GetProperty(property, BindingFlags.Public | BindingFlags.Instance)?.GetValue(o)
            ?? throw new AssertionException(o.GetType().Name + "." + property + " absent ou null");

        static void Set(object o, string field, object value) =>
            o.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(o, value);

        [Test]
        public void EveryConfig_HasDescriptor_WithSameId()
        {
            var expected = new[] { "TableConfig", "ColocationConfig", "NetConfig", "PhysicsHandsConfig", "VrConfig", "LightingConfig", "BuildConfig" };
            var types = KitConfigs();
            CollectionAssert.IsSubsetOf(expected, types.Select(t => t.Name).ToArray());
            foreach (var type in types)
            {
                var config = (ModuleConfig)Activator.CreateInstance(type);
                var descriptor = ModuleCatalog.Find(config.ModuleId);
                Assert.IsNotNull(descriptor, "pas de descripteur pour " + config.ModuleId);
                Assert.AreEqual(type, ModuleCatalog.ConfigTypeOf(descriptor), config.ModuleId);
            }
        }

        [Test]
        public void CreateModule_IdMatchesModuleId()
        {
            foreach (var type in KitConfigs())
            {
                var config = (ModuleConfig)Activator.CreateInstance(type);
                Assert.AreEqual(config.ModuleId, config.CreateModule()?.Id, type.Name);
                Assert.GreaterOrEqual(config.CurrentVersion, 1, type.Name);   // v2+ : format monté avec Upgrade (ex. Localization)
            }
        }

        [Test]
        public void Defaults_MatchOldSheet()
        {
            Assert.AreEqual(0.75f, Get(Create("TableConfig"), "FallbackTableHeight"));
            var light = Create("LightingConfig");
            Assert.AreEqual(1024, Get(light, "LightmapMaxSizeAndroid"));
            Assert.AreEqual(XpLightmapCompression.Astc6x6, Get(light, "LightmapCompressionAndroid"));
            var build = new BuildConfig();
            Assert.AreEqual(700, build.BudgetRenderers);
            Assert.AreEqual(1000000, build.BudgetTriangles);
            Assert.AreEqual(256, build.BudgetTextureMB);
            Assert.AreEqual(72, build.TargetFps);
            Assert.AreEqual("0.1.0", build.AppVersion);
            Assert.AreEqual(1, build.VersionCode);
            Assert.IsTrue(build.AutoIncrement);
            var net = Create("NetConfig");
            Assert.AreEqual(4f, Get(net, "HostLostSeconds"));
            Assert.AreEqual(4f, Get(net, "HostSilenceSeconds"));
            Assert.AreEqual("Présentateur", ((XpRole)Get(net, "AdminRole")).Label);
            Assert.AreEqual("Participant", ((XpRole)Get(net, "ParticipantRole")).Label);
        }

        [Test]
        public void NetConfig_Validate_RequiresLabels()
        {
            var net = Create("NetConfig");
            Assert.IsNull(net.Validate());
            Set(net, "m_ParticipantRole", new XpRole { Label = "" });
            StringAssert.Contains("ParticipantRole", net.Validate());
            Set(net, "m_SingleRole", true);
            Assert.IsNull(net.Validate());
            Set(net, "m_AdminRole", new XpRole { Label = " " });
            StringAssert.Contains("AdminRole", net.Validate());
        }

        [Test]
        public void BuildConfig_Validate_RejectsBadVersion()
        {
            var build = new BuildConfig();
            Assert.IsNull(build.Validate());
            build.SetVersion("1.x", 3);
            StringAssert.Contains("Version", build.Validate());
            build.SetVersion("1.2.0", 0);
            StringAssert.Contains("VersionCode", build.Validate());
            Assert.IsNotNull(Create("PhysicsHandsConfig").Validate(), "prefab manquant");
        }

        [TestCase("0.1.0", "0.1.1")]
        [TestCase("1.2.9", "1.2.10")]
        [TestCase("3", "4")]
        public void NextVersion_IncrementsLastNumber(string from, string to) =>
            Assert.AreEqual(to, BuildConfig.NextVersion(from));

        [Test]
        public void Catalog_HasNoProblems() =>
            CollectionAssert.IsEmpty(ModuleCatalog.Problems(), string.Join("\n", ModuleCatalog.Problems()));
    }
}
