using System.Collections.Generic;
using Evaveo.MRKit.Poi;
using UnityEngine;
using UnityEngine.Rendering;

namespace Evaveo.MRKit.Diorama
{
    /// <summary>
    /// Root of the site board prefab. Holds the 9 poles in order (the index is what goes on the wire,
    /// so every headset must have the same prefab) and zooms the site on the selected one.
    /// <para>
    /// The zoom scales and slides <see cref="m_Site"/> inside the board, never the board itself: the board
    /// stays on the colocalised table pose, so a zoomed site is the same on every headset.
    /// </para>
    /// <para>
    /// Zoomed in, the site is cut at the board's footprint by the <c>GodMode/ExperisSiteClip</c> shader: walls
    /// and ground are sliced at the edge rather than whole meshes popping out. The site's materials are copied
    /// onto that shader at start (runtime copies, the assets themselves are never touched).
    /// </para>
    /// </summary>
    public sealed class SiteBoard : MonoBehaviour
    {
        [Tooltip("The part that zooms (every building and pole). Must be a child of this object.")]
        [SerializeField]
        Transform m_Site;

        [Tooltip("The 9 poles, in the order of the panel buttons. Identical on every headset.")]
        [SerializeField]
        SiteZone[] m_Poles = new SiteZone[0];

        [Tooltip("Points shown one after the other, in the order above: at start only the first one; then only the " +
                 "last opened pole, the one before (to go back) and the next. Off: every point is shown.")]
        [SerializeField]
        bool m_Sequence = true;

        [Tooltip("While a pole is open, every point (and its label) is hidden, the 360 one included: they would stand " +
                 "in front of the zone's panel. They come back on the overview.")]
        [SerializeField]
        bool m_HidePointsWhenOpen = true;

        [Tooltip("Point that opens the 360 video (a PF_Experis_PolePoint, outside the pole sequence: always shown).")]
        [SerializeField]
        Evaveo.MRKit.Poi.PoiPoint m_Video360Point;

        [Tooltip("Dotted path from each pole's point to the next (Kit PoiPath, child of the Site), drawn between the " +
                 "points that are shown. Empty: no path.")]
        [SerializeField]
        Evaveo.MRKit.Poi.PoiPath m_Path;

        [Tooltip("Presenter's button bar on the board's edge (Kit PF_MRTabBar, child of this object, not of the Site: it " +
                 "must not slide with the zoom). Empty: the floating control panel is used instead.")]
        [SerializeField]
        Evaveo.MRKit.UI.MRTabBar m_PresenterBar;

        [Tooltip("The open step's button bar on the board's edge (Kit PF_MRTabBar, child of this object). Empty: the step " +
                 "panel keeps its buttons.")]
        [SerializeField]
        Evaveo.MRKit.UI.MRTabBar m_StepBar;

        public Evaveo.MRKit.UI.MRTabBar PresenterBar => m_PresenterBar;

        public Evaveo.MRKit.UI.MRTabBar StepBar => m_StepBar;

        /// <summary>How the site is erased around the zoomed zone.</summary>
        public enum ZoomCut
        {
            /// <summary>No zoom at all: the site never moves and keeps its authored materials.</summary>
            Off = 0,
            /// <summary>Every opaque material of the site is copied onto the clip shader, which cuts and fades per
            /// pixel. Costs the authored look (the clip shader is a simple lit: no normal map, no specular).</summary>
            Materials = 1,
            /// <summary>A fullscreen pass (ExperisZoneFadeFeature on the URP renderer) erases the site from the
            /// framebuffer after it is drawn. Keeps every authored material, costs the camera depth texture.</summary>
            ScreenFade = 2,
        }

        [Tooltip("Zoom on the selected pole, and how the rest of the site is erased around it. Off: the site never " +
                 "moves and its materials are left as authored.")]
        [SerializeField]
        ZoomCut m_Zoom = ZoomCut.Materials;

        [Tooltip("Height of the site's ground above the board, in metres at scale 1 (top of the ground slab). The zoom " +
                 "scales the site around its pivot, below the ground: without this the ground rose with the scale, " +
                 "lifting the zoomed site off the table. It now stays at this height whatever the zoom.")]
        [SerializeField, Min(0f)]
        float m_ZoomGroundHeight = 0.036f;

        [Tooltip("How fast the zoom glides in and out (higher = faster).")]
        [SerializeField, Range(0.5f, 20f)]
        float m_ZoomSharpness = 4f;

        [Tooltip("Half width X and half depth Z of the board (metres, board space): the zoomed zone is scaled to fit in " +
                 "it, and a pole without a usable zone box is cut at this rectangle. Zero: no cut.")]
        [SerializeField]
        Vector2 m_ZoomClipHalfSize = new(0.55f, 0.37f);

        [Tooltip("Zoom on a pole = its BoxCollider (the zone box): the box is centred on the board and scaled to fill " +
                 "this share of it, and the cut follows the box. 1 = edge to edge.")]
        [SerializeField, Range(0.3f, 1f)]
        float m_ZoomFill = 0.9f;

        [Tooltip("Every zone at the same zoom: the geometric mean of the scales that would make each one fill the board. Off: each " +
                 "zone fills the board, so a small zone came out far more zoomed than a big one.")]
        [SerializeField]
        bool m_ZoomSameScale = false;

        float m_SameScale = -1f;   // Measured on first use (zone sizes in site space do not change).

        [Tooltip("Margin kept around the zone box before the cut, as a share of the box (0.1 = 10 % around it).")]
        [SerializeField, Range(0f, 1f)]
        float m_ZoomZoneMargin = 0.1f;

        [Tooltip("Screen fade mode only: the slab of the board the fade applies to, in metres (x: how far below the " +
                 "board it starts, y: the margin kept above the zoomed site). The top of the slab follows the site " +
                 "as it grows, so the fade always covers it whole; anything higher — a panel put up by the user, " +
                 "a head — is never erased.")]
        [SerializeField]
        Vector2 m_ZoomClipHeight = new(-0.05f, 0.1f);

        [Tooltip("Where the site starts fading out, as a share of the half size above (0 = from the focused zone itself, " +
                 "1 = no fade, a clean cut at the board's edge). The further from the zone, the more transparent.")]
        [SerializeField, Range(0f, 1f)]
        float m_ZoomFadeStart = 0.5f;

        [Tooltip("The warehouse walls. While the roof is off they are cut at the share of their height below, so a seated " +
                 "viewer sees into the zone over them (Materials mode only: the clip shader does the cut).")]
        [SerializeField]
        Renderer[] m_Walls = new Renderer[0];

        [Tooltip("Interior of each zone (GRP_Interieur/Interieur/Z1..Z9), in pole order. Zoomed on a pole, only its own " +
                 "interior is drawn: the others are cut or faded at the board's edge anyway, and cost up to ~1 M triangles. " +
                 "Back to the overview, all of them. Empty: nothing changes.")]
        [SerializeField]
        GameObject[] m_ZoneInteriors = new GameObject[0];

        [Tooltip("Share of the walls' height kept while the roof is off (1 = whole walls).")]
        [SerializeField, Range(0.1f, 1f)]
        float m_WallCut = 0.5f;

        [Tooltip("Materials mode only: the least light every face of the site gets. The scene's sky ambient exists in the " +
                 "Editor only (no lighting data in the build): without this, faces out of the sun are black in the build.")]
        [SerializeField, ColorUsage(false)]
        Color m_ClipAmbient = new(0.55f, 0.57f, 0.6f);

        [Tooltip("Materials mode only: exposure of the site, in EV (stops), before the tone curve. The art scene's +0.8 EV " +
                 "(VP_EXP_ArtLook) washed the board out on the Quest, 0 was still too bright there (2026-11-06).")]
        [SerializeField, Range(-3f, 3f)]
        float m_ExposureEV = -1f;

        [Tooltip("Materials mode only: ACES tone curve on the site (highlights roll off instead of burning to white). Off: " +
                 "raw lighting, clipped at 1.")]
        [SerializeField]
        bool m_Tonemap = true;

        [Tooltip("Materials mode only: shader that does the cut (GodMode/ExperisSiteClip). The site's materials are " +
                 "copied onto it at start, colour and texture kept; transparent materials and labels keep theirs.")]
        [SerializeField]
        Shader m_ClipShader;

        [Tooltip("Materials mode only: shader that cuts the site's transparent URP Lit / Unlit materials (zone fills and " +
                 "borders, road lines, wire mesh), GodMode/ExperisSiteClipTransparent. Empty: they are hidden whole once " +
                 "they overhang the board, as before (a zoomed zone lost its own floor marking).")]
        [SerializeField]
        Shader m_ClipTransparentShader;

