using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Effet d'état du Kit (repris d'Experis, <c>EXP_RoofReveal</c>, 2026-12-04) : des pièces (un toit) se retirent avec un
    /// hologramme — l'hologramme monte, les pièces réelles s'effacent, puis un front traverse et dissout l'hologramme
    /// pendant qu'il se soulève ; la remise joue la même séquence à l'envers. À brancher sur un <see cref="StateTarget"/>
    /// (<c>Entered</c> → <see cref="SetRevealed"/>). Rien n'est enregistré : les copies holographiques (mêmes meshes) et
    /// les matériaux de fondu sont créés en Play ; positions, matériaux et ombres d'origine sont rendus à la fin.
    /// </summary>
    public sealed class HologramLift : MonoBehaviour
    {
        [Tooltip("Pièces retirées (renderers).")]
        [SerializeField] Renderer[] m_Parts = new Renderer[0];
        [Tooltip("Repère de l'effet (mètres à l'échelle 1) : levée et front y sont mesurés. Vide = ce transform.")]
        [SerializeField] Transform m_Space;
        [Tooltip("Matériau hologramme (shader MRKit/Hologram) ; une copie est faite en Play. Vide = pas d'hologramme, simple fondu.")]
        [SerializeField] Material m_Hologram;
        [Tooltip("Levée pendant la dissolution (m, dans le repère).")]
        [SerializeField] float m_Lift = 4f;
        [Tooltip("Durée de la séquence (s).")]
        [SerializeField, Min(0.05f)] float m_Duration = 2.6f;
        [Tooltip("Montré seulement pièces retirées (ex. l'intérieur sous un toit) ; éteint au départ.")]
        [SerializeField] GameObject m_ShowWhenRevealed;

        static readonly int k_BaseColor = Shader.PropertyToID("_BaseColor"), k_Intensity = Shader.PropertyToID("_Intensity"),
            k_Dissolve = Shader.PropertyToID("_Dissolve"), k_Band = Shader.PropertyToID("_Band"),
            k_SweepMin = Shader.PropertyToID("_SweepMin"), k_SweepMax = Shader.PropertyToID("_SweepMax"), k_Space = Shader.PropertyToID("_HoloSpace");

        Vector3[] m_BasePositions;
        Material[][] m_BaseMaterials, m_FadeMaterials;
        ShadowCastingMode[] m_BaseShadows;
        readonly Dictionary<Material, Material> m_Clones = new Dictionary<Material, Material>();
        readonly List<Renderer> m_Holos = new List<Renderer>();
        Material m_Holo;
        float m_T;
        int m_Direction;
        bool m_Solid = true;
        bool m_Ready;

        public bool Revealed { get; private set; }
        public bool Moving => m_Direction != 0;

        /// <summary>Les pièces retirées (le toit).</summary>
        public System.Collections.Generic.IReadOnlyList<Renderer> Parts => m_Parts;
        Transform Space => m_Space != null ? m_Space : transform;

        void Start() => Init();

        void Init()
        {
            if (m_Ready) return;
            m_Ready = true;
            m_BasePositions = new Vector3[m_Parts.Length];
            m_BaseMaterials = new Material[m_Parts.Length][];
            m_FadeMaterials = new Material[m_Parts.Length][];
            m_BaseShadows = new ShadowCastingMode[m_Parts.Length];
            if (m_Hologram != null) m_Holo = new Material(m_Hologram) { name = m_Hologram.name + " (Play)" };
            float min = 0f, max = 0f;
            var any = false;
            for (var i = 0; i < m_Parts.Length; i++)
            {
                var r = m_Parts[i];
                if (r == null) continue;
                m_BasePositions[i] = r.transform.localPosition;   // local : la maquette est posée sur la table après
                m_BaseMaterials[i] = r.sharedMaterials;
                m_BaseShadows[i] = r.shadowCastingMode;
                m_FadeMaterials[i] = System.Array.ConvertAll(m_BaseMaterials[i], FadeClone);
                if (m_Holo != null && r.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null) m_Holos.Add(HoloCopy(r, mf.sharedMesh));
                var b = r.bounds;
                foreach (var c in new[] { b.min, b.max })
                {
                    var x = Space.InverseTransformPoint(c).x;
                    if (!any) { min = max = x; any = true; }
                    min = Mathf.Min(min, x);
                    max = Mathf.Max(max, x);
                }
            }
            if (m_Holo != null)
            {
                m_Holo.SetFloat(k_SweepMin, min);
                m_Holo.SetFloat(k_SweepMax, max);
            }
            if (m_ShowWhenRevealed != null) m_ShowWhenRevealed.SetActive(false);
        }

        /// <summary>Pièces retirées ou remises (sans effet si elles y sont déjà).</summary>
        public void SetRevealed(bool revealed)
        {
            Init();
            if (Revealed == revealed) return;
            Revealed = revealed;
            m_Direction = revealed ? 1 : -1;
            if (m_ShowWhenRevealed != null) m_ShowWhenRevealed.SetActive(true);
            enabled = true;
        }

        public void Toggle() => SetRevealed(!Revealed);

        static float Smooth(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));

        void Update()
        {
            if (!m_Ready || m_Direction == 0) return;
            m_T = Mathf.Clamp01(m_T + m_Direction * Time.deltaTime / m_Duration);
            var holoUp = Smooth(0f, 0.2f, m_T);
            var solid = 1f - Smooth(0.2f, 0.5f, m_T);
            var dissolve = Smooth(0.45f, 1f, m_T);
            var up = Smooth(0.4f, 1f, m_T);

            var space = Space;
            var rise = space.up * space.lossyScale.y * m_Lift * up;
            var solidVisible = m_T <= 0f || solid > 0.001f;
            for (var i = 0; i < m_Parts.Length; i++)
            {
                var r = m_Parts[i];
                if (r == null) continue;
                var parent = r.transform.parent;
                r.transform.localPosition = m_BasePositions[i] + (parent != null ? parent.InverseTransformVector(rise) : rise);
                r.enabled = solidVisible;
            }
            var fade = solid < 0.999f;
            if (fade && m_Solid) SetSolid(false);
            foreach (var kv in m_Clones)
            {
                var c = kv.Key.HasProperty(k_BaseColor) ? kv.Key.GetColor(k_BaseColor) : Color.white;
                c.a *= solid;
                kv.Value.SetColor(k_BaseColor, c);
            }
            if (m_Holo != null)
            {
                m_Holo.SetMatrix(k_Space, space.worldToLocalMatrix);
                m_Holo.SetFloat(k_Intensity, holoUp);
                m_Holo.SetFloat(k_Dissolve, dissolve);
                m_Holo.SetFloat(k_Band, -1000f);
                var show = holoUp > 0.001f && dissolve < 0.999f;
                foreach (var h in m_Holos) if (h != null) h.enabled = show;
            }

            if ((m_Direction > 0 && m_T >= 1f) || (m_Direction < 0 && m_T <= 0f))
            {
                m_Direction = 0;
                if (m_T <= 0f)
                {
                    SetSolid(true);
                    if (m_ShowWhenRevealed != null) m_ShowWhenRevealed.SetActive(false);
                }
                foreach (var h in m_Holos) if (h != null) h.enabled = false;
            }
        }

        void SetSolid(bool on)
        {
            m_Solid = on;
            for (var i = 0; i < m_Parts.Length; i++)
            {
                if (m_Parts[i] == null) continue;
                m_Parts[i].sharedMaterials = on ? m_BaseMaterials[i] : m_FadeMaterials[i];
                m_Parts[i].shadowCastingMode = on ? m_BaseShadows[i] : ShadowCastingMode.Off;
            }
        }

        Renderer HoloCopy(Renderer source, Mesh mesh)
        {
            var go = new GameObject("Hologram") { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(source.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;   // le mesh de la pièce, rien de modélisé
            var r = go.AddComponent<MeshRenderer>();
            var mats = new Material[mesh.subMeshCount];
            for (var k = 0; k < mats.Length; k++) mats[k] = m_Holo;
            r.sharedMaterials = mats;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.enabled = false;
            return r;
        }

        /// <summary>Copie transparente (mélange alpha) d'un matériau URP Lit, partagée entre les pièces qui l'utilisent.</summary>
        Material FadeClone(Material m)
        {
            if (m == null) return null;
            if (m_Clones.TryGetValue(m, out var c)) return c;
            c = new Material(m) { name = m.name + " (fondu)" };
            c.SetFloat("_Surface", 1f); c.SetFloat("_Blend", 0f); c.SetFloat("_AlphaClip", 0f);
            c.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); c.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            c.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); c.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            c.SetFloat("_ZWrite", 0f);
            c.DisableKeyword("_ALPHATEST_ON");
            c.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            c.SetOverrideTag("RenderType", "Transparent");
            c.renderQueue = (int)RenderQueue.Transparent;
            c.SetShaderPassEnabled("DepthOnly", false);
            c.SetShaderPassEnabled("ShadowCaster", false);
            m_Clones[m] = c;
            return c;
        }

        void OnDestroy()
        {
            foreach (var c in m_Clones.Values) if (c != null) Destroy(c);
            if (m_Holo != null) Destroy(m_Holo);
        }

        internal void SetForTest(Renderer[] parts, Transform space) { m_Parts = parts; m_Space = space; }
    }
}
