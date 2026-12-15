using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace Evaveo.MRKit.Lighting.Tests
{
    public sealed class BoardProbeMathTests
    {
        static SphericalHarmonicsL2 Sample()
        {
            var sh = new SphericalHarmonicsL2();
            sh.AddAmbientLight(new Color(0.2f, 0.25f, 0.3f));
            sh.AddDirectionalLight(new Vector3(0.4f, -0.8f, 0.3f).normalized, new Color(1f, 0.8f, 0.6f), 1.2f);
            sh.AddDirectionalLight(new Vector3(-0.7f, -0.1f, 0.2f).normalized, new Color(0.1f, 0.3f, 0.6f), 0.7f);
            return sh;
        }

        static readonly Vector3[] Dirs =
        {
            Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back,
            new Vector3(1, 1, 0).normalized, new Vector3(0.3f, -0.5f, 0.8f).normalized, new Vector3(-0.6f, 0.2f, -0.7f).normalized,
        };

        [TestCase(0f, 90f, 0f)]
        [TestCase(0f, 37f, 0f)]
        [TestCase(0f, -160f, 0f)]
        [TestCase(25f, 60f, -40f)]
        public void Rotate_EclaireDeLaDirectionTournee(float x, float y, float z)
        {
            var sh = Sample();
            var q = Quaternion.Euler(x, y, z);
            var turned = BoardProbeMath.Rotate(sh, q);

            var before = new Color[Dirs.Length];
            sh.Evaluate(Dirs, before);
            var rotatedDirs = new Vector3[Dirs.Length];
            for (var i = 0; i < Dirs.Length; i++) rotatedDirs[i] = q * Dirs[i];
            var after = new Color[Dirs.Length];
            turned.Evaluate(rotatedDirs, after);

            for (var i = 0; i < Dirs.Length; i++)
            {
                Assert.AreEqual(before[i].r, after[i].r, 1e-4f, $"rouge, direction {Dirs[i]}");
                Assert.AreEqual(before[i].g, after[i].g, 1e-4f, $"vert, direction {Dirs[i]}");
                Assert.AreEqual(before[i].b, after[i].b, 1e-4f, $"bleu, direction {Dirs[i]}");
            }
        }

        [Test]
        public void Rotate_AllerRetour()
        {
            var sh = Sample();
            var q = Quaternion.Euler(10f, 120f, 5f);
            var back = BoardProbeMath.Rotate(BoardProbeMath.Rotate(sh, q), Quaternion.Inverse(q));
            for (var c = 0; c < 3; c++)
                for (var i = 0; i < 9; i++)
                    Assert.AreEqual(sh[c, i], back[c, i], 1e-4f);
        }

        static float[] Coefs(params float[] ambient)
        {
            var a = new float[ambient.Length * BoardProbeMath.Stride];
            for (var p = 0; p < ambient.Length; p++)
            {
                var sh = new SphericalHarmonicsL2();
                sh.AddAmbientLight(new Color(ambient[p], ambient[p], ambient[p]));
                BoardProbeMath.Write(sh, a, p);
            }
            return a;
        }

        [Test]
        public void Interpolate_SurUneProbe_ElleSeule()
        {
            var pos = new[] { Vector3.zero, Vector3.right, Vector3.up };
            var coefs = Coefs(0.1f, 0.5f, 0.9f);
            Assert.IsTrue(BoardProbeMath.Interpolate(pos, coefs, Vector3.right, out var sh));
            Assert.AreEqual(BoardProbeMath.Read(coefs, 1)[0, 0], sh[0, 0], 1e-6f);
        }

        [Test]
        public void Interpolate_AMiChemin_Moyenne()
        {
            var pos = new[] { Vector3.zero, Vector3.right * 2f };
            var coefs = Coefs(0.2f, 0.6f);
            Assert.IsTrue(BoardProbeMath.Interpolate(pos, coefs, Vector3.right, out var sh, 2));
            var expected = (BoardProbeMath.Read(coefs, 0)[0, 0] + BoardProbeMath.Read(coefs, 1)[0, 0]) / 2f;
            Assert.AreEqual(expected, sh[0, 0], 1e-6f);
        }

        [Test]
        public void Interpolate_SansProbe_Faux()
        {
            Assert.IsFalse(BoardProbeMath.Interpolate(new Vector3[0], new float[0], Vector3.zero, out _));
        }

        [Test]
        public void SetVariant_GardeLesProbes()
        {
            var go = new GameObject("board");
            try
            {
                var store = go.AddComponent<PrefabLightmaps>();
                var probes = new PrefabLightmaps.ProbeSet { Positions = new[] { Vector3.one }, Coefficients = Coefs(0.4f) };
                store.SetVariant("gaulois", new PrefabLightmaps.Map[0], new PrefabLightmaps.Slot[0], null, LightmapsMode.NonDirectional, null, probes);
                store.SetVariant("fondation", new PrefabLightmaps.Map[0], new PrefabLightmaps.Slot[0], null, LightmapsMode.NonDirectional);
                Assert.AreEqual(1, store.Variants[0].Probes.Count, "renuméroter les cartes ne perd pas les probes");
                Assert.AreEqual(0, store.Variants[1].Probes.Count);
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