        [Tooltip("Switches off the realtime shadows of the site's lights at start (the sun). The clip shader neither casts " +
                 "nor reads them: the shadow map was culled and drawn every frame for nothing. The bake keeps them (it reads " +
                 "the light in the Editor).")]
        [SerializeField]
        bool m_NoRealtimeShadows = true;

        [Tooltip("LOD bias while the board is shown (QualitySettings.lodBias, put back after). On a table everything is " +
                 "small on screen, so with the Android quality's 0.7 the LODs (trees, racks, vehicles) dropped to their " +
                 "coarse levels and impostors at arm's length. Higher = finer LODs kept further, more triangles.")]
        [SerializeField, Range(0.5f, 8f)]
        float m_LodBias = 3f;

        float m_PreviousLodBias = -1f;

        [Tooltip("Coloured ground of each zone (SM_<n>_<Nom>_BG), in pole order. Zoomed on a pole, the zoom frames this " +
                 "shape and the site is cut along it (plus the margin and fade below) instead of the board rectangle: the " +
                 "other zones go. Empty slot: the pole's zone box and the board rectangle, as before.")]
        [SerializeField]
        Renderer[] m_ZoneShapes = new Renderer[0];

        [Tooltip("Kept whole around the zone's shape, in metres of the site at scale 1 (the board before the zoom).")]
        [SerializeField, Min(0f)]
        float m_ZoneShapeMargin = 0.012f;

        [Tooltip("Width of the mask's edge band beyond the margin, in metres of the site at scale 1. The cut is clean " +
                 "(no dither) and sits halfway across it; 0 = right at the margin.")]
        [SerializeField, Min(0f)]
        float m_ZoneShapeFade = 0.0015f;

        [Tooltip("Resolution of the zone mask, texels on its longer side.")]
        [SerializeField, Range(64, 1024)]
        int m_ZoneMaskSize = 256;

        [Tooltip("Hidden/GodMode/ExperisZoneMask: draws the zone's shape into the mask. Empty: no shape cut.")]
        [SerializeField]
        Shader m_ZoneMaskShader;

        [Tooltip("The site's transparent pieces (zone fills and borders, numbers, labels, points, road lines) are moved this " +
                 "far down the render queue, under the Kit's panels (Transparent, 3000): at 3000-3010 they were drawn after " +
                 "the panels and showed through their background. 0: queues left as authored.")]
        [SerializeField, Range(0, 100)]
        int m_UnderPanelsShift = 30;

        [Tooltip("At start, every LODGroup of the site fades from one level to the next (dithered cross-fade, animated) " +
                 "instead of popping. Needs LOD Cross Fade on the URP asset; the clip shaders handle LOD_FADE_CROSSFADE. " +
                 "Both levels are drawn during a transition.")]
        [SerializeField]
        bool m_LodCrossFade = true;

        static readonly int k_ZoneMask = Shader.PropertyToID("_ExperisZoneMask");
        static readonly int k_ZoneWorldToMask = Shader.PropertyToID("_ExperisZoneWorldToMask");
        static readonly int k_ZoneMaskOn = Shader.PropertyToID("_ExperisZoneMaskOn");
        static readonly int k_ZoneMaskMatrix = Shader.PropertyToID("_ExperisZoneMaskMatrix");
        static readonly int k_ZoneMaskValue = Shader.PropertyToID("_ExperisZoneMaskValue");
        static readonly int k_WorldToBoard = Shader.PropertyToID("_ExperisClipWorldToBoard");
        static readonly int k_HalfSize = Shader.PropertyToID("_ExperisClipHalfSize");
        static readonly int k_Fade = Shader.PropertyToID("_ExperisClipFade");
        static readonly int k_WallTop = Shader.PropertyToID("_ExperisWallTop");
        static readonly int k_ClipAmbient = Shader.PropertyToID("_ExperisClipAmbient");
        static readonly int k_ClipTone = Shader.PropertyToID("_ExperisClipTone");
        static readonly int k_WallCut = Shader.PropertyToID("_WallCut");
        static readonly int k_Cull = Shader.PropertyToID("_Cull");
        static readonly int k_Unlit = Shader.PropertyToID("_Unlit");
        static readonly int k_Cutoff = Shader.PropertyToID("_Cutoff");
        static readonly int k_AlphaClip = Shader.PropertyToID("_AlphaClip");
        const string k_AlphaTestKeyword = "_EXPERIS_ALPHATEST";
        const string k_CutKeyword = "_EXPERIS_CUT";
        static readonly int k_BaseMap = Shader.PropertyToID("_BaseMap");
        static readonly int k_BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int k_MainTex = Shader.PropertyToID("_MainTex");
        static readonly int k_Color = Shader.PropertyToID("_Color");
        static readonly int k_EvaboxParams = Shader.PropertyToID("_EvaboxParams");
        static readonly int k_EvaboxParamCount = Shader.PropertyToID("_EvaboxParamCount");
        static readonly int[] k_AlbedoArrays =
        {
            Shader.PropertyToID("_AlbedoArray0"), Shader.PropertyToID("_AlbedoArray1"),
            Shader.PropertyToID("_AlbedoArray2"), Shader.PropertyToID("_AlbedoArray3"),
        };
        const string k_LitTintShader = "Evabox/Lit Tint";
        const string k_TintKeyword = "_EXPERIS_TINT";
        static readonly int k_TintColor = Shader.PropertyToID("_TintColor");
        static readonly int k_TintStrength = Shader.PropertyToID("_TintStrength");
        static readonly int k_TintPremultiplied = Shader.PropertyToID("_TintMaskPremultiplied");
        static readonly int k_MetallicGlossMap = Shader.PropertyToID("_MetallicGlossMap");
        const string k_LitArrayShader = "Evabox/Lit Array";
        const string k_LitArrayKeyword = "_EXPERIS_LIT_ARRAY";
        const string k_AlbedoArrayKeyword = "_EVABOX_ALBEDO_ARRAY";

        Vector3 m_TargetPosition;
        float m_TargetScale = 1f;
        Vector2 m_ZoneHalf;   // Zoomed zone's half size in site space (scale 1); zero = the fixed board rectangle.
        PoiSequence m_Sequencer;   // Last opened pole, from the views every headset receives.

        // What the shader cannot cut (labels, transparent materials): shown or hidden whole, by their centre.
        readonly List<Renderer> m_Uncut = new();
        readonly List<Sphere> m_UncutSpheres = new();
        readonly List<TMPro.TMP_SubMesh> m_SubMeshes = new();

        // Top of the site in board space at scale 1, measured once: the fade slab follows it as the site grows.
        float m_SiteTop = 1f;

        // Where the walls are cut, in site space (metres before the zoom scale), measured once; 0: no wall to cut.
        float m_WallCutHeight;
        bool m_RoofOff;

        // The clip copies, with the face culling of their source and whether they are walls. The cut (and its discard,
        // which costs the GPU's early depth test) is only switched on while something is cut: see ApplyCut.
        readonly List<(Material material, float cull, bool wall)> m_ClipCopies = new();
        int m_CutState = -1;

        // Zoomed, a renderer wholly inside the kept part of the board (short of the fade band) needs no cut: it is put on
        // twins of its copies without the cut keyword, so the zoomed zone -- most of what is on screen -- keeps the GPU's
        // early depth test (at the Quest, 27-47 fps zoomed with every copy cut, GPU 90-95 %, 2026-11-06). Walls and the
        // roof keep their copies (the walls are cut while the roof is off; the roof reveal swaps its own materials).
        readonly List<InnerSwap> m_InnerSwaps = new();
        readonly Dictionary<Material, Material> m_PlainTwins = new();

        // The roof reveal swaps the roof's materials while it plays (fade copies made at its start, without the cut
        // keyword) and switches its renderers on and off: while it plays and a few frames after, the board puts the cut
        // back on what the roof wears and sorts the uncut renderers again. Without it the roof overhung the table
        // whole while zoomed (v0.0.133, 2026-11-06).
        readonly List<Evaveo.MRKit.Content.HologramLift> m_RoofReveals = new();
        readonly Dictionary<Renderer, Evaveo.MRKit.Content.HologramLift> m_RoofOf = new();   // Roof pieces: shown only as their reveal says.
        readonly List<Material> m_RoofMaterials = new();
        int m_RoofSettle;
        const int k_RoofSettleFrames = 3;

        sealed class InnerSwap
        {
            public Renderer Renderer;
            public Material[] Cut;
            public Material[] Plain;
            public bool UsingPlain;
            public Sphere Sphere;
        }

        // A renderer's bounding sphere in the site's own space, measured once (Awake): the site's renderers do not move
        // in it, only the site moves. The passes below used to read Renderer.bounds and convert it for each of ~2 800
        // renderers, three times every 6 frames of a zoom glide: 4.9 ms per pass in the Editor, several times that on
        // the Quest, the frame drops seen at each zone change (v0.0.149, 2026-11-10). Live: what moves on its own or has
        // no mesh (labels, lines) is still read live.
        struct Sphere
        {
            public Vector3 Centre;
            public float Radius;
            public bool Live;
        }

