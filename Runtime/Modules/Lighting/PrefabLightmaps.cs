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
        }

        [SerializeField] Map[] m_Maps = Array.Empty<Map>();
        [SerializeField] Slot[] m_Slots = Array.Empty<Slot>();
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

        void Awake() => Apply();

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

            foreach (var slot in m_Slots)
            {
                if (slot.Renderer == null)
                    continue;
                slot.Renderer.lightmapIndex = LightmapSlots.Remap(slot.Lightmap, map);
                slot.Renderer.lightmapScaleOffset = slot.ScaleOffset;
                if (m_NoRealtimeShadowsWhenBaked && slot.Renderer.lightmapIndex >= 0)
                    slot.Renderer.shadowCastingMode = ShadowCastingMode.Off;
            }

            // Without their baked state the lights would light the baked renderers a second time, in realtime.
            foreach (var l in m_Lights)
            {
                if (l.Light == null)
                    continue;
                l.Light.bakingOutput = new LightBakingOutput
                {
                    isBaked = true,
                    lightmapBakeType = l.BakeType,
                    mixedLightingMode = l.MixedMode,
                    probeOcclusionLightIndex = -1,
                    occlusionMaskChannel = -1,
                };
            }
            RenderSettings.subtractiveShadowColor = m_SubtractiveShadowColor;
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

        /// <summary>Editor baker only.</summary>
        public void SetBakeStamp(string bakedAt, string fingerprint)
        {
            m_BakedAt = bakedAt;
            m_Fingerprint = fingerprint;
        }
#endif
    }
}
