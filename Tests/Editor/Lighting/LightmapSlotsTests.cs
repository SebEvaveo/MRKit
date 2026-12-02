using NUnit.Framework;

namespace Evaveo.MRKit.Lighting.Tests
{
    public sealed class LightmapSlotsTests
    {
        [Test]
        public void AppendsAfterTheSceneLightmaps()
        {
            var all = LightmapSlots.Merge(new[] { "scene0", "scene1" }, new[] { "a", "b" }, out var map);
            CollectionAssert.AreEqual(new[] { "scene0", "scene1", "a", "b" }, all);
            CollectionAssert.AreEqual(new[] { 2, 3 }, map);
        }

        [Test]
        public void ReusesALightmapAlreadyThere()
        {
            // A second instance of the same prefab, or the same board re-enabled: no duplicate.
            var all = LightmapSlots.Merge(new[] { "a", "scene", "b" }, new[] { "a", "b", "c" }, out var map);
            CollectionAssert.AreEqual(new[] { "a", "scene", "b", "c" }, all);
            CollectionAssert.AreEqual(new[] { 0, 2, 3 }, map);
        }

        [Test]
        public void EmptySceneAndNullEntries()
        {
            var all = LightmapSlots.Merge(null, new[] { "a", null }, out var map);
            CollectionAssert.AreEqual(new[] { "a", null }, all);
            CollectionAssert.AreEqual(new[] { 0, 1 }, map);
        }

        [Test]
        public void RemapKeepsUnlitRenderers()
        {
            var map = new[] { 4, 7 };
            Assert.AreEqual(7, LightmapSlots.Remap(1, map));
            Assert.AreEqual(-1, LightmapSlots.Remap(-1, map), "not lightmapped: stays -1");
            Assert.AreEqual(-1, LightmapSlots.Remap(2, map), "out of range: treated as not lightmapped");
        }
    }
}