        // Zoomed, what stands wholly off the board is not drawn at all. The screen pass can only erase a pixel after
        // the fact: an object off the board but in front of the zone left a hole where the zone behind it should be.
        Renderer[] m_AllRenderers = new Renderer[0];
        Sphere[] m_AllSpheres = new Sphere[0];
        readonly HashSet<Renderer> m_OffBoard = new();

        // The off-board and inner-twin passes run once the site has settled, not during the glide (the shader cuts
        // everything meanwhile): at its start the board only puts back what they changed.
        bool m_PassesDone;
        int m_GlidePassFrame = -1000;

        [Tooltip("During a zoom glide, the off-board and inner-twin passes run every this many frames (once the site has " +
                 "settled, once more at once).")]
        [SerializeField, Range(1, 12)]
        int m_GlidePassEvery = 3;
        Matrix4x4 m_SiteToBoard;
        float m_SiteToBoardScale = 1f;

        // Zones not zoomed on: their renderers are held off (forceRenderingOff), the zone itself stays active. Switching
        // a zone with SetActive re-enabled every component under it in one frame (zone 3: 13 000 objects, 379 LODGroups).
        List<Renderer>[] m_ZoneRenderers = new List<Renderer>[0];
        readonly HashSet<Renderer> m_ZoneHidden = new();
        int m_ShownZone = -2;

        [Tooltip("Writes the time taken by a view change and by the zoom's passes to the log ([GMPERF] Experis …, " +
                 "adb logcat -s Unity), when it goes over 1 ms.")]
        [SerializeField]
        bool m_PerfLog = true;

        readonly System.Diagnostics.Stopwatch m_Watch = new();

        // The zoomed zone's mask (see BuildZoneMask), in the site's own space (x, z): its rectangle, the pole it was drawn
        // for, and a copy read back for the CPU passes (null until it arrives, a frame or two later).
        RenderTexture m_ZoneMask;
        Material m_ZoneMaskMaterial;
        int m_MaskPole = -1;
        bool m_MaskOn;
        Rect m_MaskRect;
        byte[] m_MaskBytes;
        int m_MaskW, m_MaskH;

        // Every zone's mask, drawn the first time it is opened and kept (a few hundred KB each).
        sealed class ZoneMask
        {
            public RenderTexture Texture;
            public Rect Rect;
            public byte[] Bytes;
            public int W, H;
        }

        readonly Dictionary<int, ZoneMask> m_Masks = new();

        // Where the site was when the uncut renderers were last sorted: they are only walked again when it moved.
        float m_UncutScale = -1f;
        Vector3 m_UncutPosition;

        public SiteZone[] Poles => m_Poles;

        public Evaveo.MRKit.Poi.PoiPoint Video360Point => m_Video360Point;

        /// <summary>The site (buildings, poles, points): hidden while a 360 video covers the room.</summary>
        public Transform Site => m_Site != null ? m_Site : transform;

        /// <summary>Half width (x) and half depth (y) of the board, in its own space (metres before its scale).</summary>
        public Vector2 HalfSize => m_ZoomClipHalfSize;

        public int IndexOf(SiteZone pole) => System.Array.IndexOf(m_Poles, pole);

        public SiteZone PoleAt(int index) => index >= 0 && index < m_Poles.Length ? m_Poles[index] : null;

        /// <summary>
        /// False: no point at all (360 included), whatever the view -- a guest in Presentation, whose touches are
        /// ignored. Applied with the next <see cref="ApplyView"/>.
        /// </summary>
        public bool PointsUsable { get; set; } = true;

        bool CanZoom => m_Zoom != ZoomCut.Off && m_Site != null && m_Site != transform;

        void Awake()
        {
            ShowPoints(false);
            if (m_Zoom == ZoomCut.Off)
                return;
            if (!CanZoom)
            {
                Debug.LogError("SiteBoard: m_Site must be a child holding the site, the zoom is disabled.", this);
                return;
            }
            if (m_NoRealtimeShadows)
            {
                foreach (var l in m_Site.GetComponentsInChildren<Light>(true))
                    l.shadows = LightShadows.None;
            }
            CollectRenderers(m_Zoom == ZoomCut.Materials);
            DrawUnderPanels();
            if (m_LodCrossFade)
            {
                foreach (var group in m_Site.GetComponentsInChildren<LODGroup>(true))
                {
                    group.fadeMode = LODFadeMode.CrossFade;
                    group.animateCrossFading = true;
                }
            }
            MeasureSiteTop();
            MeasureWalls();
            // What moves on its own (vehicles on their paths, animated people) is left out of the off-board pass: it is
            // judged only when the site moves, so a truck switched off (or kept) there drove on regardless. Its cut copy
            // trims it at the board's edge at any time instead.
            m_AllRenderers = System.Array.FindAll(m_Site.GetComponentsInChildren<Renderer>(true), r => !MovesOnItsOwn(r));
            m_AllSpheres = new Sphere[m_AllRenderers.Length];
            for (var i = 0; i < m_AllRenderers.Length; i++)
                m_AllSpheres[i] = SphereOf(m_AllRenderers[i]);
            foreach (var swap in m_InnerSwaps)
                swap.Sphere = SphereOf(swap.Renderer);
            m_UncutSpheres.Clear();
            foreach (var r in m_Uncut)
                m_UncutSpheres.Add(SphereOf(r));
            m_ZoneRenderers = new List<Renderer>[m_ZoneInteriors.Length];
            for (var i = 0; i < m_ZoneInteriors.Length; i++)
            {
                m_ZoneRenderers[i] = new List<Renderer>();
                if (m_ZoneInteriors[i] != null)
                    m_ZoneInteriors[i].GetComponentsInChildren(true, m_ZoneRenderers[i]);
            }
        }

        static float MaxScale(Matrix4x4 m) => Mathf.Sqrt(Mathf.Max(((Vector3)m.GetColumn(0)).sqrMagnitude,
            Mathf.Max(((Vector3)m.GetColumn(1)).sqrMagnitude, ((Vector3)m.GetColumn(2)).sqrMagnitude)));

        Sphere SphereOf(Renderer r)
        {
            if (r is MeshRenderer && !MovesOnItsOwn(r) && !r.TryGetComponent<TMPro.TMP_Text>(out _)
                && r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null)
            {
                var m = m_Site.worldToLocalMatrix * r.localToWorldMatrix;
                var lb = r.localBounds;
                return new Sphere { Centre = m.MultiplyPoint3x4(lb.center), Radius = lb.extents.magnitude * MaxScale(m) };
            }
            return new Sphere { Live = true };
        }

        /// <summary>A renderer's centre and radius in site space now: its cached sphere, or its live bounds.</summary>
        void SiteSphere(Renderer r, in Sphere sphere, out Vector3 centre, out float radius)
        {
            if (!sphere.Live)
            {
                centre = sphere.Centre;
                radius = sphere.Radius;
                return;
            }
            var b = r.bounds;
            centre = m_Site.InverseTransformPoint(b.center);
            radius = b.extents.magnitude / Mathf.Max(1e-6f, m_Site.lossyScale.x);
        }

        void PerfLog(string text)
        {
            if (m_PerfLog)
                Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, this, "[GMPERF] Experis {0}", text);
        }

        void OnDestroy()
        {
            foreach (var mask in m_Masks.Values)
            {
                if (mask.Texture == null)
                    continue;
                mask.Texture.Release();
                Destroy(mask.Texture);
            }
            m_Masks.Clear();
            if (m_ZoneMaskMaterial != null)
                Destroy(m_ZoneMaskMaterial);
        }

