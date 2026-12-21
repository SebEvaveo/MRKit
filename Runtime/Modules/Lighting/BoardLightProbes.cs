using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Evaveo.MRKit.Lighting
{
    /// <summary>
    /// Light probes qui suivent le plateau (Kit Lighting, 2026-12-15). Les probes de Unity sont figées dans le monde, à la
    /// pose de la cuisson ; le plateau, lui, est posé et tourné sur la table au runtime. Celles de la variante montrée
    /// (<see cref="PrefabLightmaps.CurrentProbes"/>, relevées dans l'espace du plateau à la cuisson) sont lues ici à la
    /// position de chaque objet mobile <b>sur le plateau</b>, tournées de la rotation du plateau, et données au renderer
    /// (<see cref="LightProbeUsage.CustomProvided"/>). Recalcul seulement quand le plateau bouge, qu'un objet se déplace
    /// sur le plateau ou que la variante change. Local à chaque casque : rien sur le réseau.
    /// Objets suivis : les renderers sous le plateau qui ne sont pas dans les lightmaps et lisent les probes (Blend Probes).
    /// Posé sur la racine du plateau par la cuisson des variantes quand la scène a des probes.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BoardLightProbes : MonoBehaviour, Evaveo.MRKit.Core.IBoardProbeSampler
    {
        [Tooltip("Lightmaps du plateau (vide = celles de cet objet ou d'un parent).")]
        [SerializeField] PrefabLightmaps m_Lightmaps;
        [Tooltip("Déplacement d'un objet sur le plateau (unités du plateau) au-delà duquel son éclairage est recalculé.")]
        [SerializeField, Min(0f)] float m_MoveThreshold = 0.05f;
        [Tooltip("Probes mélangées autour d'un objet (les plus proches).")]
        [SerializeField, Range(1, 8)] int m_Neighbours = 4;
        [Tooltip("Délai entre deux recherches des objets apparus sous le plateau (secondes).")]
        [SerializeField, Min(0.1f)] float m_RescanInterval = 0.5f;

        sealed class Tracked
        {
            public Vector3 Local;
            public bool Done;
        }

        readonly Dictionary<Renderer, Tracked> m_Tracked = new();
        readonly List<Renderer> m_Scan = new();
        readonly List<Renderer> m_Gone = new();
        readonly SphericalHarmonicsL2[] m_Sh = new SphericalHarmonicsL2[1];
        readonly Vector4[] m_Occlusion = { Vector4.one };
        MaterialPropertyBlock m_Block;
        PrefabLightmaps.ProbeSet m_Probes;
        Vector3 m_Position;
        Quaternion m_Rotation;
        Vector3 m_Scale;
        float m_NextScan;
        bool m_AllDirty = true;

        /// <summary>Objets éclairés en ce moment (tests, diagnostic).</summary>
        public int TrackedCount => m_Tracked.Count;

        void OnEnable()
        {
            if (m_Lightmaps == null) m_Lightmaps = GetComponentInParent<PrefabLightmaps>(true);
            m_Block ??= new MaterialPropertyBlock();
            if (m_Lightmaps != null) m_Lightmaps.VariantChanged += OnVariant;
            m_Probes = m_Lightmaps != null ? m_Lightmaps.CurrentProbes : default;
            m_NextScan = 0f;
            m_AllDirty = true;
        }

        void OnDisable()
        {
            if (m_Lightmaps != null) m_Lightmaps.VariantChanged -= OnVariant;
            foreach (var kv in m_Tracked) Release(kv.Key);
            m_Tracked.Clear();
        }

        void OnVariant(string key)
        {
            m_Probes = m_Lightmaps.CurrentProbes;
            m_AllDirty = true;
            if (m_Probes.Count > 0) return;
            // variante sans probes : les objets reprennent celles de la scène
            foreach (var kv in m_Tracked) Release(kv.Key);
            m_Tracked.Clear();
        }

        void LateUpdate() => Refresh(Time.unscaledTime);

        /// <summary>Un passage : recherche des objets si c'est l'heure, puis recalcul de ce qui a bougé.</summary>
        public void Refresh(float now)
        {
            if (m_Probes.Count == 0) return;
            if (now >= m_NextScan) { Scan(); m_NextScan = now + m_RescanInterval; }

            var t = transform;
            if (t.position != m_Position || t.rotation != m_Rotation || t.lossyScale != m_Scale)
            {
                m_Position = t.position; m_Rotation = t.rotation; m_Scale = t.lossyScale;
                m_AllDirty = true;
            }

            var limit = m_MoveThreshold * m_MoveThreshold;
            foreach (var kv in m_Tracked)
            {
                var r = kv.Key;
                if (r == null) continue;
                var local = t.InverseTransformPoint(Center(r));
                var s = kv.Value;
                if (!m_AllDirty && s.Done && (local - s.Local).sqrMagnitude < limit) continue;
                s.Local = local;
                s.Done = Light(r, local);
            }
            m_AllDirty = false;
        }

        void Scan()
        {
            GetComponentsInChildren(true, m_Scan);
            foreach (var r in m_Scan)
                if (!m_Tracked.ContainsKey(r) && Follows(r))
                    m_Tracked.Add(r, new Tracked());
            m_Gone.Clear();
            foreach (var kv in m_Tracked)
                if (kv.Key == null || !kv.Key.transform.IsChildOf(transform) || Baked(kv.Key)) m_Gone.Add(kv.Key);
            foreach (var r in m_Gone)
            {
                if (r != null) Release(r);
                m_Tracked.Remove(r);
            }
        }

        /// <summary>Le renderer lit les probes et n'est pas dans les lightmaps.</summary>
        static bool Follows(Renderer r) =>
            r.lightProbeUsage == LightProbeUsage.BlendProbes && !Baked(r) && r is MeshRenderer or SkinnedMeshRenderer;

        static bool Baked(Renderer r) => r.lightmapIndex >= 0 && r.lightmapIndex < 0xFFFE;

        static Vector3 Center(Renderer r) => r.probeAnchor != null ? r.probeAnchor.position : r.bounds.center;

        /// <summary>
        /// Lumière des probes du plateau en un point du monde, pour ce qui est dessiné sans renderer
        /// (<see cref="Evaveo.MRKit.Core.IBoardProbeSampler"/>). Lit les probes de la variante montrée, même hors Play.
        /// </summary>
        public bool TrySample(Vector3 worldPosition, out SphericalHarmonicsL2 sh)
        {
            sh = default;
            if (m_Lightmaps == null) m_Lightmaps = GetComponentInParent<PrefabLightmaps>(true);
            var probes = m_Probes.Count > 0 ? m_Probes : m_Lightmaps != null ? m_Lightmaps.CurrentProbes : default;
            if (probes.Count == 0) return false;
            var local = transform.InverseTransformPoint(worldPosition);
            if (!BoardProbeMath.Interpolate(probes.Positions, probes.Coefficients, local, out var raw, m_Neighbours))
                return false;
            sh = BoardProbeMath.Rotate(raw, transform.rotation);
            return true;
        }

        bool Light(Renderer r, Vector3 local)
        {
            if (!BoardProbeMath.Interpolate(m_Probes.Positions, m_Probes.Coefficients, local, out var sh, m_Neighbours))
                return false;
            m_Sh[0] = BoardProbeMath.Rotate(sh, transform.rotation);
            r.GetPropertyBlock(m_Block);
            m_Block.CopySHCoefficientArraysFrom(m_Sh);
            m_Block.CopyProbeOcclusionArrayFrom(m_Occlusion);
            r.SetPropertyBlock(m_Block);
            r.lightProbeUsage = LightProbeUsage.CustomProvided;
            return true;
        }

        void Release(Renderer r)
        {
            if (r == null || r.lightProbeUsage != LightProbeUsage.CustomProvided) return;
            r.lightProbeUsage = LightProbeUsage.BlendProbes;
        }
    }
}
