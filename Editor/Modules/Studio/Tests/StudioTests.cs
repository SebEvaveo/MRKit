using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Core;
using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Editor.Tests
{
    /// <summary>Contrôle de build découvert par TypeCache (actif seulement pendant le test).</summary>
    public sealed class DiscoveredTestCheck : IXpBuildCheck
    {
        internal static bool On;

        public IEnumerable<Check> Run(string xpId)
        {
            if (On) yield return new Check("Test.Discovered", CheckLevel.Ok, xpId);
        }
    }

    public class StudioTests
    {
        [Test]
        public void RemoteBuild_HasNoDefaultServerOrProject()
        {
            var saved = RemoteBuild.Prefix;
            RemoteBuild.Prefix = "GodMode.RemoteBuild.Test." + System.Guid.NewGuid().ToString("N") + ".";
            try
            {
                Assert.AreEqual("", RemoteBuild.ServerUrl);
                Assert.AreEqual("", RemoteBuild.ProjectId);
                Assert.AreEqual("", RemoteBuild.Token);
            }
            finally { RemoteBuild.Prefix = saved; }
        }

        [Test]
        public void StudioSettings_DefaultRoot_IsAssetsXPs()
        {
            Assert.AreEqual("Assets/XPs", StudioSettings.instance.XpRoot, "pas de ProjectSettings/MRKitStudio.asset : défaut");
            Assert.AreEqual(StudioSettings.instance.XpRoot, XpCatalog.DefaultRoot);
        }

        [Test]
        public void BuildChecks_RunsDiscoveredChecks()
        {
            var def = ScriptableObject.CreateInstance<ExperienceDefinition>();
            def.SetForTest("TestXp", null);
            DiscoveredTestCheck.On = true;
            try
            {
                var checks = BuildChecks.Run(def);
                Assert.IsTrue(checks.Any(c => c.Label == "Test.Discovered" && c.Detail == "TestXp"),
                    string.Join("\n", checks.Select(c => c.Label)));
            }
            finally
            {
                DiscoveredTestCheck.On = false;
                Object.DestroyImmediate(def);
            }
        }
    }
}
