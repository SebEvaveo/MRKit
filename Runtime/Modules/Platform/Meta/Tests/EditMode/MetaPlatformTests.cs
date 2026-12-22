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
        public void RoomCamera_SeesWhatIsInFrontOfTheHead()
        {
            // Tête tournée à droite, sans décalage : un point 2 m devant elle est au centre de l'image, à 2 m.
            var head = Matrix4x4.TRS(new Vector3(1f, 1.6f, -2f), Quaternion.Euler(0f, 90f, 0f), Vector3.one);
            var p = MetaRoomImage.WorldToCamera(head, Vector3.zero, 0f).MultiplyPoint3x4(new Vector3(3f, 1.6f, -2f));
            Assert.Less(Vector3.Distance(p, new Vector3(0f, 0f, 2f)), 1e-4f);
            // Caméra inclinée vers le bas : ce même point passe en haut de l'image.
            Assert.Greater(MetaRoomImage.WorldToCamera(head, Vector3.zero, 11f).MultiplyPoint3x4(new Vector3(3f, 1.6f, -2f)).y, 0.1f);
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
