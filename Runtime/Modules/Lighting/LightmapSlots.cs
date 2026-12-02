using System.Collections.Generic;

namespace Evaveo.MRKit.Lighting
{
    /// <summary>
    /// Where a prefab's own lightmaps go in the scene's lightmap list: appended after the scene's, a lightmap already
    /// there (same prefab twice, board re-enabled) reused. Pure logic; <see cref="PrefabLightmaps"/> applies it.
    /// </summary>
    public static class LightmapSlots
    {
        /// <summary>
        /// The scene's list followed by the <paramref name="added"/> entries it does not have yet.
        /// <paramref name="map"/>[i] = index of <paramref name="added"/>[i] in the result. Null entries are never shared.
        /// </summary>
        public static List<T> Merge<T>(IList<T> existing, IList<T> added, out int[] map) where T : class
        {
            var all = existing != null ? new List<T>(existing) : new List<T>();
            var count = added?.Count ?? 0;
            map = new int[count];
            for (var i = 0; i < count; i++)
            {
                var item = added[i];
                var at = item != null ? all.IndexOf(item) : -1;
                if (at < 0)
                {
                    at = all.Count;
                    all.Add(item);
                }
                map[i] = at;
            }
            return all;
        }

        /// <summary>A renderer's index in the prefab's lightmaps turned into the scene's; -1 = not lightmapped.</summary>
        public static int Remap(int index, int[] map) =>
            map != null && index >= 0 && index < map.Length ? map[index] : -1;
    }
}