        /// <summary>
        /// The site's transparent pieces go under the Kit's panels in the render queue (<see cref="m_UnderPanelsShift"/>):
        /// world-space UI Toolkit panels draw at Transparent (3000) without depth, so a zone fill or a number at 3000-3010
        /// was blended over a panel standing in front of it. The clip copies got their queue from ClipCopy; the rest
        /// (labels, points, what keeps its own shader) gets per-board copies, the shared assets are not touched.
        /// </summary>
        void DrawUnderPanels()
        {
            if (m_UnderPanelsShift <= 0)
                return;
            var clones = new Dictionary<(Material, bool), Material>();
            Material Under(Material m, bool point)
            {
                if (m == null || m.renderQueue < k_UnderFrom || m.renderQueue > k_UnderTo || IsClipShader(m.shader))
                    return m;
                if (!clones.TryGetValue((m, point), out var c))
                {
                    var queue = point ? PointQueue(m.renderQueue) : m.renderQueue - m_UnderPanelsShift;
                    clones[(m, point)] = c = new Material(m) { name = m.name + " (under panels)", renderQueue = queue };
                }
                return c;
            }
            foreach (var r in m_Site.GetComponentsInChildren<Renderer>(true))
            {
                // Points of interest (dot, rings, tag and its text) stay above the zone fills and numbers they stand
                // over: all moved by the same shift, the tag (2990 -> 2970) went under the fills (3005 -> 2985).
                var point = r.GetComponentInParent<Evaveo.MRKit.Poi.PoiPoint>(true) != null;
                if (r.TryGetComponent<TMPro.TMP_Text>(out var text))
                {
                    var font = text.fontSharedMaterial;
                    var under = Under(font, point);
                    if (under != font)
                        text.fontSharedMaterial = under;
                    continue;
                }
                var materials = r.sharedMaterials;
                var changed = false;
                for (var i = 0; i < materials.Length; i++)
                {
                    var under = Under(materials[i], point);
                    changed |= under != materials[i];
                    materials[i] = under;
                }
                if (changed)
                    r.sharedMaterials = materials;
            }
        }

        // The site's transparent queues moved under the panels: from just under the panels' 3000 to the keys' 3100.
        const int k_UnderFrom = 2980;
        const int k_UnderTo = 3099;

        int UnderPanels(int queue) =>
            queue >= k_UnderFrom && queue <= k_UnderTo ? queue - m_UnderPanelsShift : queue;

        // Points: packed between the rest of the site (at most 3010 - shift) and the panels (3000), order kept
        // (chip 2990 -> 2990, text 3000 -> 2995, rings 3005 -> 2997, dot 3010 -> 2999).
        static int PointQueue(int queue) => k_PointQueueBase + Mathf.Clamp((queue - k_UnderFrom) / 2, 0, 2999 - k_PointQueueBase);

        const int k_PointQueueBase = 2985;

        /// <summary>The scale that makes a zone of this half size (margin included) fill <see cref="m_ZoomFill"/> of the board.</summary>
        float FillScale(Vector2 zoneHalf) => Mathf.Clamp(
            m_ZoomFill * Mathf.Min(m_ZoomClipHalfSize.x / zoneHalf.x, m_ZoomClipHalfSize.y / zoneHalf.y), 1f, 20f);

        /// <summary>The geometric mean of every zone's <see cref="FillScale"/> (<see cref="m_ZoomSameScale"/>).</summary>
        float SameScale()
        {
            if (m_SameScale > 0f)
                return m_SameScale;
            var sum = 0f;
            var count = 0;
            for (var i = 0; i < m_Poles.Length; i++)
            {
                if (m_Poles[i] == null || !TryZone(m_Poles[i], i, out _, out var half))
                    continue;
                // Geometric mean: the scales span 1.8 (big storage zone) to 13 (small docks, office); the plain mean
                // (6.1) was pulled up by the two small ones.
                sum += Mathf.Log(FillScale(half * (1f + m_ZoomZoneMargin)));
                count++;
            }
            m_SameScale = count > 0 ? Mathf.Exp(sum / count) : 1f;
            return m_SameScale;
        }

        Renderer ZoneShape(int pole) => pole >= 0 && pole < m_ZoneShapes.Length ? m_ZoneShapes[pole] : null;

        /// <summary>The pole's cut extensions (<see cref="SiteZone.CutExtensions"/>): boxes kept besides its shape.</summary>
        List<Matrix4x4> CutExtensions(int pole)
        {
            var list = new List<Matrix4x4>();
            var p = pole >= 0 && pole < m_Poles.Length ? m_Poles[pole] : null;
            if (p != null)
                foreach (var box in p.CutExtensions)
                    if (box != null)
                        list.Add(SiteZone.BoxMatrix(box));
            return list;
        }

        static Vector3 CubeCorner(int i) =>
            new(i % 2 == 0 ? -0.5f : 0.5f, i / 2 % 2 == 0 ? -0.5f : 0.5f, i < 4 ? -0.5f : 0.5f);

        /// <summary>
        /// Draws the pole's zone shape (<see cref="m_ZoneShapes"/>) into the zone mask, seen from above in the site's own
        /// space: 1 over the shape and <see cref="m_ZoneShapeMargin"/> around it, then rings of falling value across
        /// <see cref="m_ZoneShapeFade"/> (the shape drawn shifted all around, BlendOp Max). Done once per zone opened;
        /// the clip shaders read it, and a copy comes back to the CPU for the off-board / inner / label passes.
        /// False: no shape for this pole (or no shader), the board rectangle cuts as before.
        /// </summary>
        bool BuildZoneMask(int pole)
        {
            var shape = ZoneShape(pole);
            if (shape == null || m_ZoneMaskShader == null || !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.R8))
                return false;
            if (pole == m_MaskPole && m_ZoneMask != null)
                return true;
            if (m_Masks.TryGetValue(pole, out var kept))
            {
                UseMask(pole, kept);
                return true;
            }

            // The shape's rectangle in site space (x, z), grown by margin + fade and a texel or two.
            var lo = new Vector2(float.MaxValue, float.MaxValue);
            var hi = new Vector2(float.MinValue, float.MinValue);
            var lb = shape.localBounds;
            for (var i = 0; i < 8; i++)
            {
                var corner = lb.center + Vector3.Scale(lb.extents, new Vector3(i % 2 == 0 ? -1 : 1, i / 2 % 2 == 0 ? -1 : 1, i < 4 ? -1 : 1));
                var p = m_Site.InverseTransformPoint(shape.localToWorldMatrix.MultiplyPoint3x4(corner));
                lo = Vector2.Min(lo, new Vector2(p.x, p.z));
                hi = Vector2.Max(hi, new Vector2(p.x, p.z));
            }
            var extensions = CutExtensions(pole);
            foreach (var ext in extensions)
            {
                for (var i = 0; i < 8; i++)
                {
                    var p = m_Site.InverseTransformPoint(ext.MultiplyPoint3x4(CubeCorner(i)));
                    lo = Vector2.Min(lo, new Vector2(p.x, p.z));
                    hi = Vector2.Max(hi, new Vector2(p.x, p.z));
                }
            }
            var grow = m_ZoneShapeMargin + m_ZoneShapeFade;
            var size = hi - lo + Vector2.one * (2f * grow);
            grow += Mathf.Max(size.x, size.y) * 2f / m_ZoneMaskSize;
            lo -= Vector2.one * grow;
            hi += Vector2.one * grow;
            m_MaskRect = Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
            var w = hi.x - lo.x >= hi.y - lo.y ? m_ZoneMaskSize : Mathf.Max(16, Mathf.CeilToInt(m_ZoneMaskSize * (hi.x - lo.x) / (hi.y - lo.y)));
            var h = hi.y - lo.y > hi.x - lo.x ? m_ZoneMaskSize : Mathf.Max(16, Mathf.CeilToInt(m_ZoneMaskSize * (hi.y - lo.y) / (hi.x - lo.x)));

            var mask = new ZoneMask
            {
                Rect = m_MaskRect,
                W = w,
                H = h,
                Texture = new RenderTexture(w, h, 0, RenderTextureFormat.R8, RenderTextureReadWrite.Linear)
                {
                    name = "Experis zone mask " + pole,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    useMipMap = false,
                },
            };
            mask.Texture.Create();
            m_Masks[pole] = mask;
            if (m_ZoneMaskMaterial == null)
                m_ZoneMaskMaterial = new Material(m_ZoneMaskShader) { name = "Experis zone mask" };

            // Site space -> the mask's clip space: x and z over the rectangle to -1..1, flat in depth.
            var toClip = Matrix4x4.zero;
            toClip.m00 = 2f / m_MaskRect.width;
            toClip.m03 = -2f * m_MaskRect.xMin / m_MaskRect.width - 1f;
            toClip.m12 = 2f / m_MaskRect.height;
            toClip.m13 = -2f * m_MaskRect.yMin / m_MaskRect.height - 1f;
            toClip.m23 = 0.5f;
            toClip.m33 = 1f;
            var siteFromWorld = m_Site.worldToLocalMatrix;

