using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Effet d'état du Kit (repris d'Experis, <c>ExperisBoardReveal</c>, 2026-12-04) : un objet (la maquette) reste caché,
    /// puis apparaît en hologramme ; un front le traverse et laisse l'objet réel derrière lui. À brancher sur un
    /// <see cref="StateTarget"/> (<c>Entered</c> de la valeur d'apparition → <see cref="Play"/>). Les copies holographiques
    /// partagent les meshes de l'objet (rien n'est modélisé) et sont détruites à la fin ; seuls les renderers que cet
    /// effet a cachés (<c>forceRenderingOff</c>) sont rendus.
    /// </summary>
    public sealed class HologramAppear : MonoBehaviour
    {
        [Tooltip("Objet qui apparaît. Vide = ce transform.")]
        [SerializeField] Transform m_Target;
        [Tooltip("Repère du front (mètres à l'échelle 1, balayage en x). Vide = l'objet.")]
        [SerializeField] Transform m_Space;
        [Tooltip("Matériau hologramme (shader MRKit/Hologram). Vide = l'objet apparaît d'un coup.")]
        [SerializeField] Material m_Hologram;
        [Tooltip("Cacher l'objet jusqu'à Play().")]
        [SerializeField] bool m_HideUntilPlay = true;
        [SerializeField, Range(0.5f, 8f)] float m_Duration = 2.8f;
        [Tooltip("Part de l'apparition passée à allumer l'hologramme avant le départ du front.")]
        [SerializeField, Range(0f, 0.6f)] float m_GlowShare = 0.25f;

        static readonly int k_Intensity = Shader.PropertyToID("_Intensity"), k_Dissolve = Shader.PropertyToID("_Dissolve"),
            k_Band = Shader.PropertyToID("_Band"), k_SweepMin = Shader.PropertyToID("_SweepMin"),
            k_SweepMax = Shader.PropertyToID("_SweepMax"), k_Space = Shader.PropertyToID("_HoloSpace");

        readonly List<Renderer> m_Real = new List<Renderer>();
        readonly List<float> m_Front = new List<float>();
        readonly List<GameObject> m_Holos = new List<GameObject>();
        Material m_Holo;
        float m_T = -1f;
        bool m_Done;

        Transform Target => m_Target != null ? m_Target : transform;
        Transform Space => m_Space != null ? m_Space : Target;

        /// <summary>L'objet est montré et son apparition finie (ou il n'y en a pas).</summary>
        public bool Shown => (m_Done || !m_HideUntilPlay) && Target.gameObject.activeInHierarchy;

        void Start()
        {
            if (m_HideUntilPlay && m_T < 0f && Target != transform) Target.gameObject.SetActive(false);
        }

        /// <summary>Montre l'objet avec le balayage (d'un coup sans matériau hologramme).</summary>
        public void Play()
        {
            if (m_T >= 0f || m_Done) return;
            Target.gameObject.SetActive(true);
            if (!m_HideUntilPlay || m_Hologram == null)
            {
                m_Done = true;
                return;
            }
            m_Holo = new Material(m_Hologram) { name = m_Hologram.name + " (apparition)" };
            Collect();
            m_T = 0f;
            Apply();
        }

        void Collect()
        {
            // Premier niveau de détail seulement : une copie n'est pas pilotée par le LODGroup.
            var coarse = new HashSet<Renderer>();
            foreach (var group in Target.GetComponentsInChildren<LODGroup>())
            {
                var lods = group.GetLODs();
                for (var i = 1; i < lods.Length; i++)
                    foreach (var r in lods[i].renderers)
                        if (r != null) coarse.Add(r);
            }
            var min = float.MaxValue;
            var max = float.MinValue;
            var centres = new List<float>();
            foreach (var r in Target.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r.forceRenderingOff) continue;   // caché par quelqu'un d'autre : pas à nous de le montrer
                var bounds = r.bounds;
                var a = Space.InverseTransformPoint(bounds.min).x;
                var b = Space.InverseTransformPoint(bounds.max).x;
                min = Mathf.Min(min, Mathf.Min(a, b));
                max = Mathf.Max(max, Mathf.Max(a, b));
                r.forceRenderingOff = true;
                m_Real.Add(r);
                centres.Add(Space.InverseTransformPoint(bounds.center).x);
                if (!coarse.Contains(r) && r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh != null)
                    m_Holos.Add(HoloCopy(r, filter.sharedMesh));
            }
            if (m_Real.Count == 0) min = max = 0f;
            foreach (var x in centres) m_Front.Add(Mathf.InverseLerp(min, max, x));
            m_Holo.SetFloat(k_SweepMin, min);
            m_Holo.SetFloat(k_SweepMax, max);
        }

        GameObject HoloCopy(Renderer source, Mesh mesh)
        {
            var go = new GameObject("Apparition Hologram") { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(source.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            var mats = new Material[mesh.subMeshCount];
            for (var k = 0; k < mats.Length; k++) mats[k] = m_Holo;
            r.sharedMaterials = mats;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }

        void LateUpdate()
        {
            if (m_T < 0f || m_Holo == null) return;
            m_T = Mathf.Min(1f, m_T + Time.deltaTime / m_Duration);
            Apply();
            if (m_T >= 1f)
            {
                Finish();
                m_Done = true;
            }
        }

        void Apply()
        {
            var glow = m_GlowShare > 0f ? Mathf.SmoothStep(0f, 1f, m_T / m_GlowShare) : 1f;
            var front = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(m_GlowShare, 1f, m_T));
            m_Holo.SetMatrix(k_Space, Space.worldToLocalMatrix);
            m_Holo.SetFloat(k_Intensity, glow);
            m_Holo.SetFloat(k_Dissolve, front);
            m_Holo.SetFloat(k_Band, -1000f);
            for (var i = 0; i < m_Real.Count; i++)
                if (m_Real[i] != null) m_Real[i].forceRenderingOff = front <= 0f || m_Front[i] > front;
        }

        void Finish()
        {
            foreach (var r in m_Real) if (r != null) r.forceRenderingOff = false;
            foreach (var go in m_Holos) if (go != null) Destroy(go);
            m_Real.Clear();
            m_Front.Clear();
            m_Holos.Clear();
            if (m_Holo != null) Destroy(m_Holo);
            m_Holo = null;
        }

        void OnDestroy()
        {
            if (m_Holo != null) Finish();
        }
    }
}
