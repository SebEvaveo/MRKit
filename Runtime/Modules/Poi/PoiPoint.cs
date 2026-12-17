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
        [Tooltip("Zone de touche / visée : capsule du sol au haut de l'étiquette, de ce rayon (unités du prefab ; le point " +
                 "fait ~9 de large). 0 = seulement le collider du point.")]
        [SerializeField, Min(0f)] float m_HitRadius = 10f;

        [Header("Orientation")]
        [Tooltip("Point et étiquette tournés vers le visiteur (billboard). Décoché : ils gardent l'orientation du prefab, " +
                 "qui suit celle du plateau.")]
        [SerializeField] bool m_FaceCamera = true;

        [Header("Animation")]
        [SerializeField] float m_RipplePeriod = 2.2f;
        [SerializeField] float m_RippleScale = 2.6f;
        [SerializeField] float m_HoverScale = 1.25f;
        [SerializeField] float m_HaloPulse = 0.25f;

        [Header("Game feel")]
        [Tooltip("Hauteur du point au repos (non visé), en fraction de sa hauteur pleine : tige, point et étiquette " +
                 "descendent, leur taille ne change pas. Visé ou sélectionné : hauteur pleine.")]
        [SerializeField, Range(0.1f, 1f)] float m_IdleHeight = 0.45f;
        [Tooltip("Vitesse de montée / descente (plus haut = plus vif).")]
        [SerializeField, Min(0.5f)] float m_RiseSharpness = 10f;
        [Tooltip("Rebond du point à la montée (0 = aucun).")]
        [SerializeField, Range(0f, 0.5f)] float m_RiseOvershoot = 0.18f;
        [Tooltip("Grossissement bref du point quand il est choisi.")]
        [SerializeField, Range(0f, 1f)] float m_SelectPop = 0.45f;
        [Tooltip("Durée du grossissement à la sélection, en secondes.")]
        [SerializeField, Min(0.05f)] float m_SelectPopTime = 0.35f;

        [Header("Attention (attirer l'œil)")]
        [Tooltip("Battement du point quand il demande l'attention (fraction de sa taille).")]
        [SerializeField, Range(0f, 1f)] float m_AttentionPulse = 0.3f;
        [Tooltip("Période du battement, en secondes.")]
        [SerializeField, Min(0.2f)] float m_AttentionPeriod = 1.1f;
        [Tooltip("Ondes au sol plus rapides (facteur de vitesse) et plus vives (facteur d'éclat) quand il demande l'attention.")]
        [SerializeField, Min(1f)] float m_AttentionRippleSpeed = 1.8f;
        [SerializeField, Min(1f)] float m_AttentionRippleGlow = 2.2f;
        [Tooltip("Vitesse d'entrée / sortie de l'effet.")]
        [SerializeField, Min(0.5f)] float m_AttentionFade = 4f;

        static readonly int k_BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int k_BaseMap = Shader.PropertyToID("_BaseMap");

        MaterialPropertyBlock m_Block;
        Vector3 m_BillboardPos, m_TagPos, m_StemTop;
        float m_Height = -1f, m_HeightSpeed, m_PopTime = -10f;
        bool m_Selected;
        float m_MinDot;   // hauteur minimale du point au repos, unités du prefab (0 = celle du prefab)
        Camera m_Camera;
        CapsuleCollider m_Hit;
        BoxCollider m_Footprint;
        Vector3 m_BillboardRoot;
        float m_DotK = 1f;
        Vector3 m_DotScale, m_HaloScale, m_RingScale;
        bool m_Hover;
        float m_HoverAmount;
        bool m_Attention;
        float m_AttentionAmount;
        float m_RipplePhase;
        bool m_HasColor;
        Color m_Color;
        Color m_RingColor;

        public event Action<PoiPoint> Activated;

        /// <summary>
        /// Le point demande l'attention (à voir, désigné par un guide) : il se lève, bat et ses ondes s'accélèrent.
        /// </summary>
        public bool Attention
        {
            get => m_Attention;
            set => m_Attention = value;
        }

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
            if (m_Billboard != null) m_BillboardPos = m_Billboard.localPosition;
            // Étiquette : position dans le repère de la racine du point (m_Tag peut être un enfant, ex. « Face »).
            if (m_Tag != null) m_TagPos = transform.InverseTransformPoint(m_Tag.position);
            if (m_Billboard != null) m_BillboardRoot = transform.InverseTransformPoint(m_Billboard.position);
            if (m_Stem != null && m_Stem.positionCount > 1) m_StemTop = m_Stem.GetPosition(m_Stem.positionCount - 1);
            if (m_HoverChip != null) m_HoverChip.SetActive(false);
            if (m_Interactable == null)
                m_Interactable = GetComponentInChildren<XRSimpleInteractable>(true);
            if (m_Interactable == null)
            {
                Debug.LogWarning($"PoiPoint {name}: no XRSimpleInteractable in the children, the point cannot be opened", this);
                return;
            }
            AddHitZone();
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

        // Capsule sur toute la hauteur, ajoutée aux colliders de l'interactable (désactivé le temps de l'ajout : XRI lit
        // sa liste à l'enregistrement). Un composant de collision, pas de géométrie visible.
        void AddHitZone()
        {
            if (m_HitRadius <= 0f) return;
            m_Hit = gameObject.AddComponent<CapsuleCollider>();
            m_Hit.direction = 1;
            m_Hit.isTrigger = false;
            UpdateHitZone(1f);
            var was = m_Interactable.enabled;
            m_Interactable.enabled = false;
            if (!m_Interactable.colliders.Contains(m_Hit)) m_Interactable.colliders.Add(m_Hit);
            m_Interactable.enabled = was;
        }

        // Rallonge de la tige : le point et l'étiquette montent d'autant, le pied (ondes) reste au sol.
        float Raise => Mathf.Max(0f, m_MinDot - m_BillboardRoot.y * m_IdleHeight);

        /// <summary>
        /// Hauteur minimale du point au repos au-dessus de son pied, en mètres monde : la tige s'allonge pour qu'il dépasse
        /// d'un modèle. 0 ou moins que sa hauteur normale = rien ne change. À appeler une fois l'échelle du point posée.
        /// </summary>
        public void SetMinDotHeight(float meters)
        {
            m_MinDot = Mathf.Max(0f, meters) / Mathf.Max(1e-6f, Mathf.Abs(transform.lossyScale.y));
            UpdateHitZone(1f);
        }

        /// <summary>
        /// Rend aussi touchable ce que le point désigne (un monument) : boîte de collision aux limites monde données,
        /// ajoutée à l'interactable. Un composant de collision, pas de géométrie visible. Taille nulle = retirée.
        /// </summary>
        public void SetFootprint(Bounds world)
        {
            if (m_Interactable == null) return;
            if (world.size.sqrMagnitude < 1e-10f)
            {
                if (m_Footprint != null) m_Footprint.enabled = false;
                return;
            }
            if (m_Footprint == null)
            {
                var go = new GameObject("Footprint");
                go.layer = gameObject.layer;
                go.transform.SetParent(transform, false);
                m_Footprint = go.AddComponent<BoxCollider>();
                var was = m_Interactable.enabled;
                m_Interactable.enabled = false;
                if (!m_Interactable.colliders.Contains(m_Footprint)) m_Interactable.colliders.Add(m_Footprint);
                m_Interactable.enabled = was;
            }
            m_Footprint.enabled = true;
            var t = m_Footprint.transform;
            t.SetPositionAndRotation(world.center, Quaternion.identity);
            var ls = t.lossyScale;
            m_Footprint.center = Vector3.zero;
            m_Footprint.size = new Vector3(world.size.x / Mathf.Max(1e-6f, Mathf.Abs(ls.x)),
                world.size.y / Mathf.Max(1e-6f, Mathf.Abs(ls.y)), world.size.z / Mathf.Max(1e-6f, Mathf.Abs(ls.z)));
        }

        void UpdateHitZone(float height)
        {
            if (m_Hit == null) return;
            var top = Mathf.Max(m_TagPos.y, m_BillboardRoot.y) * height + Raise + m_HitRadius;
            m_Hit.radius = m_HitRadius;
            m_Hit.height = Mathf.Max(top, m_HitRadius * 2f);
            m_Hit.center = new Vector3(0f, m_Hit.height * 0.5f, 0f);
        }

        /// <summary>Haut de l'étiquette à hauteur pleine (point visé ou choisi), dans le monde : où poser un panneau au-dessus.</summary>
        public Vector3 FullTop
        {
            get
            {
                var tagY = m_BillboardRoot.y + Raise + (m_TagPos.y - m_BillboardRoot.y) * m_HoverScale;
                var half = m_TagBackground != null ? Mathf.Abs(m_TagBackground.localScale.y * (m_Tag != null ? m_Tag.localScale.y : 1f)) * 0.5f : 0f;
                return transform.TransformPoint(new Vector3(0f, tagY + half, 0f));
            }
        }

        void OnSelect(SelectEnterEventArgs _) => Activate();
        void OnHoverIn(HoverEnterEventArgs _) => m_Hover = true;
        void OnHoverOut(HoverExitEventArgs _) => m_Hover = false;

        /// <summary>Point choisi (cartel ouvert) : il reste à sa hauteur pleine, mis en avant.</summary>
        public bool Selected
        {
            get => m_Selected;
            set
            {
                if (value && !m_Selected) m_PopTime = Time.time;
                m_Selected = value;
            }
        }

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
                // Sprite : sa couleur ET _BaseColor (le fond du prefab est en URP Unlit, qui ignore la couleur des
                // sommets : sans le bloc, l'étiquette restait blanche en casque).
                if (r is SpriteRenderer sprite)
                    sprite.color = color;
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
            var cam = ResolveCamera();
            if (cam != null && m_FaceCamera)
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
            m_AttentionAmount = Mathf.MoveTowards(m_AttentionAmount, m_Attention ? 1f : 0f, Time.deltaTime * m_AttentionFade);
            var k = Mathf.Lerp(1f, m_HoverScale, Mathf.Max(m_HoverAmount, m_Selected ? 1f : 0f));
            // Battement : montée rapide, retombée lente (un « cœur » plutôt qu'une sinusoïde).
            var beat = Mathf.Repeat(Time.time / m_AttentionPeriod, 1f);
            k *= 1f + m_AttentionAmount * m_AttentionPulse * Mathf.Pow(Mathf.Sin(beat * Mathf.PI), 6f);
            var popT = (Time.time - m_PopTime) / m_SelectPopTime;
            if (popT >= 0f && popT < 1f)
                k *= 1f + m_SelectPop * Mathf.Sin(popT * Mathf.PI) * (1f - popT);
            m_DotK = k;
            Rise(hover || m_Selected || m_AttentionAmount > 0.5f);
            if (m_Dot != null)
                m_Dot.localScale = m_DotScale * k;
            if (m_Halo != null)
                m_Halo.transform.localScale = m_HaloScale * k * (1f + m_HaloPulse * Mathf.Sin(Time.time * 2f * Mathf.PI / m_RipplePeriod));

            // Ripples: each ring leaves the centre and fades out, a fraction of a period after the previous one.
            m_Block ??= new MaterialPropertyBlock();
            m_RipplePhase += Time.deltaTime / m_RipplePeriod * Mathf.Lerp(1f, m_AttentionRippleSpeed, m_AttentionAmount);
            for (var i = 0; i < m_Rings.Length; i++)
            {
                var r = m_Rings[i];
                if (r == null)
                    continue;
                var phase = Mathf.Repeat(m_RipplePhase + i / (float)m_Rings.Length, 1f);
                r.transform.localScale = m_RingScale * Mathf.Lerp(0.4f, m_RippleScale, phase);
                var c = m_HasColor ? m_RingColor : r.sharedMaterial.GetColor(k_BaseColor);
                var a = (1f - phase) * (1f - phase) * Mathf.Lerp(1f, 1.8f, m_HoverAmount) * Mathf.Lerp(1f, m_AttentionRippleGlow, m_AttentionAmount);
                m_Block.Clear();
                m_Block.SetColor(k_BaseColor, new Color(c.r * a, c.g * a, c.b * a, c.a));   // Additive material: the colour is the fade.
                r.SetPropertyBlock(m_Block);
            }
        }

        // Hauteur : ressort amorti vers la hauteur pleine (visé / choisi) ou de repos ; tige, point et étiquette suivent.
        void Rise(bool up)
        {
            var goal = up ? 1f : m_IdleHeight;
            if (m_Height < 0f) m_Height = goal;
            var w = m_RiseSharpness;
            var damping = Mathf.Lerp(2f, 1.1f, m_RiseOvershoot * 2f);   // 2 = sans rebond
            var dt = Mathf.Min(Time.deltaTime, 0.05f);
            m_HeightSpeed += (w * w * (goal - m_Height) - damping * w * m_HeightSpeed) * dt;
            m_Height += m_HeightSpeed * dt;
            if (m_Billboard != null) m_Billboard.localPosition = new Vector3(m_BillboardPos.x, m_BillboardPos.y * m_Height + Raise, m_BillboardPos.z);
            // L'étiquette reste au-dessus du point quand il grossit : son écart au point suit la taille du point.
            if (m_Tag != null)
                m_Tag.position = transform.TransformPoint(new Vector3(m_TagPos.x,
                    m_BillboardRoot.y * m_Height + Raise + (m_TagPos.y - m_BillboardRoot.y) * m_DotK, m_TagPos.z));
            if (m_Stem != null && m_Stem.positionCount > 1)
                m_Stem.SetPosition(m_Stem.positionCount - 1, new Vector3(m_StemTop.x, m_StemTop.y * m_Height + Raise, m_StemTop.z));
        }

        // La caméra du casque vient du XROrigin : le rig MR ne marque aucune caméra MainCamera (Camera.main nul en casque).
        Camera ResolveCamera()
        {
            if (m_Camera != null && m_Camera.isActiveAndEnabled) return m_Camera;
            var origin = FindAnyObjectByType<Unity.XR.CoreUtils.XROrigin>();
            m_Camera = origin != null && origin.Camera != null ? origin.Camera : Camera.main;
            return m_Camera;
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