            using var cmd = new CommandBuffer { name = "Experis zone mask" };
            cmd.SetRenderTarget(mask.Texture);
            cmd.ClearRenderTarget(false, true, Color.clear);
            const int rings = 4, directions = 16;
            var submeshes = Mathf.Max(1, shape.sharedMaterials.Length);
            // The shape itself, unshifted (with no margin, this alone).
            cmd.SetGlobalMatrix(k_ZoneMaskMatrix, toClip * siteFromWorld);
            cmd.SetGlobalFloat(k_ZoneMaskValue, 1f);
            for (var s = 0; s < submeshes; s++)
                cmd.DrawRenderer(shape, m_ZoneMaskMaterial, s, 0);
            var cube = extensions.Count > 0 ? Resources.GetBuiltinResource<Mesh>("Cube.fbx") : null;
            foreach (var ext in extensions)
                cmd.DrawMesh(cube, ext, m_ZoneMaskMaterial, 0, 0);
            for (var k = 0; k <= rings; k++)
            {
                var radius = m_ZoneShapeMargin + m_ZoneShapeFade * k / rings;
                if (radius <= 0f)
                    continue;
                cmd.SetGlobalFloat(k_ZoneMaskValue, 1f - k / (rings + 1f));
                for (var d = 0; d < directions; d++)
                {
                    var a = d * Mathf.PI * 2f / directions;
                    var shift = Matrix4x4.Translate(new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
                    cmd.SetGlobalMatrix(k_ZoneMaskMatrix, toClip * shift * siteFromWorld);
                    for (var s = 0; s < submeshes; s++)
                        cmd.DrawRenderer(shape, m_ZoneMaskMaterial, s, 0);
                    foreach (var ext in extensions)
                        cmd.DrawMesh(cube, ext, m_ZoneMaskMaterial, 0, 0);
                }
            }
            Graphics.ExecuteCommandBuffer(cmd);

            UseMask(pole, mask);
            if (SystemInfo.supportsAsyncGPUReadback)
            {
                AsyncGPUReadback.Request(mask.Texture, 0, TextureFormat.R8, request =>
                {
                    if (request.hasError || this == null)
                        return;
                    mask.Bytes = request.GetData<byte>().ToArray();
                    if (m_MaskPole != pole)
                        return;
                    m_MaskBytes = mask.Bytes;
                    m_PassesDone = false;   // Judge again with the real shape.
                    m_UncutScale = -1f;
                });
            }
            return true;
        }

        void UseMask(int pole, ZoneMask mask)
        {
            m_MaskPole = pole;
            m_ZoneMask = mask.Texture;
            m_MaskRect = mask.Rect;
            m_MaskBytes = mask.Bytes;
            m_MaskW = mask.W;
            m_MaskH = mask.H;
        }

        /// <summary>Site space -> mask uv (x, y), the mapping the mask was drawn with.</summary>
        Matrix4x4 MaskUv()
        {
            var m = Matrix4x4.zero;
            m.m00 = 1f / m_MaskRect.width;
            m.m03 = -m_MaskRect.xMin / m_MaskRect.width;
            m.m12 = 1f / m_MaskRect.height;
            m.m13 = -m_MaskRect.yMin / m_MaskRect.height;
            m.m33 = 1f;
            return m;
        }

        /// <summary>The mask's value at a site-space point (read back copy), 0 outside it or before it arrived.</summary>
        float MaskAt(Vector3 site)
        {
            if (m_MaskBytes == null)
                return 0f;
            var u = (site.x - m_MaskRect.xMin) / m_MaskRect.width;
            var v = (site.z - m_MaskRect.yMin) / m_MaskRect.height;
            if (u < 0f || u >= 1f || v < 0f || v >= 1f)
                return 0f;
            var x = Mathf.Min(m_MaskW - 1, (int)(u * m_MaskW));
            var y = Mathf.Min(m_MaskH - 1, (int)(v * m_MaskH));
            var i = y * m_MaskW + x;
            return i < m_MaskBytes.Length ? m_MaskBytes[i] / 255f : 0f;
        }

        /// <summary>Cut along a zone, this site-space sphere lies wholly off the mask's rectangle (conservative).</summary>
        bool OffMask(Vector3 c, float r) =>
            m_MaskOn && (c.x + r < m_MaskRect.xMin || c.x - r > m_MaskRect.xMax || c.z + r < m_MaskRect.yMin || c.z - r > m_MaskRect.yMax);

        /// <summary>Cut along a zone, this site-space sphere lies wholly where the mask is full (grid samples): no cut needed.</summary>
        bool InMask(Vector3 c, float r)
        {
            if (m_MaskBytes == null)
                return false;
            const int n = 5;
            for (var i = 0; i < n; i++)
            {
                for (var j = 0; j < n; j++)
                {
                    var p = new Vector3(c.x + r * (2f * i / (n - 1) - 1f), 0f, c.z + r * (2f * j / (n - 1) - 1f));
                    if (MaskAt(p) < 0.99f)
                        return false;
                }
            }
            return true;
        }

        static bool MovesOnItsOwn(Renderer r) =>
            r.GetComponentInParent<PathMover>(true) != null || r.GetComponentInParent<Animator>(true) != null;

        /// <summary>
        /// Height the site reaches above the board, in board space, while it is still at scale 1. The screen fade is
        /// bounded by a slab of the board: a fixed height was always wrong, because the site grows by its zoom scale
        /// and everything standing above the slab survived the fade — the whole upper half of the buildings and the
        /// trees. The slab now grows with the site.
        /// </summary>
        void MeasureSiteTop()
        {
            var top = 0f;
            foreach (var r in m_Site.GetComponentsInChildren<Renderer>(true))
                top = Mathf.Max(top, transform.InverseTransformPoint(r.bounds.max).y);
            m_SiteTop = Mathf.Max(0.01f, top);
        }

        /// <summary>
        /// Only the zoomed zone's interior is drawn, or every one (-1). The others are held off renderer by renderer
        /// (<c>forceRenderingOff</c>) and stay active: nothing under them is disabled and re-enabled.
        /// </summary>
        void ShowZoneInteriors(int pole)
        {
            if (pole == m_ShownZone)
                return;
            m_ShownZone = pole;
            for (var i = 0; i < m_ZoneRenderers.Length; i++)
            {
                var hide = pole >= 0 && i != pole;
                foreach (var r in m_ZoneRenderers[i])
                {
                    if (r == null)
                        continue;
                    if (hide)
                    {
                        if (m_ZoneHidden.Add(r))
                            r.forceRenderingOff = true;
                    }
                    else if (m_ZoneHidden.Remove(r))
                    {
                        r.forceRenderingOff = false;
                        m_OffBoard.Remove(r);
                    }
                }
            }
        }

        /// <summary>The walls' cut height in site space: <see cref="m_WallCut"/> of the way from their foot to their top.</summary>
        void MeasureWalls()
        {
            float bottom = float.MaxValue, top = float.MinValue;
            foreach (var r in m_Walls)
            {
                if (r == null)
                    continue;
                var b = r.bounds;
                bottom = Mathf.Min(bottom, m_Site.InverseTransformPoint(b.min).y);
                top = Mathf.Max(top, m_Site.InverseTransformPoint(b.max).y);
            }
            m_WallCutHeight = top > bottom ? Mathf.Lerp(bottom, top, m_WallCut) : 0f;
        }

        void OnEnable()
        {
            m_PreviousLodBias = QualitySettings.lodBias;
            QualitySettings.lodBias = m_LodBias;
        }

        void OnDisable()
        {
            if (m_PreviousLodBias > 0f)
                QualitySettings.lodBias = m_PreviousLodBias;
            Shader.SetGlobalVector(k_HalfSize, Vector4.zero);
            Shader.SetGlobalFloat(k_WallTop, 0f);
            Shader.SetGlobalFloat(k_ZoneMaskOn, 0f);
            ExperisZoneFadeFeature.Enabled = false;
            RestoreOffBoard();
            m_PassesDone = false;
            RestoreInnerTwins();
            m_UncutScale = -1f;
        }

