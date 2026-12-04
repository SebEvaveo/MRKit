using System;
using UnityEngine;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Effet d'état du Kit (repris d'Egypte, <c>KhufuCutaway</c>, 2026-12-04) : une coupe qui balaie une boîte et retire ce
    /// qu'elle contient, avec un liseré au bord. Le dessin est fait par le shader des pièces (un asset de l'XP, ex.
    /// <c>GodMode/Egypte/KhufuCutaway</c>), que ce composant pilote par <see cref="MaterialPropertyBlock"/> selon ce contrat :
    /// <c>_CutWorldToFrame</c> (monde → repère de la boîte), <c>_CutMin</c> / <c>_CutMax</c> (boîte retirée dans ce repère),
    /// <c>_CutOn</c>, <c>_CutNormalWS</c> (normale de la tranche, vers la partie retirée), <c>_EdgeGlow</c>, <c>_Highlight</c>,
    /// <c>_CapColor</c> / <c>_CapPattern</c> (repris du premier matériau de chaque pièce).
    /// <para>
    /// Le repère de la boîte est un transform (<see cref="m_Frame"/>) : un enfant tourné ou mis en miroir par l'artiste
    /// remplace toute matrice codée en dur. La coupe balaie l'axe x du repère, de <c>m_Box.max.x</c> vers <c>m_CutX</c>.
    /// À brancher sur un <see cref="StateTarget"/> (<c>Entered</c> → <see cref="SetOpen"/>).
    /// </para>
    /// </summary>
    public sealed class BoxCutaway : MonoBehaviour
    {
        [Tooltip("Renderers coupés (leur matériau suit le contrat de propriétés ci-dessus).")]
        [SerializeField] Renderer[] m_Parts = Array.Empty<Renderer>();
        [Tooltip("Repère de la boîte (mètres à l'échelle 1). Vide = ce transform.")]
        [SerializeField] Transform m_Frame;
        [Tooltip("Boîte retirée une fois la coupe ouverte, dans le repère : min.x est remplacé par le plan de coupe.")]
        [SerializeField] Bounds m_Box = new Bounds(new Vector3(66f, 0f, 58f), new Vector3(118f, 236f, 184f));
        [Tooltip("Plan de coupe ouvert (x du repère).")]
        [SerializeField] float m_CutX = 7f;
        [Tooltip("Objets montrés seulement coupe ouverte.")]
        [SerializeField] GameObject[] m_ShowWhenOpen = Array.Empty<GameObject>();
        [SerializeField, Min(0.05f)] float m_OpenDuration = 1.8f;
        [Tooltip("Liseré pendant le balayage, puis au repos (coupe ouverte).")]
        [SerializeField] Vector2 m_EdgeGlowSweepRest = new Vector2(1.6f, 0.35f);
        [Tooltip("Surbrillance des pièces (0..1), posée par SetHighlight (survol).")]
        [SerializeField, Range(0f, 1f)] float m_HighlightAmount = 0.6f;

        static readonly int k_WorldToFrame = Shader.PropertyToID("_CutWorldToFrame"), k_Min = Shader.PropertyToID("_CutMin"),
            k_Max = Shader.PropertyToID("_CutMax"), k_On = Shader.PropertyToID("_CutOn"), k_Normal = Shader.PropertyToID("_CutNormalWS"),
            k_Edge = Shader.PropertyToID("_EdgeGlow"), k_Highlight = Shader.PropertyToID("_Highlight"),
            k_CapColor = Shader.PropertyToID("_CapColor"), k_CapPattern = Shader.PropertyToID("_CapPattern");

        MaterialPropertyBlock m_Block;
        Color[] m_CapColors = Array.Empty<Color>();
        float[] m_CapPatterns = Array.Empty<float>();
        bool m_Open;
        float m_OpenAmount;
        float m_Hover, m_HoverTarget;
        bool m_Dirty = true;

        public bool IsOpen => m_Open;
        Transform Frame => m_Frame != null ? m_Frame : transform;

        void Awake()
        {
            m_Block = new MaterialPropertyBlock();
            m_CapColors = new Color[m_Parts.Length];
            m_CapPatterns = new float[m_Parts.Length];
            for (var i = 0; i < m_Parts.Length; i++)
            {
                var mat = m_Parts[i] != null ? m_Parts[i].sharedMaterial : null;
                m_CapColors[i] = mat != null && mat.HasProperty(k_CapColor) ? mat.GetColor(k_CapColor) : Color.gray;
                m_CapPatterns[i] = mat != null && mat.HasProperty(k_CapPattern) ? mat.GetFloat(k_CapPattern) : 2f;
            }
            SetShown(false);
        }

        public void SetOpen(bool open)
        {
            if (m_Open == open) return;
            m_Open = open;
            m_Dirty = true;
        }

        public void Toggle() => SetOpen(!m_Open);

        /// <summary>Survol (0 ou 1) : surbrillance des pièces.</summary>
        public void SetHighlight(bool on)
        {
            m_HoverTarget = on ? 1f : 0f;
            m_Dirty = true;
        }

        void LateUpdate()
        {
            var dt = Time.deltaTime;
            var target = m_Open ? 1f : 0f;
            var animating = !Mathf.Approximately(m_OpenAmount, target) || !Mathf.Approximately(m_Hover, m_HoverTarget);
            m_OpenAmount = Mathf.MoveTowards(m_OpenAmount, target, dt / m_OpenDuration);
            m_Hover = Mathf.MoveTowards(m_Hover, m_HoverTarget, dt / 0.15f);
            // la maquette peut bouger (posée sur la table, zoom) : la boîte suit tant que la coupe existe
            if (!animating && !m_Dirty && m_OpenAmount <= 0f) return;
            m_Dirty = false;
            Apply();
        }

        void Apply()
        {
            var e = m_OpenAmount * m_OpenAmount * (3f - 2f * m_OpenAmount);
            var on = m_OpenAmount > 0.001f;
            SetShown(m_OpenAmount > 0.5f);
            var frame = Frame;
            var cutX = Mathf.Lerp(m_Box.max.x, m_CutX, e);   // le plan balaie depuis le bord de la boîte
            var min = new Vector4(cutX, m_Box.min.y, m_Box.min.z, 0f);
            var max = new Vector4(m_Box.max.x, m_Box.max.y, m_Box.max.z, 0f);
            var normalWS = frame.TransformVector(Vector3.right).normalized;   // vers la partie retirée (+x du repère) ; Vector et non Direction : un repère en miroir garde son sens
            var sweeping = m_Open ? m_OpenAmount < 1f : m_OpenAmount > 0f;
            var edge = sweeping ? m_EdgeGlowSweepRest.x : m_EdgeGlowSweepRest.y;
            for (var i = 0; i < m_Parts.Length; i++)
            {
                var r = m_Parts[i];
                if (r == null) continue;
                r.GetPropertyBlock(m_Block);
                m_Block.SetMatrix(k_WorldToFrame, frame.worldToLocalMatrix);
                m_Block.SetVector(k_Min, min);
                m_Block.SetVector(k_Max, max);
                m_Block.SetFloat(k_On, on ? 1f : 0f);
                m_Block.SetVector(k_Normal, normalWS);
                m_Block.SetFloat(k_Edge, on ? edge : 0f);
                m_Block.SetFloat(k_Highlight, m_Hover * m_HighlightAmount);
                m_Block.SetColor(k_CapColor, m_CapColors[i]);
                m_Block.SetFloat(k_CapPattern, m_CapPatterns[i]);
                r.SetPropertyBlock(m_Block);
            }
        }

        void SetShown(bool shown)
        {
            foreach (var go in m_ShowWhenOpen)
                if (go != null && go.activeSelf != shown) go.SetActive(shown);
        }
    }
}
