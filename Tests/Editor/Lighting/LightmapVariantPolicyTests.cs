using System.Collections.Generic;
using NUnit.Framework;

namespace Evaveo.MRKit.Lighting.Tests
{
    public sealed class LightmapVariantPolicyTests
    {
        [Test]
        public void DesiredKeepsOnlyPlainAndSubtractive()
        {
            var d = LightmapVariantPolicy.Desired;
            Assert.IsTrue(d["m_LightmapKeepPlain"]);
            Assert.IsTrue(d["m_LightmapKeepSubtractive"]);
            Assert.IsFalse(d["m_LightmapKeepDirCombined"]);
            Assert.IsFalse(d["m_LightmapKeepDynamicPlain"]);
            Assert.IsFalse(d["m_LightmapKeepDynamicDirCombined"]);
            Assert.IsFalse(d["m_LightmapKeepShadowMask"]);
            Assert.AreEqual(6, d.Count);
        }

        [Test]
        public void SatisfiedOnlyWithCustomStrippingAndExactKeys()
        {
            var exact = new Dictionary<string, bool>(LightmapVariantPolicy.Desired);
            Assert.IsTrue(LightmapVariantPolicy.IsSatisfied(exact, 1));
            Assert.IsFalse(LightmapVariantPolicy.IsSatisfied(exact, 0), "automatic stripping drops our lightmaps");

            var extra = new Dictionary<string, bool>(exact) { ["m_LightmapKeepShadowMask"] = true };
            Assert.IsFalse(LightmapVariantPolicy.IsSatisfied(extra, 1), "an extra mode multiplies the variants");

            var missing = new Dictionary<string, bool>(exact);
            missing.Remove("m_LightmapKeepPlain");
            Assert.IsFalse(LightmapVariantPolicy.IsSatisfied(missing, 1));
        }
    }
}
