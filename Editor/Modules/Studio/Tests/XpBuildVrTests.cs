using System.Collections.Generic;
using NUnit.Framework;

namespace Evaveo.MRKit.Editor.Tests
{
    public sealed class XpBuildVrTests
    {
        [Test]
        public void ApkPath_VrHasItsOwnName()
        {
            Assert.AreEqual("Builds/Experis/Experis-1.2.3.apk", XpBuild.DefaultApkPath("Experis", "1.2.3"));
            Assert.AreEqual("Builds/Experis/Experis-1.2.3.apk", XpBuild.DefaultApkPath("Experis", "1.2.3", false));
            Assert.AreEqual("Builds/Experis/Experis-VR-1.2.3.apk", XpBuild.DefaultApkPath("Experis", "1.2.3", true));
        }

        [Test]
        public void Scenes_VrPutsTheShellFirst()
        {
            const string xp = "Assets/XPs/Experis/Experis.unity";
            CollectionAssert.AreEqual(new[] { xp }, XpBuild.BuildScenes(xp, false));
            CollectionAssert.AreEqual(new[] { XpBuild.VrShellScene, xp }, XpBuild.BuildScenes(xp, true));
        }

        [Test]
        public void ScriptsOnly_RefusedWhenSwitchingBetweenMrAndVr()
        {
            var history = new List<BuildRecord> { new() { Success = true, Vr = false } };
            Assert.IsTrue(BuildRecord.ScriptsOnlyAllowed(history, false, false, false));
            Assert.IsFalse(BuildRecord.ScriptsOnlyAllowed(history, false, false, true));
        }
    }
}