        /// <summary>
        /// Lists the site renderers that no per-pixel fade can erase, and, in <see cref="ZoomCut.Materials"/> mode,
        /// puts the others on a copy of their material that the clip shader can cut.
        /// <para>
        /// Both modes need the list. The clip shader cannot cut a transparent material cleanly; the screen pass
        /// cannot erase one either, because a transparent surface writes no depth, so its pixels read the depth of
        /// whatever stands behind them — a label floating over nothing keeps the depth of the sky and survives.
        /// Either way those renderers go whole, by their centre.
        /// </para>
        /// </summary>
        void CollectRenderers(bool swapMaterials)
        {
            var copies = new Dictionary<Material, Material>();
            var wallCopies = new Dictionary<Material, Material>();   // Same materials, flagged to be cut at the wall height.
            var walls = new HashSet<Renderer>(m_Walls);
            var roofs = new HashSet<Renderer>();
            foreach (var pole in m_Poles)
            {
                if (pole == null || pole.RoofReveal == null)
                    continue;
                roofs.UnionWith(pole.RoofReveal.Parts);
                if (!m_RoofReveals.Contains(pole.RoofReveal))
                    m_RoofReveals.Add(pole.RoofReveal);
                foreach (var piece in pole.RoofReveal.Parts)
                {
                    if (piece != null)
                        m_RoofOf[piece] = pole.RoofReveal;
                }
            }
            foreach (var r in m_Site.GetComponentsInChildren<Renderer>(true))
            {
                if (r.GetComponent<TMPro.TMP_Text>() != null || (swapMaterials && m_ClipShader == null))
                {
                    m_Uncut.Add(r);
                    continue;
                }
                var materials = r.sharedMaterials;
                var cut = true;
                var underPoint = r.GetComponentInParent<Evaveo.MRKit.Poi.PoiPoint>(true) != null;
                for (var i = 0; i < materials.Length; i++)
                {
                    var m = materials[i];
                    if (m == null || !Copyable(m) || (m.renderQueue >= 2500 && (underPoint || !TransparentCopyable(m))))
                    {
                        // Not copyable (no _BaseMap / _MainTex, e.g. an Evabox impostor reading an atlas): its copy
                        // would come out white. Transparent but not plain URP Lit / Unlit (or a point of interest, which
                        // drives its own materials): the transparent clip shader would lose what it does. Either way it
                        // keeps its own shader and goes whole, like a label.
                        cut = false;
                        continue;
                    }
                    if (!swapMaterials)
                        continue;
                    var wall = walls.Contains(r);
                    var pool = wall ? wallCopies : copies;
                    if (!pool.TryGetValue(m, out var copy))
                    {
                        pool[m] = copy = ClipCopy(m);
                        if (wall)
                            copy.SetFloat(k_WallCut, 1f);
                        m_ClipCopies.Add((copy, copy.GetFloat(k_Cull), wall));
                    }
                    materials[i] = copy;
                }
                if (swapMaterials)
                {
                    r.sharedMaterials = materials;
                    // Not for what moves on its own: the twins are chosen only when the site moves, and a truck put on
                    // its uncut twin inside the zone drove off the board and on into the room (2026-11-09).
                    if (cut && !walls.Contains(r) && !roofs.Contains(r) && !MovesOnItsOwn(r))
                        m_InnerSwaps.Add(new InnerSwap { Renderer = r, Cut = materials, Plain = PlainTwins(materials) });
                }
                if (!cut)
                    m_Uncut.Add(r);
            }
        }

        /// <summary>The same copies, never cut, both faces drawn (only used zoomed, roof off: partitions seen from behind).</summary>
        Material[] PlainTwins(Material[] copies)
        {
            var plain = new Material[copies.Length];
            for (var i = 0; i < copies.Length; i++)
            {
                if (!m_PlainTwins.TryGetValue(copies[i], out var twin))
                {
                    m_PlainTwins[copies[i]] = twin = new Material(copies[i]) { name = copies[i].name + " (inner)" };
                    twin.DisableKeyword(k_CutKeyword);
                    twin.SetFloat(k_Cull, (float)CullMode.Off);
                }
                plain[i] = twin;
            }
            return plain;
        }

        /// <summary>The clip copy only carries <c>_BaseMap</c> / <c>_MainTex</c> and the colour: without either, nothing to copy.</summary>
        static bool Copyable(Material m) => m.HasProperty(k_BaseMap) || m.HasProperty(k_MainTex);

        /// <summary>A transparent material the transparent clip shader can stand for: plain URP Lit or Unlit.</summary>
        bool TransparentCopyable(Material m) =>
            m_ClipTransparentShader != null && m.shader != null &&
            (m.shader.name == "Universal Render Pipeline/Lit" || m.shader.name == "Universal Render Pipeline/Unlit");

        bool IsClipShader(Shader s) => s != null && (s == m_ClipShader || s == m_ClipTransparentShader);

        Material ClipCopy(Material source)
        {
            if (source.renderQueue >= 2500)
            {
                // Transparent (zone fills, road lines…): same cut, alpha blended, at the source's place in the queue.
                var see = new Material(m_ClipTransparentShader) { name = source.name + " (clip)" };
                var tex = source.HasProperty(k_BaseMap) ? source.GetTexture(k_BaseMap) : source.HasProperty(k_MainTex) ? source.GetTexture(k_MainTex) : null;
                var from = source.HasProperty(k_BaseMap) ? k_BaseMap : k_MainTex;
                see.SetTexture(k_BaseMap, tex);
                if (tex != null && source.HasProperty(from))
                {
                    see.SetTextureScale(k_BaseMap, source.GetTextureScale(from));
                    see.SetTextureOffset(k_BaseMap, source.GetTextureOffset(from));
                }
                see.SetColor(k_BaseColor, source.HasProperty(k_BaseColor) ? source.GetColor(k_BaseColor) : source.HasProperty(k_Color) ? source.GetColor(k_Color) : Color.white);
                see.SetFloat(k_Cull, source.HasProperty(k_Cull) ? source.GetFloat(k_Cull) : (float)CullMode.Back);
                see.SetFloat(k_Unlit, source.shader.name.EndsWith("Unlit") ? 1f : 0f);
                see.renderQueue = UnderPanels(source.renderQueue);
                return see;
            }
            var copy = new Material(m_ClipShader) { name = source.name + " (clip)" };
            if (source.shader != null && source.shader.name == k_LitArrayShader)
            {
                // Material Merge (Evabox): one material draws several original ones, each with its own colour,
                // UV transform and texture (an atlas, or one array per texture size), picked per vertex.
                // _BaseMap / _BaseColor are neutral there: copying them would turn the merged mesh white.
                copy.EnableKeyword(k_LitArrayKeyword);
                copy.SetTexture(k_EvaboxParams, source.GetTexture(k_EvaboxParams));
                copy.SetFloat(k_EvaboxParamCount, source.GetFloat(k_EvaboxParamCount));
                if (source.IsKeywordEnabled(k_AlbedoArrayKeyword))
                {
                    foreach (var id in k_AlbedoArrays)
                        copy.SetTexture(id, source.GetTexture(id));
                    copy.EnableKeyword(k_AlbedoArrayKeyword);
                }
                return copy;
            }
            var texture = source.HasProperty(k_BaseMap) ? source.GetTexture(k_BaseMap) : source.HasProperty(k_MainTex) ? source.GetTexture(k_MainTex) : null;
            var tilingFrom = source.HasProperty(k_BaseMap) ? k_BaseMap : k_MainTex;
            var colour = source.HasProperty(k_BaseColor) ? source.GetColor(k_BaseColor) : source.HasProperty(k_Color) ? source.GetColor(k_Color) : Color.white;
            copy.SetTexture(k_BaseMap, texture);
            if (texture != null && source.HasProperty(tilingFrom))
            {
                copy.SetTextureScale(k_BaseMap, source.GetTextureScale(tilingFrom));
                copy.SetTextureOffset(k_BaseMap, source.GetTextureOffset(tilingFrom));
            }
            copy.SetColor(k_BaseColor, colour);
            copy.SetFloat(k_Cull, source.HasProperty(k_Cull) ? source.GetFloat(k_Cull) : (float)CullMode.Back);
            if (source.shader.name == k_LitTintShader)
            {
                // Evabox/Lit Tint: one texture, the colour variant is _TintColor masked by the metallic map's blue channel.
                // Copying _BaseColor alone (white) turned every truck white in the build (2026-11-10).
                copy.EnableKeyword(k_TintKeyword);
                copy.SetColor(k_TintColor, source.GetColor(k_TintColor));
                copy.SetFloat(k_TintStrength, source.GetFloat(k_TintStrength));
                copy.SetFloat(k_TintPremultiplied, source.HasProperty(k_TintPremultiplied) ? source.GetFloat(k_TintPremultiplied) : 0f);
                var mask = source.IsKeywordEnabled("_METALLICSPECGLOSSMAP") ? source.GetTexture(k_MetallicGlossMap) : null;
                copy.SetTexture(k_MetallicGlossMap, mask != null ? mask : Texture2D.whiteTexture);
            }
            if (AlphaTested(source))
            {
                // Cut-out (oak leaves, dock levellers, decals): without the test every leaf card came out a solid square.
                copy.EnableKeyword(k_AlphaTestKeyword);
                copy.SetFloat(k_Cutoff, source.HasProperty(k_Cutoff) ? source.GetFloat(k_Cutoff) : 0.5f);
                copy.renderQueue = (int)RenderQueue.AlphaTest;
            }
            return copy;
        }

        static bool AlphaTested(Material m) =>
            m.renderQueue >= (int)RenderQueue.AlphaTest || m.IsKeywordEnabled("_ALPHATEST_ON") ||
            (m.HasProperty(k_AlphaClip) && m.GetFloat(k_AlphaClip) > 0.5f);

