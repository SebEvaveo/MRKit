using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Evaveo.MRKit.Lighting
{
    /// <summary>
    /// Baked lighting carried by a prefab. Unity keeps lightmaps in the scene, not in the prefab: a board instantiated
    /// at runtime would lose them. This component holds the prefab's lightmaps, each renderer's slot and the baked
    /// state of its lights, and puts them back on <c>Awake</c>. Lightmaps are in the renderers' own UVs, so the board
    /// can be moved, turned and scaled on the table: its baked light and shadows follow it.
    /// Filled by the editor baker (<c>PrefabLightmapBaker</c>), never by hand.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PrefabLightmaps : MonoBehaviour
    {
        [Serializable]
        public struct Map
        {
            public Texture2D Color;
            public Texture2D Direction;
            public Texture2D ShadowMask;
        }

        [Serializable]
        public struct Slot
        {
            public Renderer Renderer;
            public int Lightmap;
            public Vector4 ScaleOffset;
        }

        [Serializable]
        public struct BakedLight
        {
            public Light Light;
            public LightmapBakeType BakeType;
            public MixedLightingMode MixedMode;
            [Tooltip("Shadowmask channel of the light (Shadowmask mode): without it the baked shadows are not read.")]
            public int OcclusionMaskChannel;
        }

        /// <summary>
        /// A named set of slots (one bake of the same board in another state: an epoch, a season…). Its lightmaps are in
        /// <see cref="m_Maps"/> with the others: all are registered once, switching only re-points the renderers.
        /// </summary>
        [Serializable]
        public struct Variant
        {
            public string Key;
            public Slot[] Slots;
            [Tooltip("When this variant was baked (editor info).")]
            public string BakedAt;
            [Tooltip("The scene's light probes at this bake, in the board's space (BoardLightProbes).")]
            public ProbeSet Probes;
        }

        /// <summary>
        /// Light probes baked with the board, in its own space: positions local to the board, lighting turned by the
        /// inverse of its rotation at the bake (<see cref="BoardProbeMath.Stride"/> coefficients per probe). The
        /// board moves on the table: <see cref="BoardLightProbes"/> reads them where the moving objects are.
        /// </summary>
        [Serializable]
        public struct ProbeSet
        {
            public Vector3[] Positions;
            public float[] Coefficients;
            public int Count => Positions?.Length ?? 0;
        }

        [SerializeField] Map[] m_Maps = Array.Empty<Map>();
        [SerializeField] Slot[] m_Slots = Array.Empty<Slot>();
        [Tooltip("Bakes of the board in several states (epochs…). Empty = a single bake (Slots).")]
        [SerializeField] Variant[] m_Variants = Array.Empty<Variant>();
        [Tooltip("Variant shown at start (empty = the first).")]
        [SerializeField] string m_DefaultVariant;

        int[] m_Remap;          // own map index → index in LightmapSettings.lightmaps (after Apply)
        string m_Current;
        [SerializeField] BakedLight[] m_Lights = Array.Empty<BakedLight>();
        [SerializeField] LightmapsMode m_Mode = LightmapsMode.NonDirectional;

        [Tooltip("Colour of the realtime shadows cast by moving objects on the baked ones (Subtractive mode).")]
        [SerializeField] Color m_SubtractiveShadowColor = new Color(0.42f, 0.48f, 0.63f);

        [Tooltip("Lightmapped renderers stop casting realtime shadows: theirs are in the lightmaps. Only what is not " +
                 "baked (moving vehicles…) still draws into the shadow map.")]
        [SerializeField] bool m_NoRealtimeShadowsWhenBaked = true;

        [Tooltip("When the bake was made (set by the baker).")]
        [SerializeField] string m_BakedAt;
        [Tooltip("The prefab's renderers at the bake (BoardFingerprint): differs = to bake again.")]
        [SerializeField] string m_Fingerprint;

        public int SlotCount => m_Slots.Length;
        public int MapCount => m_Maps.Length;
        public string BakedAt => m_BakedAt;
        public string Fingerprint => m_Fingerprint;
        public IReadOnlyList<Slot> Slots => m_Slots;
        public IReadOnlyList<Variant> Variants => m_Variants;
        /// <summary>Key of the variant shown (null if none).</summary>
        public string CurrentVariant => m_Current;
        /// <summary>Variante montrée au départ (vide = la première).</summary>
        public string DefaultVariant => m_DefaultVariant;

        /// <summary>The variant shown changed (its key).</summary>
        public event Action<string> VariantChanged;

        /// <summary>Light probes of the variant shown (empty if none were baked).</summary>
        public ProbeSet CurrentProbes
        {
            get
            {
                var v = IndexOfVariant(m_Current);
                return v >= 0 ? m_Variants[v].Probes : default;
            }
        }

        /// <summary>The variant is baked.</summary>
        public bool HasVariant(string key) => IndexOfVariant(key) >= 0;

        int IndexOfVariant(string key)
        {
            if (string.IsNullOrEmpty(key))
                return -1;
            for (var i = 0; i < m_Variants.Length; i++)
                if (m_Variants[i].Key == key)
                    return i;
            return -1;
        }

        void Awake() => Apply();

        /// <summary>
        /// Shows the bake <paramref name="key"/>: its renderers take their slot; the renderers baked only in other variants
        /// lose theirs (they are expected to be hidden in this state). False if the variant is not baked (nothing changes).
        /// </summary>
        public bool UseVariant(string key)
        {
            var v = IndexOfVariant(key);
            if (v < 0)
                return false;
            if (m_Remap == null)
                Apply();    // registers the maps, then comes back here through the default variant
            if (m_Current == key)
                return true;
            var chosen = new HashSet<Renderer>();
            foreach (var slot in m_Variants[v].Slots)
                if (slot.Renderer != null)
                    chosen.Add(slot.Renderer);
            foreach (var other in m_Variants)
                foreach (var slot in other.Slots)
                    if (slot.Renderer != null && !chosen.Contains(slot.Renderer))
                    {
                        slot.Renderer.lightmapIndex = -1;
                        // no baked shadow any more in this state: its realtime shadow comes back
                        if (m_NoRealtimeShadowsWhenBaked) slot.Renderer.shadowCastingMode = ShadowCastingMode.On;
                    }
            foreach (var slot in m_Variants[v].Slots)
                Point(slot);
            m_Current = key;
            VariantChanged?.Invoke(key);
            return true;
        }

        void Point(Slot slot)
        {
            if (slot.Renderer == null || m_Remap == null)
                return;
            slot.Renderer.lightmapIndex = slot.Lightmap >= 0 && slot.Lightmap < m_Remap.Length ? m_Remap[slot.Lightmap] : -1;
            slot.Renderer.lightmapScaleOffset = slot.ScaleOffset;
            if (m_NoRealtimeShadowsWhenBaked && slot.Renderer.lightmapIndex >= 0)
                slot.Renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>Adds the prefab's lightmaps to the scene's and points the renderers at them. Safe to call twice.</summary>
        public void Apply()
        {
            if (m_Maps.Length == 0)
                return;
            var scene = LightmapSettings.lightmaps ?? Array.Empty<LightmapData>();
            var sceneKeys = new Texture2D[scene.Length];
            for (var i = 0; i < scene.Length; i++)
                sceneKeys[i] = scene[i]?.lightmapColor;
            var ownKeys = new Texture2D[m_Maps.Length];
            for (var i = 0; i < m_Maps.Length; i++)
                ownKeys[i] = m_Maps[i].Color;

            var keys = LightmapSlots.Merge(sceneKeys, ownKeys, out var map);
            var data = new LightmapData[keys.Count];
            for (var i = 0; i < scene.Length; i++)
                data[i] = scene[i];
            for (var i = 0; i < m_Maps.Length; i++)
            {
                if (map[i] < scene.Length)
                    continue;   // Already in the scene's list.
                data[map[i]] = new LightmapData
                {
                    lightmapColor = m_Maps[i].Color,
                    lightmapDir = m_Maps[i].Direction,
                    shadowMask = m_Maps[i].ShadowMask,
                };
            }
            LightmapSettings.lightmapsMode = m_Mode;
            LightmapSettings.lightmaps = data;

            m_Remap = new int[m_Maps.Length];
            for (var i = 0; i < m_Maps.Length; i++)
                m_Remap[i] = LightmapSlots.Remap(i, map);
            foreach (var slot in m_Slots)
                Point(slot);
            if (m_Variants.Length > 0)
            {
                var start = m_Current ?? (HasVariant(m_DefaultVariant) ? m_DefaultVariant : m_Variants[0].Key);
                m_Current = null;
                UseVariant(start);
            }

            // Without their baked state the lights would light the baked renderers a second time, in realtime.
            // A prefab cannot keep a reference to a light of the scene (the sun): an empty one is the scene's sun.
            var used = new HashSet<Light>();
            foreach (var l in m_Lights)
            {
                var light = l.Light != null ? l.Light : SceneSun(used);
                if (light == null)
                    continue;
                used.Add(light);
                var shadowmask = l.BakeType == LightmapBakeType.Mixed && l.MixedMode == MixedLightingMode.Shadowmask;
                light.bakingOutput = new LightBakingOutput
                {
                    isBaked = true,
                    lightmapBakeType = l.BakeType,
                    mixedLightingMode = l.MixedMode,
                    probeOcclusionLightIndex = -1,
                    // Shadowmask: the baked shadows of the static objects are in this channel of the shadowmask maps
                    occlusionMaskChannel = shadowmask ? Mathf.Clamp(l.OcclusionMaskChannel, 0, 3) : -1,
                };
            }
            RenderSettings.subtractiveShadowColor = m_SubtractiveShadowColor;
        }

        static Light SceneSun(HashSet<Light> used)
        {
            var sun = RenderSettings.sun;
            if (sun != null && !used.Contains(sun))
                return sun;
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional && l.bakingOutput.lightmapBakeType != LightmapBakeType.Realtime && !used.Contains(l))
                    return l;
            return null;
        }

        /// <summary>
        /// Editor preview only: forgets what <see cref="Apply"/> registered (the caller put the scene's lightmaps back),
        /// so the next <see cref="Apply"/> / <see cref="UseVariant"/> registers again.
        /// </summary>
        public void ForgetApplied()
        {
            m_Remap = null;
            m_Current = null;
        }

#if UNITY_EDITOR
        /// <summary>Editor baker only.</summary>
        public void SetBake(Map[] maps, Slot[] slots, BakedLight[] lights, LightmapsMode mode)
        {
            m_Maps = maps ?? Array.Empty<Map>();
            m_Slots = slots ?? Array.Empty<Slot>();
            m_Lights = lights ?? Array.Empty<BakedLight>();
            m_Mode = mode;
        }

        /// <summary>
        /// Editor baker only: stores (or replaces) the variant <paramref name="key"/>; <paramref name="slots"/> index
        /// <paramref name="maps"/>. Maps no longer used by any slot are dropped, the others renumbered.
        /// </summary>
        public void SetVariant(string key, Map[] maps, Slot[] slots, BakedLight[] lights, LightmapsMode mode, string bakedAt = null,
            ProbeSet probes = default)
        {
            var all = new List<Map>(m_Maps);
            var remapped = new Slot[slots?.Length ?? 0];
            for (var i = 0; i < remapped.Length; i++)
            {
                var s = slots[i];
                if (s.Lightmap >= 0 && s.Lightmap < maps.Length)
                {
                    var at = all.FindIndex(m => m.Color == maps[s.Lightmap].Color);
                    if (at < 0) { all.Add(maps[s.Lightmap]); at = all.Count - 1; }
                    s.Lightmap = at;
                }
                remapped[i] = s;
            }
            var variants = new List<Variant>(m_Variants);
            var v = variants.FindIndex(x => x.Key == key);
            var made = new Variant { Key = key, Slots = remapped, BakedAt = bakedAt, Probes = probes };
            if (v >= 0) variants[v] = made;
            else variants.Add(made);

            // drop the maps nobody points at any more (a variant baked again)
            var used = new bool[all.Count];
            foreach (var s in m_Slots) if (s.Lightmap >= 0 && s.Lightmap < used.Length) used[s.Lightmap] = true;
            foreach (var x in variants) foreach (var s in x.Slots) if (s.Lightmap >= 0 && s.Lightmap < used.Length) used[s.Lightmap] = true;
            var newIndex = new int[all.Count];
            var kept = new List<Map>();
            for (var i = 0; i < all.Count; i++) { newIndex[i] = used[i] ? kept.Count : -1; if (used[i]) kept.Add(all[i]); }
            Slot[] Renumber(Slot[] src)
            {
                var r = new Slot[src.Length];
                for (var i = 0; i < src.Length; i++) { r[i] = src[i]; if (r[i].Lightmap >= 0 && r[i].Lightmap < newIndex.Length) r[i].Lightmap = newIndex[r[i].Lightmap]; }
                return r;
            }
            m_Slots = Renumber(m_Slots);
            for (var i = 0; i < variants.Count; i++)
            {
                var x = variants[i];
                x.Slots = Renumber(x.Slots);
                variants[i] = x;
            }
            m_Maps = kept.ToArray();
            m_Variants = variants.ToArray();
            if (lights != null) m_Lights = lights;
            m_Mode = mode;
        }

        /// <summary>Editor baker only: forgets every bake (single and variants) before a full bake by variant.</summary>
        public void ClearBake()
        {
            m_Maps = Array.Empty<Map>();
            m_Slots = Array.Empty<Slot>();
            m_Variants = Array.Empty<Variant>();
            m_Lights = Array.Empty<BakedLight>();
        }

        /// <summary>Editor baker only.</summary>
        public void SetDefaultVariant(string key) => m_DefaultVariant = key;

        /// <summary>Editor baker only.</summary>
        public void SetBakeStamp(string bakedAt, string fingerprint)
        {
            m_BakedAt = bakedAt;
            m_Fingerprint = fingerprint;
        }
#endif
    }
}
