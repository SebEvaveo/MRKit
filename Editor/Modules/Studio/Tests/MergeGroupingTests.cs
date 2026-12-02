using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Evaveo.MRKit.Editor.Tests
{
    public sealed class MergeGroupingTests
    {
        static MergeItem Item(int i, string mat, int verts = 100, int layer = 0, bool shadows = true, int owner = -1) =>
            new() { Index = i, Owner = owner < 0 ? i : owner, MaterialKey = mat, Layer = layer, CastShadows = shadows, Vertices = verts };

        [Test]
        public void GroupsBySameMaterialLayerShadow()
        {
            var items = new List<MergeItem>
            {
                Item(0, "a"), Item(1, "a"), Item(2, "b"), Item(3, "b"), Item(4, "a", layer: 5), Item(5, "a", layer: 5),
                Item(6, "a", shadows: false), Item(7, "a", shadows: false),
            };
            var groups = MergeGrouping.Group(items).Select(g => string.Join(",", g)).OrderBy(s => s).ToList();
            CollectionAssert.AreEqual(new[] { "0,1", "2,3", "4,5", "6,7" }, groups);
        }

        [Test]
        public void SplitsAboveMaxVertices()
        {
            var items = Enumerable.Range(0, 5).Select(i => Item(i, "a", 40)).ToList();
            var groups = MergeGrouping.Group(items, maxVertices: 100);
            Assert.AreEqual(2, groups.Count, "[0,1] [2,3]; the fifth, alone in its chunk, is left as it is");
            Assert.IsTrue(groups.All(g => g.Count * 40 <= 100));
        }

        [Test]
        public void SingleItemGroupsKeptApart()
        {
            var groups = MergeGrouping.Group(new List<MergeItem> { Item(0, "a"), Item(1, "b"), Item(2, "b") });
            Assert.AreEqual(1, groups.Count, "a lone item gains nothing from a merge");
        }

        [Test]
        public void OwnerPartlyLeftOutIsDroppedEverywhere()
        {
            // Renderer 9 has two sub-meshes; its "c" one is alone, so the renderer cannot be switched off: none of its
            // parts may be merged, or its "a" part would be drawn twice.
            var items = new List<MergeItem> { Item(0, "a"), Item(1, "a", owner: 9), Item(2, "c", owner: 9), Item(3, "a") };
            var groups = MergeGrouping.Group(items);
            Assert.AreEqual(1, groups.Count);
            CollectionAssert.AreEquivalent(new[] { 0, 3 }, groups[0]);
        }
    }
}
