using System;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Evaveo.MRKit.Poi
{
    /// <summary>
    /// The Kit's point of interaction (prefab <c>Kit/Poi/Prefabs/PF_PoiPoint</c>): a glowing dot facing the camera
    /// on a stem down to the ground, a halo, ripples on the ground and a tag above. Touched (poke) or aimed at (ray):
    /// raises <see cref="Activated"/>. The point's colour (dot, halo, ripples, stem) is the XP's (<see cref="SetColor"/>,
    /// called by <c>XpBootstrap</c> with the definition's primary colour); the tag's text and its colour are the
    /// content's (<see cref="SetLabel"/>, <see cref="SetLabelColor"/>).
    /// <para>
    /// The finger ignores an interactable without an <see cref="XRPokeFilter"/> (<c>requirePokeFilter</c>), so one is
    /// added if missing: poke along -Y (pressed from above), no angle check. Animations run in Play only.
    /// </para>
    /// </summary>
    public sealed class PoiPoint : MonoBehaviour, Evaveo.MRKit.Core.Modules.IPointerTarget, Evaveo.MRKit.Core.Modules.IThemeTint,
        Evaveo.MRKit.Core.Modules.ICornerTarget, Evaveo.MRKit.Core.Modules.IThemePalette
    {
        [Tooltip("Opacité du fond de l'étiquette et de la puce, teinté par le fond de l'XP (palette de la fiche).")]
        [SerializeField, Range(0f, 1f)] float m_TagBackgroundAlpha = 0.85f;
        [Header("Visuels")]
        [Tooltip("Dot + halo + hover chip, turned towards the camera.")]
        [SerializeField] Transform m_Billboard;
        [SerializeField] Transform m_Dot;
        [SerializeField] Renderer m_Halo;
        [Tooltip("Ripples on the ground (grow while fading out, staggered).")]
        [SerializeField] Renderer[] m_Rings = Array.Empty<Renderer>();
        [SerializeField] LineRenderer m_Stem;
        [Tooltip("Chip shown on hover (only when the point has no tag).")]
        [SerializeField] GameObject m_HoverChip;
        [SerializeField] TMP_Text m_HoverLabel;
        [Tooltip("Optional (2026-11-10): renderer showing an icon on the dot (texture set by SetIcon, not tinted). " +
                 "Empty = no icon, the point looks as before.")]
        [SerializeField] Renderer m_Icon;

        [Header("Étiquette")]
        [Tooltip("Tag above the point, turned towards the camera.")]
        [SerializeField] Transform m_Tag;
        [SerializeField] TMP_Text m_TagLabel;
        [Tooltip("Background of the tag: its width follows the text. A 9-sliced SpriteRenderer keeps the round ends " +
                 "(uniform scale = height); a plain quad is stretched along X.")]
        [SerializeField] Transform m_TagBackground;
        [Tooltip("Space on each side of the tag text, in the tag's units.")]
        [SerializeField] float m_TagPadding = 3f;

        [Header("Interaction")]
        [Tooltip("Empty = the first XRSimpleInteractable in the children.")]
        [SerializeField] XRSimpleInteractable m_Interactable;

        [Header("Animation")]
        [SerializeField] float m_RipplePeriod = 2.2f;
        [SerializeField] float m_RippleScale = 2.6f;
        [SerializeField] float m_HoverScale = 1.25f;
        [SerializeField] float m_HaloPulse = 0.25f;

        static readonly int k_BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int k_BaseMap = Shader.PropertyToID("_BaseMap");

        MaterialPropertyBlock m_Block;
        Vector3 m_DotScale, m_HaloScale, m_RingScale;
        bool m_Hover;
        float m_HoverAmount;
        bool m_HasColor;
        Color m_Color;
        Color m_RingColor;

        public event Action<PoiPoint> Activated;

        public XRSimpleInteractable Interactable => m_Interactable;

        /// <summary>Where a panel or a line hangs from: the dot.</summary>
        public Transform Anchor => m_Dot != null ? m_Dot : transform;

        /// <summary>
        /// <paramref name="authored"/> (an art colour, often HDR) in the hue of <paramref name="theme"/>: same brightness
        /// (largest component) and alpha as the authored one.
        /// </summary>
        public static Color Tint(Color authored, Color theme)
        {
            var brightness = Mathf.Max(authored.r, Mathf.Max(authored.g, authored.b));
            var themeMax = Mathf.Max(theme.r, Mathf.Max(theme.g, theme.b));
            var k = themeMax > 1e-5f ? brightness / themeMax : 0f;
            return new Color(theme.r * k, theme.g * k, theme.b * k, authored.a);
        }

        void Awake()
        {
            if (m_Dot != null) m_DotScale = m_Dot.localScale;
            if (m_Halo != null) m_HaloScale = m_Halo.transform.localScale;
            if (m_Rings.Length > 0 && m_Rings[0] != null) m_RingScale = m_Rings[0].transform.localScale;
            if (m_HoverChip != null) m_HoverChip.SetActive(false);
            if (m_Interactable == null)
                m_Interactable = GetComponentInChildren<XRSimpleInteractable>(true);
            if (m_Interactable == null)
            {
                Debug.LogWarning($"PoiPoint {name}: no XRSimpleInteractable in the children, the point cannot be opened", this);
                return;
            }
            if (m_Interactable.GetComponent<XRPokeFilter>() == null)
            {
                var filter = m_Interactable.gameObject.AddComponent<XRPokeFilter>();
                filter.pokeConfiguration.Value.pokeDirection = PokeAxis.NegativeY;
                filter.pokeConfiguration.Value.enablePokeAngleThreshold = false;
            }
        }

        void OnEnable()
        {
            Evaveo.MRKit.Core.Modules.MRThemePalette.Changed += OnPalette;
            if (Evaveo.MRKit.Core.Modules.MRThemePalette.Current is { } palette)
                SetPalette(palette);
            if (m_Interactable == null)
                return;
            m_Interactable.selectEntered.AddListener(OnSelect);
            m_Interactable.hoverEntered.AddListener(OnHoverIn);
            m_Interactable.hoverExited.AddListener(OnHoverOut);
        }

        void OnDisable()
        {
            Evaveo.MRKit.Core.Modules.MRThemePalette.Changed -= OnPalette;
            if (m_Interactable == null)
                return;
            m_Interactable.selectEntered.RemoveListener(OnSelect);
            m_Interactable.hoverEntered.RemoveListener(OnHoverIn);
            m_Interactable.hoverExited.RemoveListener(OnHoverOut);
            m_Hover = false;
        }

        void OnSelect(SelectEnterEventArgs _) => Activate();
        void OnHoverIn(HoverEnterEventArgs _) => m_Hover = true;
        void OnHoverOut(HoverExitEventArgs _) => m_Hover = false;

        /// <summary>As if touched: raises <see cref="Activated"/>.</summary>
        public void Activate()
        {
            Activated?.Invoke(this);
            m_Picked?.Invoke();
        }

        Action m_Picked;
        event Action Evaveo.MRKit.Core.Modules.ICornerTarget.Picked { add => m_Picked += value; remove => m_Picked -= value; }

        int m_PointerFrame = -10;

        /// <summary>Desktop pointer (mouse) over the point this frame: shows the hover state.</summary>
        public void PointerOver() => m_PointerFrame = Time.frameCount;

        void Evaveo.MRKit.Core.Modules.IPointerTarget.PointerOver(bool click)
        {
            PointerOver();
            if (click) Activate();
        }

        /// <summary>Text of the tag and of the hover chip. The tag's background follows the text's width.</summary>
        public void SetLabel(string text)
        {
            if (m_HoverLabel != null)
                m_HoverLabel.text = text;
            if (m_TagLabel == null)
                return;
            m_TagLabel.text = text;
            if (m_TagBackground == null)
                return;
            m_TagLabel.ForceMeshUpdate();
            var width = m_TagLabel.GetPreferredValues(text).x + m_TagPadding * 2f;
            if (m_TagBackground.TryGetComponent(out SpriteRenderer sprite) && sprite.drawMode != SpriteDrawMode.Simple)
            {
                // 9-sliced: the round ends keep their shape, only the middle stretches. The sprite's size is in its
                // own units; the transform's uniform scale is the tag's height. Never narrower than a circle.
                var height = Mathf.Max(1e-4f, m_TagBackground.localScale.y);
                sprite.size = new Vector2(Mathf.Max(width / height, sprite.size.y), sprite.size.y);
                return;
            }
            var scale = m_TagBackground.localScale;
            scale.x = width;
            m_TagBackground.localScale = scale;
        }

        /// <summary>
        /// Icon on the dot (points with an icon renderer only, e.g. a site's pictogram). Property block: the material is
        /// untouched, null shows the material's own texture.
        /// </summary>
        public void SetIcon(Texture icon)
        {
            if (m_Icon == null)
                return;
            var block = new MaterialPropertyBlock();
            m_Icon.GetPropertyBlock(block);
            if (icon != null)
                block.SetTexture(k_BaseMap, icon);
            else
                block.Clear();
            m_Icon.SetPropertyBlock(block);
        }

        /// <summary>Colour of the tag's text, chosen by the content: the palette no longer touches it.</summary>
        public void SetLabelColor(Color color)
        {
            m_LabelColorSet = true;
            if (m_TagLabel != null)
                m_TagLabel.color = color;
        }

        bool m_LabelColorSet;
        bool m_ColorSet;

        void OnPalette(Evaveo.MRKit.Core.Modules.ThemePalette? palette)
        {
            if (palette.HasValue) SetPalette(palette.Value);
        }

        /// <summary>
        /// The XP's palette (definition: primary, accent, background): dot, halo, ripples and stem in the primary (unless
        /// the content set a colour), tag and hover chip on the background, their text readable on it (unless the
        /// content set the label colour). Applied on enable from <see cref="Evaveo.MRKit.Core.Modules.MRThemePalette"/>,
        /// so points created by the content after start-up follow the theme too.
        /// </summary>
        public void SetPalette(Evaveo.MRKit.Core.Modules.ThemePalette palette)
        {
            if (!m_ColorSet) ApplyColor(palette.Primary);
            var background = new Color(palette.Background.r, palette.Background.g, palette.Background.b, m_TagBackgroundAlpha);
            if (m_TagBackground != null) PaintBackground(m_TagBackground.gameObject, background);
            if (m_HoverChip != null) PaintBackground(m_HoverChip, background);
            if (!m_LabelColorSet && m_TagLabel != null) m_TagLabel.color = palette.Text;
            if (m_HoverLabel != null) m_HoverLabel.color = palette.Text;
        }

        // Backgrounds of the tag / chip: sprites by their colour, meshes by a property block (materials untouched).
        // Text renderers are left out (their colour is the label's).
        void PaintBackground(GameObject root, Color color)
        {
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r.GetComponent<TMP_Text>() != null) continue;
                if (r is SpriteRenderer sprite)
                {
                    sprite.color = color;
                    continue;
                }
                if (r.sharedMaterial == null || !r.sharedMaterial.HasProperty(k_BaseColor)) continue;
                var block = new MaterialPropertyBlock();
                r.GetPropertyBlock(block);
                block.SetColor(k_BaseColor, color);
                r.SetPropertyBlock(block);
            }
        }

        /// <summary>The XP's colour on the dot, halo, ripples and stem (property blocks: materials untouched). Not the tag.</summary>
        public void SetColor(Color color)
        {
            m_ColorSet = true;
            ApplyColor(color);
        }

        void ApplyColor(Color color)
        {
            m_HasColor = true;
            m_Color = color;
            m_Block ??= new MaterialPropertyBlock();
            Paint(m_Dot != null ? m_Dot.GetComponent<Renderer>() : null);
            Paint(m_Halo);
            if (m_Rings.Length > 0 && m_Rings[0] != null)
                m_RingColor = Tint(m_Rings[0].sharedMaterial.GetColor(k_BaseColor), color);
            Paint(m_Stem);
        }

        void Paint(Renderer r)
        {
            if (r == null || r.sharedMaterial == null || !r.sharedMaterial.HasProperty(k_BaseColor))
                return;
            m_Block.Clear();
            m_Block.SetColor(k_BaseColor, Tint(r.sharedMaterial.GetColor(k_BaseColor), m_Color));
            r.SetPropertyBlock(m_Block);
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam != null)
            {
                Face(m_Billboard, cam);
                Face(m_Tag, cam);
            }
            if (!Application.isPlaying)
                return;

            var hover = m_Hover || m_PointerFrame >= Time.frameCount - 1;
            m_HoverAmount = Mathf.MoveTowards(m_HoverAmount, hover ? 1f : 0f, Time.deltaTime * 6f);
            if (m_HoverChip != null)
                m_HoverChip.SetActive(m_HoverAmount > 0.05f && m_Tag == null);
            var k = Mathf.Lerp(1f, m_HoverScale, m_HoverAmount);
            if (m_Dot != null)
                m_Dot.localScale = m_DotScale * k;
            if (m_Halo != null)
                m_Halo.transform.localScale = m_HaloScale * k * (1f + m_HaloPulse * Mathf.Sin(Time.time * 2f * Mathf.PI / m_RipplePeriod));

            // Ripples: each ring leaves the centre and fades out, a fraction of a period after the previous one.
            m_Block ??= new MaterialPropertyBlock();
            for (var i = 0; i < m_Rings.Length; i++)
            {
                var r = m_Rings[i];
                if (r == null)
                    continue;
                var phase = Mathf.Repeat(Time.time / m_RipplePeriod + i / (float)m_Rings.Length, 1f);
                r.transform.localScale = m_RingScale * Mathf.Lerp(0.4f, m_RippleScale, phase);
                var c = m_HasColor ? m_RingColor : r.sharedMaterial.GetColor(k_BaseColor);
                var a = (1f - phase) * (1f - phase) * Mathf.Lerp(1f, 1.8f, m_HoverAmount);
                m_Block.Clear();
                m_Block.SetColor(k_BaseColor, new Color(c.r * a, c.g * a, c.b * a, c.a));   // Additive material: the colour is the fade.
                r.SetPropertyBlock(m_Block);
            }
        }

        // Turned towards the camera around the vertical axis only, so the text stays upright.
        static void Face(Transform t, Camera cam)
        {
            if (t == null)
                return;
            var away = t.position - cam.transform.position;
            away.y = 0f;
            if (away.sqrMagnitude > 1e-8f)
                t.rotation = Quaternion.LookRotation(away, Vector3.up);
        }
    }
}
