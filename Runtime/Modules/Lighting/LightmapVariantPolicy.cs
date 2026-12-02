using System.Collections.Generic;

namespace Evaveo.MRKit.Lighting
{
    /// <summary>
    /// Lightmap shader variants kept in builds. The baked lighting lives in prefabs (<see cref="PrefabLightmaps"/>),
    /// so Unity's automatic stripping, which only looks at baked scenes, would drop them all; but keeping every mode
    /// multiplies the variants of each lit shader (a 1 h 30 build on 2026-11-02). Only what the baker produces is kept:
    /// plain lightmaps (non-directional) and Subtractive mixed lighting. Keys = <c>GraphicsSettings</c> fields.
    /// </summary>
    public static class LightmapVariantPolicy
    {
        /// <summary>Custom (1) lightmap stripping: the keep flags below are used as they are.</summary>
        public const int CustomStripping = 1;

        public static readonly IReadOnlyDictionary<string, bool> Desired = new Dictionary<string, bool>
        {
            ["m_LightmapKeepPlain"] = true,
            ["m_LightmapKeepDirCombined"] = false,
            ["m_LightmapKeepDynamicPlain"] = false,
            ["m_LightmapKeepDynamicDirCombined"] = false,
            ["m_LightmapKeepShadowMask"] = false,
            ["m_LightmapKeepSubtractive"] = true,
        };

        public static bool IsSatisfied(IReadOnlyDictionary<string, bool> current, int stripping)
        {
            if (stripping != CustomStripping || current == null)
                return false;
            foreach (var kv in Desired)
            {
                if (!current.TryGetValue(kv.Key, out var value) || value != kv.Value)
                    return false;
            }
            return true;
        }
    }
}
