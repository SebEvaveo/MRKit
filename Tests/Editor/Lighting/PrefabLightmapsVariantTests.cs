using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Lighting.Tests
{
    /// <summary>Variantes de <see cref="PrefabLightmaps"/> (données seulement : rien n'est posé dans LightmapSettings).</summary>
    public sealed class PrefabLightmapsVariantTests
    {
        GameObject m_Root;
        MeshRenderer m_A, m_B;
        Texture2D m_T1, m_T2, m_T3;

        [SetUp]
        public void SetUp()
        {
            m_Root = new GameObject("board");
            m_A = new GameObject("a").AddComponent<MeshRenderer>(); m_A.transform.SetParent(m_Root.transform);
            m_B = new GameObject("b").AddComponent<MeshRenderer>(); m_B.transform.SetParent(m_Root.transform);
            m_T1 = new Texture2D(4, 4); m_T2 = new Texture2D(4, 4); m_T3 = new Texture2D(4, 4);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(m_Root);
            Object.DestroyImmediate(m_T1); Object.DestroyImmediate(m_T2); Object.DestroyImmediate(m_T3);
        }

        static PrefabLightmaps.Map M(Texture2D t) => new PrefabLightmaps.Map { Color = t };
        static PrefabLightmaps.Slot S(Renderer r, int i) => new PrefabLightmaps.Slot { Renderer = r, Lightmap = i, ScaleOffset = new Vector4(1, 1, 0, 0) };

        [Test]
        public void VariantsShareMapsAndAreFoundByKey()
        {
            var p = m_Root.AddComponent<PrefabLightmaps>();
            p.SetVariant("gaulois", new[] { M(m_T1) }, new[] { S(m_A, 0) }, null, LightmapsMode.NonDirectional);
            p.SetVariant("fondation", new[] { M(m_T2), M(m_T1) }, new[] { S(m_A, 1), S(m_B, 0) }, null, LightmapsMode.NonDirectional);
            Assert.AreEqual(2, p.Variants.Count);
            Assert.AreEqual(2, p.MapCount, "m_T1 servie aux deux variantes n'est enregistrée qu'une fois");
            Assert.IsTrue(p.HasVariant("fondation"));
            Assert.IsFalse(p.HasVariant("apogee"));
            Assert.IsFalse(p.HasVariant(""));
            Assert.AreEqual(p.Variants[0].Slots[0].Lightmap, p.Variants[1].Slots[0].Lightmap, "même carte, même index");
        }

        [Test]
        public void RebakingAVariantDropsItsOldMaps()
        {
            var p = m_Root.AddComponent<PrefabLightmaps>();
            p.SetVariant("gaulois", new[] { M(m_T1) }, new[] { S(m_A, 0) }, null, LightmapsMode.NonDirectional);
            p.SetVariant("fondation", new[] { M(m_T2) }, new[] { S(m_B, 0) }, null, LightmapsMode.NonDirectional);
            p.SetVariant("gaulois", new[] { M(m_T3) }, new[] { S(m_A, 0) }, null, LightmapsMode.NonDirectional);
            Assert.AreEqual(2, p.MapCount, "m_T1 n'est plus utilisée : retirée");
            Assert.AreEqual(2, p.Variants.Count, "recuire remplace la variante, n'en ajoute pas");
            foreach (var v in p.Variants)
                foreach (var s in v.Slots)
                    Assert.That(s.Lightmap, Is.InRange(0, p.MapCount - 1), "index renumérotés après retrait");
        }
    }
}