        /// <summary>
        /// Zoomed: renderers wholly outside the cut rectangle (or the zone's mask) are not drawn
        /// (<c>forceRenderingOff</c>), so they cost nothing; the shader trims what straddles the edge. Run once the site
        /// has settled, on the cached spheres. Conservative: off only when the bounding sphere is clear of the cut.
        /// </summary>
        void HideOffBoard(bool clip, Vector2 half)
        {
            RestoreOffBoard();
            if (!clip)
                return;
            for (var i = 0; i < m_AllRenderers.Length; i++)
            {
                var r = m_AllRenderers[i];
                if (r == null || !r.enabled || r.forceRenderingOff)
                    continue;   // Not drawn anyway, or held by someone else (reveal, a hidden zone).
                SiteSphere(r, m_AllSpheres[i], out var cs, out var rs);
                var c = m_SiteToBoard.MultiplyPoint3x4(cs);
                var radius = rs * m_SiteToBoardScale;
                if (Mathf.Abs(c.x) - radius > half.x || Mathf.Abs(c.z) - radius > half.y || OffMask(cs, rs))
                {
                    r.forceRenderingOff = true;
                    m_OffBoard.Add(r);
                }
            }
        }

        /// <summary>Everything the off-board pass held off is drawn again (except what a hidden zone holds).</summary>
        void RestoreOffBoard()
        {
            foreach (var r in m_OffBoard)
            {
                if (r != null && !m_ZoneHidden.Contains(r))
                    r.forceRenderingOff = false;
            }
            m_OffBoard.Clear();
        }

        // Lowers the site so its ground stays at the same height at any scale. Position and scale glide with the same
        // factor in LateUpdate, so the ground holds still during the glide too.
        float GroundOffset(float scale) => m_ZoomGroundHeight * (1f - scale);

        /// <summary>Sequence: the previous, current and next points only (just the first one before any is opened).</summary>
        /// <remarks>A zone's 360 points: only while zoomed on that zone (<paramref name="zoomedPole"/>, -1 = none).</remarks>
        void ShowPoints(bool poleOpen, int zoomedPole = -1)
        {
            var hideAll = !PointsUsable || (poleOpen && m_HidePointsWhenOpen);
            if (m_PathPoints.Length != m_Poles.Length)
            {
                m_PathPoints = new Transform[m_Poles.Length];
                m_PathVisible = new bool[m_Poles.Length];
            }
            for (var i = 0; i < m_Poles.Length; i++)
            {
                m_PathPoints[i] = m_Poles[i] != null ? m_Poles[i].PointBase : null;
                m_PathVisible[i] = false;
                if (m_Poles[i] == null)
                    continue;
                var shown = !hideAll && (!m_Sequence || Sequencer.IsVisible(i));
                m_PathVisible[i] = shown;
                m_Poles[i].ShowPoint(shown);
                m_Poles[i].ShowVideos360(PointsUsable && i == zoomedPole);
            }
            if (m_Path != null)
                m_Path.Show(m_PathPoints, m_PathVisible);   // Only between two points shown: none at all while a pole is open.
            if (m_Video360Point != null && m_Video360Point.gameObject.activeSelf == hideAll)
                m_Video360Point.gameObject.SetActive(!hideAll);
        }

        Transform[] m_PathPoints = new Transform[0];
        bool[] m_PathVisible = new bool[0];

        /// <summary>A new visit: only the first point again, as before any pole was opened. Shown with the next view.</summary>
        public void ResetSequence() => Sequencer.Reset();

        PoiSequence Sequencer => m_Sequencer ??= new PoiSequence(m_Poles.Length);

        void LateUpdate()
        {
            if (!CanZoom)
                return;
            var t = 1f - Mathf.Exp(-m_ZoomSharpness * Time.deltaTime);
            m_Site.localPosition = Vector3.Lerp(m_Site.localPosition, m_TargetPosition, t);
            m_Site.localScale = Vector3.one * Mathf.Lerp(m_Site.localScale.x, m_TargetScale, t);
            // The glide is asymptotic: snapped once it is invisible, or it never ends and the culling below re-runs for
            // ever (it did, every frame, since the zoom existed).
            if (Mathf.Abs(m_Site.localScale.x - m_TargetScale) < 2e-3f * Mathf.Max(1f, m_TargetScale)
                && (m_Site.localPosition - m_TargetPosition).sqrMagnitude < 1e-7f)
            {
                m_Site.localScale = Vector3.one * m_TargetScale;
                m_Site.localPosition = m_TargetPosition;
            }
            Clip();
        }

        /// <summary>
        /// 0: nothing cut, every copy as its source (no discard, faces culled). 1: roof off, the walls cut, every face
        /// drawn (partitions seen from behind). 2: zoomed, every copy cut at the board, every face drawn.
        /// </summary>
        void ApplyCut(int state)
        {
            if (state == m_CutState)
                return;
            m_CutState = state;
            foreach (var (material, cull, wall) in m_ClipCopies)
            {
                if (state == 2 || (state == 1 && wall))
                    material.EnableKeyword(k_CutKeyword);
                else
                    material.DisableKeyword(k_CutKeyword);
                material.SetFloat(k_Cull, state > 0 ? (float)CullMode.Off : cull);
            }
        }

        /// <summary>
        /// The pole's zone: its BoxCollider (disabled, it only marks the zone) as a rectangle in site space at scale 1
        /// — centre (x, z) and half size — so the zoom and the cut fit the box instead of fixed numbers.
        /// </summary>
        bool TryZone(SiteZone pole, int index, out Vector2 centre, out Vector2 half)
        {
            centre = half = Vector2.zero;
            var shape = ZoneShape(index);
            if (shape != null)
            {
                // The zone's coloured ground: the zoom frames what the cut keeps.
                var lo = new Vector2(float.MaxValue, float.MaxValue);
                var hi = new Vector2(float.MinValue, float.MinValue);
                var lb = shape.localBounds;
                for (var i = 0; i < 8; i++)
                {
                    var corner = lb.center + Vector3.Scale(lb.extents, new Vector3(i % 2 == 0 ? -1 : 1, i / 2 % 2 == 0 ? -1 : 1, i < 4 ? -1 : 1));
                    var p = m_Site.localRotation * m_Site.InverseTransformPoint(shape.localToWorldMatrix.MultiplyPoint3x4(corner));
                    lo = Vector2.Min(lo, new Vector2(p.x, p.z));
                    hi = Vector2.Max(hi, new Vector2(p.x, p.z));
                }
                // The zoom frames the extensions too: what the cut keeps.
                foreach (var ext in CutExtensions(index))
                {
                    for (var i = 0; i < 8; i++)
                    {
                        var p = m_Site.localRotation * m_Site.InverseTransformPoint(ext.MultiplyPoint3x4(CubeCorner(i)));
                        lo = Vector2.Min(lo, new Vector2(p.x, p.z));
                        hi = Vector2.Max(hi, new Vector2(p.x, p.z));
                    }
                }
                half = (hi - lo) * 0.5f;
                centre = (hi + lo) * 0.5f;
                if (half.x > 1e-4f && half.y > 1e-4f)
                    return true;
            }
            if (!pole.TryGetComponent<BoxCollider>(out var box))
                return false;
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            var e = box.size * 0.5f;
            for (var i = 0; i < 4; i++)
            {
                var corner = box.center + new Vector3(i % 2 == 0 ? -e.x : e.x, 0f, i < 2 ? -e.z : e.z);
                // Site space without the site's own (zoom) scale and offset: the same frame as the focus above.
                var p = m_Site.localRotation * m_Site.InverseTransformPoint(box.transform.TransformPoint(corner));
                min = Vector2.Min(min, new Vector2(p.x, p.z));
                max = Vector2.Max(max, new Vector2(p.x, p.z));
            }
            half = (max - min) * 0.5f;
            centre = (max + min) * 0.5f;
            return half.x > 1e-4f && half.y > 1e-4f;
        }

        /// <summary>
        /// The cut rectangle in board space. The transparency fades from <see cref="m_ZoomFadeStart"/> of it to its edge.
        /// </summary>
        // Always the board's own footprint: everything that fits on the board stays (walls, the zone's surroundings),
        // only what overhangs it goes. Cut at the zone box, the walls around the zoomed zone were erased with the rest.
        Vector2 ClipHalf() => m_ZoomClipHalfSize;

