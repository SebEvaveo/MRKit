using System.Collections.Generic;
using NUnit.Framework;

namespace Evaveo.MRKit.Lighting.Tests
{
    public class LightmapVariantDriverTests
    {
        static readonly string[] k_Order = { "gaulois", "fondation", "apogee", "declin", "aujourdhui" };
        static readonly HashSet<string> k_Baked = new() { "gaulois", "apogee" };
        static bool Baked(string k) => k != null && k_Baked.Contains(k);

        [Test]
        public void ExactKeyWins()
        {
            Assert.AreEqual("apogee", LightmapVariantDriver.Choose("apogee", Baked, k_Order, null,
                LightmapVariantDriver.Fallback.PreviousThenNext, null));
        }

        [Test]
        public void FallbacksFollowTheSourceOrder()
        {
            Assert.AreEqual("gaulois", LightmapVariantDriver.Choose("fondation", Baked, k_Order, null, LightmapVariantDriver.Fallback.PreviousThenNext, null));
            Assert.AreEqual("apogee", LightmapVariantDriver.Choose("aujourdhui", Baked, k_Order, null, LightmapVariantDriver.Fallback.Previous, null));
            Assert.AreEqual("apogee", LightmapVariantDriver.Choose("fondation", Baked, k_Order, null, LightmapVariantDriver.Fallback.Next, null));
            Assert.IsNull(LightmapVariantDriver.Choose("aujourdhui", Baked, k_Order, null, LightmapVariantDriver.Fallback.Next, null));
            Assert.AreEqual("gaulois", LightmapVariantDriver.Choose("declin", Baked, k_Order, null, LightmapVariantDriver.Fallback.Default, "gaulois"));
            Assert.IsNull(LightmapVariantDriver.Choose("declin", Baked, k_Order, null, LightmapVariantDriver.Fallback.None, "gaulois"));
        }

        [Test]
        public void AliasesShareABake()
        {
            var aliases = new[] { new LightmapVariantDriver.Alias { Key = "declin", Variant = "gaulois" } };
            Assert.AreEqual("gaulois", LightmapVariantDriver.Choose("declin", Baked, k_Order, aliases, LightmapVariantDriver.Fallback.PreviousThenNext, null));
        }

        [Test]
        public void NoOrderNoKey()
        {
            Assert.IsNull(LightmapVariantDriver.Choose("ete", Baked, null, null, LightmapVariantDriver.Fallback.PreviousThenNext, null));
            Assert.IsNull(LightmapVariantDriver.Choose(null, Baked, k_Order, null, LightmapVariantDriver.Fallback.Default, "gaulois"));
        }
    }
}
