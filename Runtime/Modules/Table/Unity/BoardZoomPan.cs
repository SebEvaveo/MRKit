using System.Collections.Generic;
using Evaveo.MRKit.UI;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// Zoom et déplacement d'une maquette dans la fenêtre fixe de la table (Kit, 2026-11-24). La maquette grossit et
    /// glisse sous la fenêtre ; ce qui sort de la fenêtre est caché par les shaders de l'XP, qui lisent la fenêtre en
    /// variables globales (<c>_GMBoardClipOn</c>, <c>_GMBoardClip</c> : monde → fenêtre normalisée, |x| et |z| ≤ 1
    /// dedans ; y = hauteur sous le plan de la fenêtre / <see cref="m_ClipBottom"/>, y ≥ −1 dedans : ce qui descend sous
    /// le dessus de table quand la maquette grossit est coupé aussi). Logique dans <see cref="BoardZoom"/> (pure, testée).
    /// <para>
    /// Côté shader (dans le fragment de chaque passe : couleur, ombre, profondeur) :
    /// <c>if (_GMBoardClipOn &gt; 0.5) { float3 p = mul(_GMBoardClip, float4(positionWS, 1)).xyz; clip(1 - max(abs(p.x), abs(p.z))); clip(p.y + 1); }</c>
    /// </para>
    /// <para>
    /// N'agit qu'en Play ; à la désactivation la maquette reprend sa pose de repos et la découpe s'éteint. Vue locale
    /// (non répliquée) : une XP en réseau partagera <see cref="Model"/> (zoom + point visé) dans son état partagé.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BoardZoomPan : MonoBehaviour, Evaveo.MRKit.Core.Modules.IBoardFocus
    {
        static readonly int k_ClipOn = Shader.PropertyToID("_GMBoardClipOn");
        static readonly int k_Clip = Shader.PropertyToID("_GMBoardClip");

        [Header("Maquette et fenêtre")]
        [Tooltip("Racine de la maquette, mise à l'échelle et déplacée.")]
        [SerializeField] Transform m_Content;
        [Tooltip("Centre du dessus de table : x à droite, z vers le fond, y vers le haut (l'échelle est ignorée).")]
        [SerializeField] Transform m_Window;
        [Tooltip("Demi-taille de la fenêtre (x, z), en mètres.")]
        [SerializeField] Vector2 m_HalfSize = new Vector2(0.75f, 0.6f);
        [Tooltip("Emprise de la maquette calculée à l'activation depuis ses renderers ; sinon m_ContentMin / m_ContentMax.")]
        [SerializeField] bool m_AutoBounds = true;
        [SerializeField] Vector2 m_ContentMin = new Vector2(-0.75f, -0.6f);
        [SerializeField] Vector2 m_ContentMax = new Vector2(0.75f, 0.6f);

        [Header("Zoom")]
        [SerializeField, Min(1f)] float m_MaxZoom = 6f;
        [SerializeField, Min(1.05f)] float m_ZoomStep = 1.5f;
        [Tooltip("Un cran de déplacement = cette fraction de la demi-fenêtre visible.")]
        [SerializeField, Range(0.1f, 1f)] float m_PanFraction = 0.5f;
        [Tooltip("Vitesse de l'animation (plus haut = plus vif).")]
        [SerializeField, Min(0.5f)] float m_Sharpness = 6f;

        [Header("Découpe")]
        [Tooltip("Découpe active seulement zoomé (sinon toujours).")]
        [SerializeField] bool m_ClipOnlyWhenZoomed = true;
        [Tooltip("Marge ajoutée à la fenêtre de découpe, en mètres (négatif = rentrée).")]
        [SerializeField] float m_ClipMargin = 0f;
        [Tooltip("Profondeur gardée sous le plan de la fenêtre (m) : le dessus de table. En dessous, tout est coupé.")]
        [SerializeField, Min(0.001f)] float m_ClipBottom = 0.035f;

        [Header("Découpe à la forme d'une zone (Focus avec forme)")]
        [Tooltip("Marge gardée autour de la forme de la zone, dans le repère de la maquette (unités de m_Content à l'échelle 1).")]
        [SerializeField, Min(0f)] float m_ZoneMargin = 0.012f;
        [Tooltip("Résolution du masque de zone (plus grand côté, en pixels).")]
        [SerializeField, Range(64, 2048)] int m_ZoneMaskSize = 512;
        [Tooltip("Zoomé sur une zone : hauteur (repère de la maquette, échelle 1) au-dessus de laquelle les murs (matériau à " +
                 "_WallCut = 1) sont coupés. 0 = murs entiers.")]
        [SerializeField, Min(0f)] float m_ZoneWallTop;
        [Tooltip("Zoomé sur une zone : part de la fenêtre que la zone occupe (1 = bord à bord).")]
        [SerializeField, Range(0.5f, 1f)] float m_ZoneFill = 0.95f;

        [Header("Touches 3D (optionnel)")]
        [Tooltip("Touches PF_MRKey du Kit posées où l'XP veut (ex. un pupitre sur le bord de la table). Vides = ignorées.")]
        [SerializeField] MRKey m_KeyZoomIn;
        [SerializeField] MRKey m_KeyZoomOut;
        [SerializeField] MRKey m_KeyLeft;
        [SerializeField] MRKey m_KeyRight;
        [SerializeField] MRKey m_KeyForward;
        [SerializeField] MRKey m_KeyBack;
        [SerializeField] MRKey m_KeyReset;
        [Tooltip("Taille d'une touche (m), appliquée par MRKey.Place sur le repère de son parent (échelle 1).")]
        [SerializeField] Vector2 m_KeySize = new Vector2(0.045f, 0.045f);
        [Tooltip("Couleur de la calotte des touches (survol / appui : éclaircie / assombrie par MRKey).")]
        [SerializeField] Color m_KeyColour = new Color(0.10f, 0.10f, 0.11f, 1f);

        [Header("Barre d'onglets comme barre de boutons (optionnel)")]
        [Tooltip("MRTabBar dont chaque onglet est une action (aucun onglet ne reste actif). Ordre des onglets donné par m_TabActions.")]
        [SerializeField] MRTabBar m_TabBar;
        [SerializeField] TabAction[] m_TabActions =
            { TabAction.Left, TabAction.Forward, TabAction.Back, TabAction.Right, TabAction.ZoomOut, TabAction.Reset, TabAction.ZoomIn };

        [Header("Pincer la maquette (optionnel)")]
        [Tooltip("Surface saisissable (XRSimpleInteractable, sélection multiple) posée sur la maquette : une main qui pince la " +
                 "fait glisser, deux mains la zooment (écart des mains) autour de leur milieu.")]
        [SerializeField] XRSimpleInteractable m_GrabSurface;

        [Header("Épingles (optionnel)")]
        [Tooltip("Objets posés sur la maquette (POI, repères) : ils suivent leur point de la maquette sans grossir, et sont " +
                 "désactivés quand ce point sort de la fenêtre.")]
        [SerializeField] Transform[] m_Pins = System.Array.Empty<Transform>();

        public enum TabAction { None, ZoomIn, ZoomOut, Left, Right, Forward, Back, Reset }

        [Header("Boutons (optionnel)")]
        [Tooltip("Panneau de boutons du Kit à remplir (Zoom +, Zoom −, flèches, Recentrer). Vide = pas de boutons.")]
        [SerializeField] MRButtonPanel m_Panel;
        [SerializeField] string m_PanelTitle = "Carte";

        public BoardZoom Model { get; private set; }

        /// <summary>
        /// Filtre des épingles posé par l'XP (ex. thème choisi dans des onglets) : une épingle n'est montrée que si elle est
        /// dans la fenêtre ET acceptée ici. Null = toutes.
        /// </summary>
        public System.Func<Transform, bool> PinFilter { get; set; }

        [Tooltip("Marge (m) : une épingle à moins de cette distance du bord de la fenêtre est déjà cachée (son étiquette déborderait).")]
        [SerializeField, Min(0f)] float m_PinMargin = 0.02f;

        /// <summary>Repère de la fenêtre (centre du dessus de table ; échelle ignorée).</summary>
        public Transform Window => m_Window;
        /// <summary>Demi-taille de la fenêtre de découpe (x, z), marge comprise, en mètres.</summary>
        public Vector2 ClipHalfSize => new Vector2(m_HalfSize.x + m_ClipMargin, m_HalfSize.y + m_ClipMargin);
        /// <summary>Profondeur gardée sous le plan de la fenêtre (m).</summary>
        public float ClipBottom => m_ClipBottom;
        /// <summary>Vrai quand la découpe est publiée (zoomé, ou toujours si m_ClipOnlyWhenZoomed est faux).</summary>
        public bool ClipActive { get; private set; }

        readonly BoardZoneMask m_ZoneMask = new BoardZoneMask();
        Vector3[] m_PinLocal;         // position de chaque épingle dans le repère de la maquette
        readonly List<Vector3> m_Hands = new List<Vector3>();
        Vector3 m_PrevA, m_PrevB;
        int m_PrevHands;
        bool m_Manipulating;
        Vector3 m_RestWindowPos;      // origine de la maquette au repos, repère fenêtre
        Quaternion m_RestWindowRot;   // rotation de la maquette au repos, relative à la fenêtre
        Vector3 m_RestScale;          // localScale au repos
        float m_Zoom = 1f;
        Vector2 m_Focus;
        float m_Floor, m_FloorTarget; // sol de la zone cadrée (repère fenêtre, au repos) : posé sur la table au zoom
        bool m_Ready;

        Matrix4x4 WindowToWorld => Matrix4x4.TRS(m_Window.position, m_Window.rotation, Vector3.one);

        void Start()
        {
            if (m_Content == null || m_Window == null)
            {
                Debug.LogWarning($"[BoardZoomPan] {name} : maquette ou fenêtre non renseignée.", this);
                enabled = false;
                return;
            }
            var w2l = WindowToWorld.inverse;
            m_RestWindowPos = w2l.MultiplyPoint3x4(m_Content.position);
            m_RestWindowRot = Quaternion.Inverse(m_Window.rotation) * m_Content.rotation;
            m_RestScale = m_Content.localScale;

            Model = new BoardZoom(m_HalfSize.x, m_HalfSize.y, 1.0, m_MaxZoom, m_ZoomStep, m_PanFraction);
            Vector2 min = m_ContentMin, max = m_ContentMax;
            if (m_AutoBounds) ComputeBounds(w2l, out min, out max);
            Model.SetContentBounds(min.x, max.x, min.y, max.y);
            m_Ready = true;
            FillPanel();
            BindKeys();
            m_PinLocal = new Vector3[m_Pins.Length];
            for (int i = 0; i < m_Pins.Length; i++)
                if (m_Pins[i] != null) m_PinLocal[i] = m_Content.InverseTransformPoint(m_Pins[i].position);
            if (m_TabBar != null) m_TabBar.TabSelected += OnTab;
            if (m_GrabSurface != null) m_GrabSurface.selectMode = UnityEngine.XR.Interaction.Toolkit.Interactables.InteractableSelectMode.Multiple;
        }

        void OnTab(int index)
        {
            if (index < 0 || index >= m_TabActions.Length) return;
            switch (m_TabActions[index])
            {
                case TabAction.ZoomIn: ZoomIn(); break;
                case TabAction.ZoomOut: ZoomOut(); break;
                case TabAction.Left: PanLeft(); break;
                case TabAction.Right: PanRight(); break;
                case TabAction.Forward: PanForward(); break;
                case TabAction.Back: PanBack(); break;
                case TabAction.Reset: ResetView(); break;
            }
            m_TabBar.SetActive(-1);   // un bouton, pas un onglet : rien ne reste allumé
        }

        /// <summary>
        /// Pincer : une main fait glisser la maquette (déplacement de la main sur le plan de la table), deux mains la
        /// zooment selon leur écart, autour de leur milieu, et la font glisser avec lui. Point de départ repris à chaque
        /// changement du nombre de mains.
        /// </summary>
        void UpdateGrab()
        {
            m_Hands.Clear();
            if (m_GrabSurface != null)
                foreach (var it in m_GrabSurface.interactorsSelecting)
                    if (it != null && m_Hands.Count < 2)
                        // point d'attache, pas l'objet interacteur : avec une main suivie, l'objet ne bouge pas (seul son
                        // attache suit le pincement) ; avec une manette les deux bougent
                        m_Hands.Add(WindowToWorld.inverse.MultiplyPoint3x4(it.GetAttachTransform(m_GrabSurface).position));
            m_Manipulating = m_Hands.Count > 0;
            if (m_Hands.Count != m_PrevHands)
            {
                m_PrevHands = m_Hands.Count;
                if (m_Hands.Count > 0) m_PrevA = m_Hands[0];
                if (m_Hands.Count > 1) m_PrevB = m_Hands[1];
                return;
            }
            if (m_Hands.Count == 1)
            {
                var d = m_Hands[0] - m_PrevA;
                Model.PanBy(d.x, d.z);
                m_PrevA = m_Hands[0];
            }
            else if (m_Hands.Count == 2)
            {
                Vector2 a0 = new Vector2(m_PrevA.x, m_PrevA.z), b0 = new Vector2(m_PrevB.x, m_PrevB.z);
                Vector2 a1 = new Vector2(m_Hands[0].x, m_Hands[0].z), b1 = new Vector2(m_Hands[1].x, m_Hands[1].z);
                float d0 = Vector2.Distance(a0, b0), d1 = Vector2.Distance(a1, b1);
                Vector2 m0 = (a0 + b0) * 0.5f, m1 = (a1 + b1) * 0.5f;
                if (d0 > 0.02f && d1 > 0.02f) Model.ZoomAt(Model.Zoom * d1 / d0, m0.x, m0.y);
                Model.PanBy(m1.x - m0.x, m1.y - m0.y);
                m_PrevA = m_Hands[0];
                m_PrevB = m_Hands[1];
            }
        }

        void UpdatePins()
        {
            if (m_PinLocal == null) return;
            var w2l = WindowToWorld.inverse;
            var half = ClipHalfSize;
            for (int i = 0; i < m_Pins.Length; i++)
            {
                var pin = m_Pins[i];
                if (pin == null) continue;
                var p = m_Content.TransformPoint(m_PinLocal[i]);
                pin.position = p;
                var w = w2l.MultiplyPoint3x4(p);
                bool inside = !ClipActive || (Mathf.Abs(w.x) <= half.x - m_PinMargin && Mathf.Abs(w.z) <= half.y - m_PinMargin);
                if (inside && PinFilter != null) inside = PinFilter(pin);
                if (pin.gameObject.activeSelf != inside) pin.gameObject.SetActive(inside);
            }
        }

        void BindKeys()
        {
            Bind(m_KeyZoomIn, ZoomIn);
            Bind(m_KeyZoomOut, ZoomOut);
            Bind(m_KeyLeft, PanLeft);
            Bind(m_KeyRight, PanRight);
            Bind(m_KeyForward, PanForward);
            Bind(m_KeyBack, PanBack);
            Bind(m_KeyReset, ResetView);
        }

        void Bind(MRKey key, System.Action action)
        {
            if (key == null) return;
            key.Place(Vector2.zero, m_KeySize);
            key.SetLabel("", Color.white, 1f);
            key.SetColour(m_KeyColour);
            key.Clicked += action;
        }

        void ComputeBounds(Matrix4x4 w2l, out Vector2 min, out Vector2 max)
        {
            min = new Vector2(float.MaxValue, float.MaxValue);
            max = new Vector2(float.MinValue, float.MinValue);
            foreach (var r in m_Content.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer || !r.enabled) continue;
                var b = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                    var p = w2l.MultiplyPoint3x4(c);
                    min = Vector2.Min(min, new Vector2(p.x, p.z));
                    max = Vector2.Max(max, new Vector2(p.x, p.z));
                }
            }
            if (min.x > max.x) { min = m_ContentMin; max = m_ContentMax; }
        }

        void FillPanel()
        {
            if (m_Panel == null) return;
            m_Panel.SetTitle(m_PanelTitle);
            m_Panel.AddButton("Zoom +", ZoomIn);
            m_Panel.AddButton("Zoom -", ZoomOut);
            // mots plutot que fleches : la police du Kit (Inter) n'a pas les glyphes fleches
            m_Panel.AddButton("Gauche", PanLeft);
            m_Panel.AddButton("Droite", PanRight);
            m_Panel.AddButton("Fond", PanForward);
            m_Panel.AddButton("Devant", PanBack);
            m_Panel.AddButton("Recentrer", ResetView, hot: true);
            m_Panel.SetStatus(() => Model == null ? "" : $"× {Model.Zoom:0.#}");
        }

        // ------------------------------------------------------------------ actions (boutons, UnityEvents)

        public void ZoomIn() { if (m_Ready) Model.ZoomIn(); }
        public void ZoomOut() { if (m_Ready) Model.ZoomOut(); }
        public void PanLeft() { if (m_Ready) Model.Pan(-1, 0); }
        public void PanRight() { if (m_Ready) Model.Pan(1, 0); }
        public void PanForward() { if (m_Ready) Model.Pan(0, 1); }
        public void PanBack() { if (m_Ready) Model.Pan(0, -1); }
        public void ResetView() { if (m_Ready) Model.Reset(); }

        /// <summary>
        /// Centre la carte sur une épingle (POI) au zoom donné : la vue glisse et grossit jusqu'à elle (visite guidée).
        /// Sans effet si l'objet n'est pas une épingle de ce zoom.
        /// </summary>
        public void FocusOnPin(Transform pin, double zoom)
        {
            if (!m_Ready || pin == null || m_PinLocal == null) return;
            int i = System.Array.IndexOf(m_Pins, pin);
            if (i < 0) return;
            var q = m_RestWindowPos + m_RestWindowRot * Vector3.Scale(m_RestScale, m_PinLocal[i]);
            Model.SetZoom(zoom);
            Model.SetFocus(q.x, q.z);
        }

        /// <summary>
        /// Centre la carte sur n'importe quel objet de la maquette au zoom donné (module Content, <c>IBoardFocus</c>).
        /// </summary>
        public void Focus(Transform target, double zoom) => Focus(target, zoom, null, null);

        /// <summary>
        /// Centre la carte sur <paramref name="target"/> et coupe la maquette à la forme de la zone (<see cref="BoardZoneMask"/>,
        /// marge <see cref="m_ZoneMargin"/>) en plus de la fenêtre. Forme nulle : la fenêtre seule.
        /// </summary>
        public void Focus(Transform target, double zoom, Renderer shape, IReadOnlyList<BoxCollider> extensions)
        {
            if (!m_Ready || target == null) return;
            if (shape == null || !m_ZoneMask.Use(m_Content, shape, extensions, m_ZoneMargin, m_ZoneMaskSize, m_ZoneWallTop))
                m_ZoneMask.Clear();
            else if (FrameZone(shape, extensions, out var centre, out var frameZoom))
            {
                // La zone entière dans la fenêtre : ce que la coupe garde est cadré, son bord se voit sur tous les côtés.
                // zoom = multiplicateur du cadrage (Zoom + / −).
                Model.SetZoom(frameZoom * zoom);
                Model.SetFocus(centre.x, centre.y);
                m_FloorTarget = m_FrameFloor;
                return;
            }
            var local = m_Content.InverseTransformPoint(target.position);
            var q = m_RestWindowPos + m_RestWindowRot * Vector3.Scale(m_RestScale, local);
            Model.SetZoom(zoom);
            Model.SetFocus(q.x, q.z);
            m_FloorTarget = 0f;
        }

        float m_FrameFloor;

        /// <summary>
        /// Cadrage d'une zone : centre (repère fenêtre, au repos) et zoom qui fait tenir la forme et ses extensions dans la
        /// fenêtre, à <see cref="m_ZoneFill"/> près.
        /// </summary>
        bool FrameZone(Renderer shape, IReadOnlyList<BoxCollider> extensions, out Vector2 centre, out double zoom)
        {
            var lo = new Vector2(float.MaxValue, float.MaxValue);
            var hi = new Vector2(float.MinValue, float.MinValue);
            void Grow(Vector3 world)
            {
                var local = m_Content.InverseTransformPoint(world);
                var q = m_RestWindowPos + m_RestWindowRot * Vector3.Scale(m_RestScale, local);
                lo = Vector2.Min(lo, new Vector2(q.x, q.z));
                hi = Vector2.Max(hi, new Vector2(q.x, q.z));
            }
            var lb = shape.localBounds;
            for (var i = 0; i < 8; i++)
                Grow(shape.localToWorldMatrix.MultiplyPoint3x4(lb.center + Vector3.Scale(lb.extents,
                    new Vector3(i % 2 == 0 ? -1 : 1, i / 2 % 2 == 0 ? -1 : 1, i < 4 ? -1 : 1))));
            if (extensions != null)
                foreach (var box in extensions)
                {
                    if (box == null) continue;
                    var m = box.transform.localToWorldMatrix;
                    for (var i = 0; i < 8; i++)
                        Grow(m.MultiplyPoint3x4(box.center + Vector3.Scale(box.size * 0.5f,
                            new Vector3(i % 2 == 0 ? -1 : 1, i / 2 % 2 == 0 ? -1 : 1, i < 4 ? -1 : 1))));
                }
            centre = (lo + hi) * 0.5f;
            // Sol de la zone = bas de sa forme (pas des extensions) : grossi, il reste sur la table au lieu de monter.
            var fb = shape.bounds;
            var fl = m_Content.InverseTransformPoint(new Vector3(fb.center.x, fb.min.y, fb.center.z));
            m_FrameFloor = (m_RestWindowPos + m_RestWindowRot * Vector3.Scale(m_RestScale, fl)).y;
            var half = (hi - lo) * 0.5f;
            zoom = 1;
            if (half.x < 1e-5f || half.y < 1e-5f) return false;
            zoom = Mathf.Min(m_HalfSize.x / half.x, m_HalfSize.y / half.y) * m_ZoneFill;
            return true;
        }

        /// <summary>Vue d'ensemble (<c>IBoardFocus</c>).</summary>
        public void ResetFocus()
        {
            m_ZoneMask.Clear();
            ResetView();
        }

        // ------------------------------------------------------------------ animation + découpe

        void LateUpdate()
        {
            if (!m_Ready) return;
            UpdateGrab();
            // pendant qu'on tient la maquette : pas de lissage, elle colle à la main
            float k = m_Manipulating ? 1f : 1f - Mathf.Exp(-m_Sharpness * Time.unscaledDeltaTime);
            // zoom interpolé en logarithme : vitesse perçue constante
            m_Zoom = Mathf.Exp(Mathf.Lerp(Mathf.Log(m_Zoom), Mathf.Log((float)Model.Zoom), k));
            m_Focus = Vector2.Lerp(m_Focus, new Vector2((float)Model.FocusX, (float)Model.FocusZ), k);
            m_Floor = Mathf.Lerp(m_Floor, Model.Zoom > 1.0001 ? m_FloorTarget : 0f, k);
            Apply(m_Zoom, m_Focus);

            bool clip = !m_ClipOnlyWhenZoomed || m_Zoom > 1.0005f;
            ClipActive = clip;
            Shader.SetGlobalFloat(k_ClipOn, clip ? 1f : 0f);
            if (clip)
            {
                var s = Matrix4x4.Scale(new Vector3(1f / Mathf.Max(1e-4f, m_HalfSize.x + m_ClipMargin), 1f / m_ClipBottom,
                                                    1f / Mathf.Max(1e-4f, m_HalfSize.y + m_ClipMargin)));
                Shader.SetGlobalMatrix(k_Clip, s * WindowToWorld.inverse);
            }
            m_ZoneMask.Refresh();
            UpdatePins();
        }

        void Apply(float zoom, Vector2 focus)
        {
            var q = new Vector3((m_RestWindowPos.x - focus.x) * zoom, (m_RestWindowPos.y - m_Floor) * zoom, (m_RestWindowPos.z - focus.y) * zoom);
            m_Content.SetPositionAndRotation(WindowToWorld.MultiplyPoint3x4(q), m_Window.rotation * m_RestWindowRot);
            m_Content.localScale = m_RestScale * zoom;
        }

        void OnDisable()
        {
            ClipActive = false;
            Shader.SetGlobalFloat(k_ClipOn, 0f);
            m_ZoneMask.Clear();
            if (!m_Ready || m_Content == null || m_Window == null) return;
            m_Zoom = 1f; m_Focus = Vector2.zero; m_Floor = m_FloorTarget = 0f;
            Apply(1f, Vector2.zero);
            Model.Reset();
            UpdatePins();
            foreach (var pin in m_Pins) if (pin != null) pin.gameObject.SetActive(true);
        }

        void OnDestroy() => m_ZoneMask.Dispose();

        void OnEnable()
        {
            if (m_Ready) Model.Reset();
        }

        void OnDrawGizmosSelected()
        {
            if (m_Window == null) return;
            Gizmos.matrix = Matrix4x4.TRS(m_Window.position, m_Window.rotation, Vector3.one);
            Gizmos.color = new Color(0.2f, 0.9f, 0.85f, 0.9f);
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(m_HalfSize.x * 2f, 0.002f, m_HalfSize.y * 2f));
        }
    }
}
