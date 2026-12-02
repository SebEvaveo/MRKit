using System.Collections.Generic;
using System.Linq;

namespace Evaveo.MRKit.Editor
{
    /// <summary>One sub-mesh of one renderer, candidate to a merge.</summary>
    public struct MergeItem
    {
        public int Index;
        /// <summary>The renderer it belongs to: a renderer is switched off only if all its sub-meshes are merged.</summary>
        public int Owner;
        public string MaterialKey;
        public int Layer;
        public bool CastShadows;
        public int Vertices;
    }

    /// <summary>
    /// Which sub-meshes are merged together: same material, layer and shadow casting, chunks of at most
    /// <c>maxVertices</c>. A lone item is left alone, and so is every part of a renderer one of whose parts is left
    /// alone (it stays on, its merged parts would be drawn twice). Pure logic; <c>MeshMerger</c> builds the meshes.
    /// </summary>
    public static class MergeGrouping
    {
        public static List<List<int>> Group(IReadOnlyList<MergeItem> items, int maxVertices = 65000)
        {
            var candidates = items.ToList();
            while (true)
            {
                var groups = Chunk(candidates, maxVertices);
                var merged = new HashSet<int>(groups.SelectMany(g => g));
                var partial = new HashSet<int>(candidates
                    .GroupBy(i => i.Owner)
                    .Where(o => o.Any(i => merged.Contains(i.Index)) && o.Any(i => !merged.Contains(i.Index)))
                    .Select(o => o.Key));
                if (partial.Count == 0)
                    return groups;
                candidates = candidates.Where(i => !partial.Contains(i.Owner)).ToList();
            }
        }

        static List<List<int>> Chunk(List<MergeItem> items, int maxVertices)
        {
            var result = new List<List<int>>();
            foreach (var key in items.GroupBy(i => (i.MaterialKey, i.Layer, i.CastShadows)))
            {
                var chunk = new List<int>();
                var vertices = 0;
                foreach (var item in key)
                {
                    if (chunk.Count > 0 && vertices + item.Vertices > maxVertices)
                    {
                        result.Add(chunk);
                        chunk = new List<int>();
                        vertices = 0;
                    }
                    chunk.Add(item.Index);
                    vertices += item.Vertices;
                }
                result.Add(chunk);
            }
            result.RemoveAll(g => g.Count < 2);
            return result;
        }
    }
}
