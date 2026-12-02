using System.Collections.Generic;
using System.IO;
using System.Linq;
using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Platform.Meta.Tests
{
    public class MetaPlatformTests
    {
        [Test]
        public void MetaModule_AddsScenePermission()
        {
            var ctx = new MRContext();
            var permissions = new RequiredPermissions();
            ctx.Register(permissions);
            var steps = new List<IStartupStep>();
            new MetaPlatformConfig().CreateModule().Install(ctx, steps);
            Assert.AreEqual(new[] { MetaScene.ScenePermission }, permissions.All);
            Assert.AreEqual("com.oculus.permission.USE_SCENE", MetaScene.ScenePermission);
            Assert.IsEmpty(steps, "Platform.Meta n'ajoute pas d'étape");
        }

        [System.Serializable]
        class AsmdefJson
        {
            public string name;
            public string[] defineConstraints;
            public VersionDefine[] versionDefines;
        }

        [System.Serializable]
        class VersionDefine
        {
            public string name;
            public string define;
        }

        [Test]
        public void MetaAssemblies_AreConstrained()
        {
            var files = Directory.GetFiles("Packages/com.evaveo.mrkit", "*.asmdef", SearchOption.AllDirectories)
                .Select(f => JsonUtility.FromJson<AsmdefJson>(File.ReadAllText(f)))
                .Where(a => a.name.StartsWith("Evaveo.MRKit.Platform.Meta") || a.name.StartsWith("Evaveo.MRKit.Space.Unity")
                            || a.name == "Evaveo.MRKit.Occlusion")
                .ToList();
            Assert.IsTrue(files.Any(a => a.name == "Evaveo.MRKit.Platform.Meta"));
            Assert.IsTrue(files.Any(a => a.name == "Evaveo.MRKit.Occlusion"));
            foreach (var a in files)
            {
                CollectionAssert.Contains(a.defineConstraints ?? new string[0], "MRKIT_META_OPENXR", a.name);
                Assert.IsTrue((a.versionDefines ?? new VersionDefine[0])
                    .Any(v => v.name == "com.unity.xr.meta-openxr" && v.define == "MRKIT_META_OPENXR"), a.name);
            }
        }
    }
}