        void Clip()
        {
            var half = ClipHalf();
            var clip = half.x > 0f && half.y > 0f && m_Site.localScale.x > 1.01f;
            Shader.SetGlobalMatrix(k_WorldToBoard, transform.worldToLocalMatrix);
            var top = m_SiteTop * m_Site.localScale.x + m_ZoomClipHeight.y;
            Shader.SetGlobalVector(k_HalfSize, clip
                ? new Vector4(half.x, half.y, m_ZoomClipHeight.x, top)
                : Vector4.zero);
            Shader.SetGlobalFloat(k_Fade, m_ZoomFadeStart);
            var maskOn = clip && m_MaskOn && m_ZoneMask != null;
            Shader.SetGlobalFloat(k_ZoneMaskOn, maskOn ? 1f : 0f);
            if (maskOn)
            {
                Shader.SetGlobalTexture(k_ZoneMask, m_ZoneMask);
                Shader.SetGlobalMatrix(k_ZoneWorldToMask, MaskUv() * m_Site.worldToLocalMatrix);
            }
            Shader.SetGlobalColor(k_ClipAmbient, m_ClipAmbient);
            Shader.SetGlobalVector(k_ClipTone, new Vector4(Mathf.Pow(2f, m_ExposureEV), m_Tonemap ? 1f : 0f, 0f, 0f));
            // Roof off: the walls cut halfway, at any zoom (the site's ground stays put, its height grows with the scale).
            Shader.SetGlobalFloat(k_WallTop, m_RoofOff && m_WallCutHeight > 0f
                ? m_Site.localPosition.y + m_Site.localScale.y * m_WallCutHeight
                : 0f);
            ExperisZoneFadeFeature.Enabled = clip && m_Zoom == ZoomCut.ScreenFade;
            var cutState = clip ? 2 : m_RoofOff && m_WallCutHeight > 0f ? 1 : 0;
            ApplyCut(cutState);
            m_SiteToBoard = transform.worldToLocalMatrix * m_Site.localToWorldMatrix;
            m_SiteToBoardScale = MaxScale(m_SiteToBoard);
            var settled = Mathf.Approximately(m_Site.localScale.x, m_TargetScale) && m_Site.localPosition == m_TargetPosition;
            if (!settled)
            {
                // Gliding: the passes run every few frames, with a margin for what the glide moves in between. Stopping
                // them for the whole glide (v0.0.150) left ~1 000 off-board renderers drawn and every copy cut, so the
                // GPU lost its early depth test: 45-65 fps, GPU 70-87 % while zones were switched. They cost ~1.4 ms on
                // the Quest now that they read cached spheres.
                m_PassesDone = false;
                if (Time.frameCount - m_GlidePassFrame >= m_GlidePassEvery)
                {
                    m_GlidePassFrame = Time.frameCount;
                    HideOffBoard(clip, half);
                    UseInnerTwins(clip, half, true);
                }
            }
            else if (!m_PassesDone)
            {
                m_PassesDone = true;
                m_Watch.Restart();
                HideOffBoard(clip, half);
                var off = m_Watch.Elapsed.TotalMilliseconds;
                UseInnerTwins(clip, half, false);
                var total = m_Watch.Elapsed.TotalMilliseconds;
                if (total > 1.0)
                    PerfLog($"passes à l'arrivée : {total:F1} ms (hors plateau {off:F1} ms, {m_OffBoard.Count} cachés ; jumeaux {total - off:F1} ms)");
            }
            m_Watch.Restart();
            FollowRoof(cutState);
            ShowUncut(clip, half);
            var uncut = m_Watch.Elapsed.TotalMilliseconds;
            if (uncut > 1.0)
                PerfLog($"étiquettes / transparents : {uncut:F1} ms");
        }

        void FollowRoof(int cutState)
        {
            var moving = false;
            foreach (var reveal in m_RoofReveals)
                moving |= reveal != null && reveal.Moving;
            if (moving)
                m_RoofSettle = k_RoofSettleFrames;
            else if (m_RoofSettle > 0)
                m_RoofSettle--;
            else
                return;
            m_UncutScale = -1f;
            if (m_ClipShader == null)
                return;
            foreach (var reveal in m_RoofReveals)
            {
                if (reveal == null)
                    continue;
                foreach (var r in reveal.Parts)
                {
                    if (r == null)
                        continue;
                    r.GetSharedMaterials(m_RoofMaterials);
                    foreach (var m in m_RoofMaterials)
                    {
                        if (m == null || !IsClipShader(m.shader))
                            continue;
                        if (cutState == 2)
                            m.EnableKeyword(k_CutKeyword);
                        else
                            m.DisableKeyword(k_CutKeyword);
                        if (cutState > 0)
                            m.SetFloat(k_Cull, (float)CullMode.Off);
                    }
                }
            }
        }

        /// <summary>
        /// Zoomed: renderers wholly inside the kept part (short of the fade band, or where the zone's mask is full) go on
        /// their uncut twins, the others stay on their cut copies. Run once the site has settled, on the cached spheres.
        /// </summary>
        void UseInnerTwins(bool clip, Vector2 half, bool gliding)
        {
            // Inside the board rectangle with a margin: short of the fade band without a mask; with one, the rectangle
            // is a clean cut only, but a zone in transit (or bigger than the board) still overhangs it.
            var limit = m_MaskOn ? (gliding ? 0.9f : 0.99f) : m_ZoomFadeStart - (gliding ? 0.1f : 0.02f);
            foreach (var swap in m_InnerSwaps)
            {
                var r = swap.Renderer;
                if (r == null)
                    continue;
                var inner = false;
                if (clip && half.x > 0f && half.y > 0f)
                {
                    SiteSphere(r, swap.Sphere, out var cs, out var rs);
                    var c = m_SiteToBoard.MultiplyPoint3x4(cs);
                    var radius = rs * m_SiteToBoardScale;
                    inner = Mathf.Max((Mathf.Abs(c.x) + radius) / half.x, (Mathf.Abs(c.z) + radius) / half.y) < limit
                            && (!m_MaskOn || InMask(cs, rs));
                }
                if (inner == swap.UsingPlain)
                    continue;
                swap.UsingPlain = inner;
                r.sharedMaterials = inner ? swap.Plain : swap.Cut;
            }
        }

        /// <summary>Every renderer back on its cut copies (start of a glide: what was inside may now overhang).</summary>
        void RestoreInnerTwins()
        {
            foreach (var swap in m_InnerSwaps)
            {
                if (!swap.UsingPlain || swap.Renderer == null)
                    continue;
                swap.UsingPlain = false;
                swap.Renderer.sharedMaterials = swap.Cut;
            }
        }

        /// <summary>
        /// Labels and transparent pieces, shown or hidden whole. Walked again only when the site moved or grew: every
        /// frame, zoomed or not, this cost ~250 bounds and as many hierarchy searches for nothing.
        /// </summary>
        void ShowUncut(bool clip, Vector2 half)
        {
            if (Mathf.Approximately(m_Site.localScale.x, m_UncutScale) && m_Site.localPosition == m_UncutPosition)
                return;
            m_UncutScale = m_Site.localScale.x;
            m_UncutPosition = m_Site.localPosition;

            // What the shader cannot fade (labels, transparent materials) goes whole, at the middle of the fade band:
            // it leaves with its surroundings instead of standing alone over a half-erased site.
            var uncutLimit = Mathf.Lerp(m_ZoomFadeStart, 1f, 0.5f);
            for (var i = 0; i < m_Uncut.Count; i++)
            {
                var r = m_Uncut[i];
                if (r == null)
                    continue;
                SiteSphere(r, i < m_UncutSpheres.Count ? m_UncutSpheres[i] : new Sphere { Live = true }, out var cs, out var rs);
                var c = m_SiteToBoard.MultiplyPoint3x4(cs);
                // Its whole footprint, not just its centre: a big transparent piece centred on the board (the blue
                // gradient skirt around the ground) overhung the table on every side once zoomed.
                var e = rs * m_SiteToBoardScale;
                var on = !clip || (Mathf.Max(Mathf.Abs(c.x) / half.x, Mathf.Abs(c.z) / half.y) <= uncutLimit
                                   && Mathf.Abs(c.x) + e <= half.x && Mathf.Abs(c.z) + e <= half.y);
                // Cut along a zone: what goes whole goes with its centre outside the zone (another zone's number).
                if (on && clip && m_MaskOn)
                    on = m_MaskBytes != null ? MaskAt(cs) > 0.5f : !OffMask(cs, rs);
                // A roof piece (skylight glass) also follows its reveal: as it set it this frame while it plays, off once
                // the roof is removed.
                if (m_RoofOf.TryGetValue(r, out var reveal) && reveal != null)
                    on &= reveal.Moving ? r.enabled : !reveal.Revealed;
                if (r.enabled != on)
                    r.enabled = on;
                // A glyph missing from the label's font (é, à…) is drawn by a TMP sub-mesh, its own renderer, created
                // when first needed: it has to follow the label, or the accent floats alone (or vanishes).
                if (r.TryGetComponent<TMPro.TMP_Text>(out _))
                {
                    r.GetComponentsInChildren(true, m_SubMeshes);
                    foreach (var sub in m_SubMeshes)
                    {
                        if (sub.renderer != null && sub.renderer.enabled != on)
                            sub.renderer.enabled = on;
                    }
                }
            }
        }
    }
}
