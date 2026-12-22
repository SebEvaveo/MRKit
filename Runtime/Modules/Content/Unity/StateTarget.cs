using System;
using UnityEngine;
using UnityEngine.Events;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Ce qu'un état fait à l'écran (spec §4.5), réglé dans la maquette par l'artiste, sans code d'XP : pour chaque
    /// valeur, objets montrés / cachés, renderers coupés (<c>forceRenderingOff</c>, l'objet reste actif), paramètre
    /// d'<see cref="Animator"/>, teinte par <see cref="MaterialPropertyBlock"/> (matériaux intacts ; l'émission d'un
    /// matériau émissif est teintée de même), et un
    /// <see cref="UnityEvent"/> pour un effet du Kit. Posé sur l'ancrage d'une entité qui a le composant <c>states</c>,
    /// ou n'importe où dans la maquette avec <see cref="m_Global"/> pour un état global (<c>g.&lt;nom&gt;</c>).
    /// </summary>
    public sealed class StateTarget : MonoBehaviour
    {
        [Serializable]
        public sealed class Look
        {
            [Tooltip("Valeur de l'état (ex. open, closed, winter).")]
            public string Value;
            public GameObject[] Show = Array.Empty<GameObject>();
            public GameObject[] Hide = Array.Empty<GameObject>();
            [Tooltip("Renderers coupés dans cet état (rendus dans les autres).")]
            public Renderer[] RenderOff = Array.Empty<Renderer>();
            [Tooltip("Paramètre booléen ou trigger de l'Animator ci-dessous (vide : rien).")]
            public string AnimatorParameter;
            [Tooltip("Coché : trigger ; sinon booléen mis à vrai dans cet état, faux dans les autres.")]
            public bool AnimatorTrigger;
            public bool Tint;
            public Color TintColor = Color.white;
            public UnityEvent Entered = new UnityEvent();
        }

        [Tooltip("Vide : état de l'entité dont l'ancrage porte ce composant. Sinon : nom d'un état global du contenu.")]
        [SerializeField] string m_Global;
        [SerializeField] Animator m_Animator;
        [Tooltip("Renderers teintés par les valeurs qui ont « Tint ».")]
        [SerializeField] Renderer[] m_Tinted = Array.Empty<Renderer>();
        [SerializeField] Look[] m_Looks = Array.Empty<Look>();

        static readonly int k_BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int k_Color = Shader.PropertyToID("_Color");
        // Shader aquarelle (pack DA) : sa couleur vient des pigments ou d'une texture, il a sa propre teinte d'état.
        static readonly int k_StateTint = Shader.PropertyToID("_StateTint");
        static readonly int k_Emission = Shader.PropertyToID("_EmissionColor");
        MaterialPropertyBlock m_Block;

        public string Global => m_Global;
        public string Current { get; private set; }

        /// <summary>Passe à <paramref name="value"/> : d'abord ce que les autres valeurs avaient changé est défait.</summary>
        public void Apply(string value)
        {
            if (value == Current) return;
            Current = value;
            Look match = null;
            foreach (var look in m_Looks)
            {
                if (look == null) continue;
                if (look.Value == value)
                {
                    match = look;
                    continue;
                }
                SetAll(look.Show, false);
                SetAll(look.Hide, true);
                foreach (var r in look.RenderOff)
                    if (r != null) r.forceRenderingOff = false;
                if (m_Animator != null && !look.AnimatorTrigger && !string.IsNullOrEmpty(look.AnimatorParameter))
                    m_Animator.SetBool(look.AnimatorParameter, false);
            }
            if (match == null)
            {
                SetTint(null);
                return;
            }
            SetAll(match.Show, true);
            SetAll(match.Hide, false);
            foreach (var r in match.RenderOff)
                if (r != null) r.forceRenderingOff = true;
            if (m_Animator != null && !string.IsNullOrEmpty(match.AnimatorParameter))
            {
                if (match.AnimatorTrigger) m_Animator.SetTrigger(match.AnimatorParameter);
                else m_Animator.SetBool(match.AnimatorParameter, true);
            }
            SetTint(match.Tint ? match.TintColor : (Color?)null);
            match.Entered?.Invoke();
        }

        static void SetAll(GameObject[] objects, bool active)
        {
            foreach (var go in objects)
                if (go != null && go.activeSelf != active) go.SetActive(active);
        }

        void SetTint(Color? color)
        {
            m_Block ??= new MaterialPropertyBlock();
            foreach (var r in m_Tinted)
            {
                if (r == null) continue;
                if (color == null)
                {
                    r.SetPropertyBlock(null);
                    continue;
                }
                r.GetPropertyBlock(m_Block);
                m_Block.SetColor(k_BaseColor, color.Value);
                m_Block.SetColor(k_Color, color.Value);
                m_Block.SetColor(k_StateTint, color.Value);
                // matériau émissif : l'émission est teintée aussi, sinon un objet « assombri » resterait lumineux
                var mat = r.sharedMaterial;
                if (mat != null && mat.HasProperty(k_Emission) && mat.IsKeywordEnabled("_EMISSION"))
                    m_Block.SetColor(k_Emission, mat.GetColor(k_Emission) * color.Value);
                r.SetPropertyBlock(m_Block);
            }
        }

        internal void SetLooksForTest(Look[] looks) => m_Looks = looks;
    }
}
