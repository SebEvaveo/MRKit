using System.Collections.Generic;
using Evaveo.MRKit.UI;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Desktop
{
    /// <summary>
    /// Écran plat (PC, navigateur, téléphone en paysage) : chaque panneau du Kit (un <see cref="UIDocument"/> monde)
    /// devient un panneau à plat. Son document passe sur un panneau d'écran, ses touches 3D (<see cref="MRKeyLayer"/>),
    /// sa poignée et ses colliders sont coupés, et il est posé selon son <see cref="MRPanelLayout"/> — donnée de l'XP,
    /// une place pour l'écran et, si l'XP le veut, une pour le téléphone : colonne gauche ou droite, position libre
    /// (réduit pour tenir), plein écran sur fond assombri, ou caché. Sur téléphone, tout reste dans la zone sûre
    /// (<see cref="Screen.safeArea"/>). Pendant une vidéo 360, tout est caché sauf un bouton « Quitter » en bas
    /// (<see cref="IImmersiveView.RequestQuit"/>). Les panneaux créés plus tard (tutoriel, popups) sont repris par un
    /// balayage périodique. Rien n'est construit pour le casque.
    /// </summary>
    public sealed class DesktopScreenUI : MonoBehaviour
    {
        [SerializeField, Tooltip("Screen-space panel settings for the flat panels (Kit DesktopPanelSettings: same theme " +
                                 "as the headset panels, Screen Space Overlay, constant pixel size).")]
        PanelSettings m_ScreenPanel;

        [SerializeField, Tooltip("Place d'un panneau sans MRPanelLayout (l'XP n'a rien dit) : signalé dans la console, à " +
                                 "corriger dans l'XP.")]
        MRScreenSlot m_DefaultSlot = MRScreenSlot.Right;

        [SerializeField, Range(0.1f, 0.5f), Tooltip("Width of a side column, as a share of the screen width.")]
        float m_ColumnWidth = 0.27f;

        [SerializeField, Min(100f), Tooltip("Width a side panel is laid out at, in pixels, before being scaled to its " +
                                            "column: its rows of buttons wrap to it (a wide headset panel becomes a tall one).")]
        float m_SideLayoutWidth = 560f;

        [SerializeField, Min(0f), Tooltip("Height kept free at the bottom of the screen for the bottom-bar buttons, in pixels " +
                                          "(only while the bar has some).")]
        float m_BarReserve = 110f;

        [SerializeField, Min(0f), Tooltip("Space between the panels and the screen edges, in pixels.")]
        float m_Margin = 16f;

        [SerializeField, Min(0f), Tooltip("Space between two panels of a column, in pixels.")]
        float m_Gap = 12f;

        [SerializeField, Min(0.1f), Tooltip("Largest zoom of a side panel (1 = the panel's own size in pixels).")]
        float m_MaxScale = 1.4f;

        [SerializeField, Range(0.5f, 1f), Tooltip("Share of the screen a fullscreen panel fills (on its tighter side).")]
        float m_FullscreenFill = 0.94f;

        [SerializeField, Tooltip("Colour over the scene behind a fullscreen panel.")]
        Color m_Backdrop = new(0.04f, 0.05f, 0.07f, 1f);

        [SerializeField, Tooltip("Colour over the scene behind a fullscreen panel on a phone: see-through, the camera image " +
                                 "stays visible behind the Hub's library.")]
        Color m_PhoneBackdrop = new(0.04f, 0.05f, 0.07f, 0.45f);

        [SerializeField, Tooltip("Label of the button that leaves a 360 video.")]
        string m_QuitLabel = "Quitter";

        [SerializeField, Min(0.05f), Tooltip("Seconds between two scans for new panels.")]
        float m_ScanInterval = 0.5f;

        const float k_FullscreenOrder = 60f;
        const float k_OverlayOrder = 100f;

        sealed class Docked
        {
            public UIDocument Doc;
            public MRPanelLayout Layout;
            public float Order;
            public bool Warned;
        }

        readonly List<Docked> m_Docked = new();
        readonly HashSet<UIDocument> m_Known = new();
        readonly List<Docked> m_Column = new();
        readonly Dictionary<ThemeStyleSheet, PanelSettings> m_ByTheme = new();
        UIDocument m_OverlayDoc;
        VisualElement m_BackdropElement;
        Button m_Quit;
        VisualElement m_ActionBar;
        int m_ShownActions = -1;

        /// <summary>Buttons of the bottom bar asked by the XPs (owner, label, click), shown outside a 360 video.</summary>
        static readonly List<(object Owner, string Label, System.Action Click)> s_Actions = new();
        static int s_ActionsVersion;
        bool m_HubAction;

        /// <summary>
        /// Puts buttons in the bottom bar of the browser variant, replacing those of <paramref name="owner"/> (e.g. an XP's
        /// « Info » that opens a panel kept closed). No-op outside desktop mode.
        /// </summary>
        public static void SetActions(object owner, params (string Label, System.Action Click)[] actions)
        {
            if (!DesktopMode.FlatScreen)
                return;
            s_Actions.RemoveAll(a => a.Owner == owner);
            foreach (var a in actions)
                s_Actions.Add((owner, a.Label, a.Click));
            s_ActionsVersion++;
        }

        /// <summary>Removes the bottom-bar buttons of <paramref name="owner"/>.</summary>
        public static void ClearActions(object owner)
        {
            if (s_Actions.RemoveAll(a => a.Owner == owner) > 0)
                s_ActionsVersion++;
        }
        IImmersiveView m_Video360;
        float m_NextScan;

        static DesktopScreenUI s_Instance;
        static readonly HashSet<UIDocument> s_Ignored = new();

        /// <summary>Un écran déjà à plat qui garde sa propre mise en page (ex. l'accompagnement du téléphone) : jamais rangé.</summary>
        public static void Ignore(UIDocument doc)
        {
            if (doc != null)
                s_Ignored.Add(doc);
        }

        /// <summary>True when the screen point (pixels, origin bottom-left like the mouse) is over a flat panel.</summary>
        public static bool IsOverUI(Vector2 screen)
        {
            if (s_Instance == null)
                return false;
            foreach (var d in s_Instance.m_Docked)
                if (Over(Root(d)?.panel, screen))
                    return true;
            return s_Instance.m_OverlayDoc != null && Over(s_Instance.m_OverlayDoc.rootVisualElement?.panel, screen);
        }

        static bool Over(IPanel panel, Vector2 screen)
        {
            if (panel == null)
                return false;
            var position = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(screen.x, Screen.height - screen.y));
            var picked = panel.Pick(position);
            return picked != null && picked != panel.visualTree;
        }

        void OnEnable() => s_Instance = this;

        void OnDisable()
        {
            if (s_Instance == this)
                s_Instance = null;
        }

        void Update()
        {
            if (!DesktopMode.FlatScreen)
                return;
            if (Time.unscaledTime >= m_NextScan)
            {
                m_NextScan = Time.unscaledTime + m_ScanInterval;
                Scan();
            }
        }

        void LateUpdate()
        {
            if (!DesktopMode.FlatScreen || m_OverlayDoc == null)
                return;
            var tree = m_OverlayDoc.rootVisualElement?.panel?.visualTree;
            if (tree == null)
                return;
            var width = tree.layout.width;
            var height = tree.layout.height;
            if (float.IsNaN(width) || width <= 0f)
                return;

            var immersed = (m_Video360 as Object) != null && m_Video360.IsOpen;
            var full = height;
            if (s_Actions.Count > 0 && !immersed)
            {
                // Panels stay above the bottom bar: its real top (last frame's layout, same pixels in every screen
                // panel), never less than the inspector's reserve.
                var reserve = m_BarReserve;
                var bar = m_ActionBar.parent;
                if (bar != null && m_ActionBar.childCount > 0 && !float.IsNaN(bar.worldBound.yMin) && bar.worldBound.height > 1f)
                    reserve = Mathf.Max(reserve, full - bar.worldBound.yMin + m_Gap);
                height = Mathf.Max(100f, full - reserve);
            }
            var area = Usable(width, height, full);
            var anyFullscreen = false;
            m_Docked.RemoveAll(d => d.Doc == null);
            m_Known.RemoveWhere(doc => doc == null);
            LayColumn(MRScreenSlot.Left, area, immersed);
            LayColumn(MRScreenSlot.Right, area, immersed);
            LayFree(area, immersed);
            foreach (var d in m_Docked)
            {
                var root = Root(d);
                if (root == null)
                    continue;
                var slot = SlotOf(d);
                if (slot == MRScreenSlot.Hidden || immersed)
                    root.style.display = DisplayStyle.None;
                else if (slot == MRScreenSlot.Fullscreen)
                {
                    root.style.display = DisplayStyle.Flex;
                    var p = d.Layout != null ? d.Layout.Current : null;
                    Reflow(root, p != null && p.LayoutWidth > 0f ? p.LayoutWidth : -1f);
                    d.Doc.sortingOrder = k_FullscreenOrder;
                    var size = NaturalSize(root);
                    if (size.x <= 0f)
                        continue;
                    var scale = Mathf.Min(area.width * m_FullscreenFill / size.x, area.height * m_FullscreenFill / size.y);
                    var x = area.x + (area.width - size.x * scale) * 0.5f;
                    var y = area.y + (area.height - size.y * scale) * 0.5f;
                    Place(root, x, y, scale);
                    // The backdrop goes behind the panel, in its own tree (same panel, same sorting), covering the screen.
                    if (m_BackdropElement.parent != root)
                        root.Insert(0, m_BackdropElement);
                    m_BackdropElement.style.left = -x / scale;
                    m_BackdropElement.style.top = -y / scale;
                    m_BackdropElement.style.width = width / scale;
                    m_BackdropElement.style.height = full / scale;
                    anyFullscreen = true;
                }
                else
                    d.Doc.sortingOrder = d.Order;
            }
            if (!anyFullscreen || immersed)
                m_BackdropElement.RemoveFromHierarchy();
            m_Quit.style.display = immersed ? DisplayStyle.Flex : DisplayStyle.None;
            if (m_ShownActions != s_ActionsVersion)
                RebuildActions();
            m_ActionBar.style.display = immersed ? DisplayStyle.None : DisplayStyle.Flex;
        }

        /// <summary>
        /// Zone où poser les panneaux, en pixels du panneau d'écran (y vers le bas) : l'écran moins la zone non sûre
        /// (encoche, coins arrondis du téléphone) et moins la barre du bas (<paramref name="height"/> l'a déjà retirée de
        /// <paramref name="full"/>).
        /// </summary>
        static Rect Usable(float width, float height, float full)
        {
            var safe = Screen.safeArea;
            if (Screen.width <= 0 || Screen.height <= 0 || safe.width <= 0f || safe.height <= 0f)
                return new Rect(0f, 0f, width, height);
            var sx = width / Screen.width;
            var sy = full / Screen.height;
            var left = safe.xMin * sx;
            var right = (Screen.width - safe.xMax) * sx;
            var top = (Screen.height - safe.yMax) * sy;
            var bottom = safe.yMin * sy;
            var usableBottom = Mathf.Min(height, full - bottom);
            return new Rect(left, top, Mathf.Max(100f, width - left - right), Mathf.Max(100f, usableBottom - top));
        }

        void LayColumn(MRScreenSlot slot, Rect area, bool immersed)
        {
            m_Column.Clear();
            foreach (var d in m_Docked)
            {
                var root = Root(d);
                if (root != null && SlotOf(d) == slot)
                {
                    root.style.display = immersed ? DisplayStyle.None : DisplayStyle.Flex;
                    var p = d.Layout != null ? d.Layout.Current : null;
                    Reflow(root, p != null && p.LayoutWidth > 0f ? p.LayoutWidth : m_SideLayoutWidth);
                    if (!immersed && NaturalSize(root).x > 0f)
                        m_Column.Add(d);
                }
            }
            if (m_Column.Count == 0)
                return;
            m_Column.Sort((a, b) => OrderOf(a).CompareTo(OrderOf(b)));

            var columnWidth = area.width * m_ColumnWidth;
            var totalHeight = 0f;
            var scale = m_MaxScale;
            foreach (var d in m_Column)
            {
                var size = NaturalSize(Root(d));
                totalHeight += size.y;
                scale = Mathf.Min(scale, columnWidth / size.x);
            }
            var room = area.height - 2f * m_Margin - m_Gap * (m_Column.Count - 1);
            if (totalHeight * scale > room)
                scale = room / totalHeight;

            var y = area.y + m_Margin;
            foreach (var d in m_Column)
            {
                var root = Root(d);
                var size = NaturalSize(root);
                var x = slot == MRScreenSlot.Left ? area.x + m_Margin : area.xMax - m_Margin - size.x * scale;
                Place(root, x, y, scale);
                y += size.y * scale + m_Gap;
            }
        }

        static int OrderOf(Docked d) => d.Layout != null ? d.Layout.Current.Order : 0;

        /// <summary>
        /// Panneaux en <see cref="MRScreenSlot.Free"/> : chacun où son <see cref="MRPanelLayout"/> le dit (donnée de l'XP :
        /// ancre, pivot, décalage, plus grande part de l'écran), réduit pour tenir, gardé dans les marges et la zone sûre.
        /// </summary>
        void LayFree(Rect area, bool immersed)
        {
            foreach (var d in m_Docked)
            {
                var root = Root(d);
                if (root == null || SlotOf(d) != MRScreenSlot.Free || d.Layout == null)
                    continue;
                root.style.display = immersed ? DisplayStyle.None : DisplayStyle.Flex;
                if (immersed)
                    continue;
                var p = d.Layout.Current;
                Reflow(root, p.LayoutWidth > 0f ? p.LayoutWidth : -1f);
                var size = NaturalSize(root);
                if (size.x <= 0f)
                    continue;
                var max = p.MaxScreenSize;
                var scale = Mathf.Min(m_MaxScale, area.width * Mathf.Max(0.05f, max.x) / size.x, area.height * Mathf.Max(0.05f, max.y) / size.y);
                var w = size.x * scale;
                var h = size.y * scale;
                // Écran : y vers le bas dans UI Toolkit ; la donnée est y vers le haut (0 = bas).
                var x = area.x + p.ScreenAnchor.x * area.width - p.Pivot.x * w + p.Offset.x;
                var y = area.y + (1f - p.ScreenAnchor.y) * area.height - (1f - p.Pivot.y) * h - p.Offset.y;
                x = Mathf.Clamp(x, area.x + m_Margin, Mathf.Max(area.x + m_Margin, area.xMax - m_Margin - w));
                y = Mathf.Clamp(y, area.y + m_Margin, Mathf.Max(area.y + m_Margin, area.yMax - m_Margin - h));
                Place(root, x, y, scale);
            }
        }

        MRScreenSlot SlotOf(Docked d)
        {
            if (d.Layout == null)
                d.Doc.TryGetComponent(out d.Layout);
            if (d.Layout != null) return d.Layout.SlotNow;
            // Pupitre « Retour au Hub » : sur écran, un grand cadre vide pour un bouton ; l'action passe dans la barre du
            // bas (Update), le panneau est caché (Hub PC, 2026-12-09).
            if (d.Doc.transform.root.name == Evaveo.MRKit.Flow.XpHub.PanelName) return MRScreenSlot.Hidden;
            // La place d'un panneau est une donnée de l'XP (MRPanelLayout sur son document) : sans elle, place par défaut,
            // signalée une fois pour que l'XP la donne.
            if (!d.Warned)
            {
                d.Warned = true;
                Debug.LogWarning($"[MRKit] Panneau « {d.Doc.transform.root.name}/{d.Doc.name} » sans placement écran " +
                                 $"(MRPanelLayout) : rangé en {m_DefaultSlot}. À donner par l'XP.", d.Doc);
            }
            return m_DefaultSlot;
        }

        static VisualElement Root(Docked d) =>
            d.Doc != null && d.Doc.isActiveAndEnabled && d.Doc.rootVisualElement?.panel != null ? d.Doc.rootVisualElement : null;

        /// <summary>The panel's own size (before the zoom this class gives it).</summary>
        static Vector2 NaturalSize(VisualElement root)
        {
            var r = root.layout;
            return float.IsNaN(r.width) || r.width <= 1f || r.height <= 1f ? Vector2.zero : new Vector2(r.width, r.height);
        }

        /// <summary>Lays the panel out at <paramref name="width"/> pixels (its own width when negative).</summary>
        static void Reflow(VisualElement root, float width)
        {
            var fixedWidth = width > 0f;
            for (var i = 0; i < root.childCount; i++)
            {
                var child = root[i];
                if (child.name == "desktop-backdrop")
                    continue;
                child.style.width = fixedWidth ? new StyleLength(new Length(100f, LengthUnit.Percent)) : StyleKeyword.Null;
                child.style.maxWidth = fixedWidth ? new StyleLength(StyleKeyword.None) : StyleKeyword.Null;
            }
            root.userData = fixedWidth ? width : null;
        }

        static void Place(VisualElement root, float x, float y, float scale)
        {
            root.style.position = Position.Absolute;
            root.style.right = StyleKeyword.Auto;
            root.style.bottom = StyleKeyword.Auto;
            if (root.userData is float w) root.style.width = w;
            else root.style.width = StyleKeyword.Auto;
            root.style.height = StyleKeyword.Auto;
            root.style.left = x;
            root.style.top = y;
            root.style.transformOrigin = new TransformOrigin(0f, 0f);
            var grab = root.Q("grab-row");   // the headset grab bar: nothing to grab on a screen
            if (grab != null)
                grab.style.display = DisplayStyle.None;
            root.style.scale = new Scale(new Vector3(scale, scale, 1f));
        }

        void Scan()
        {
            // Retour au Hub dans la barre du bas tant qu'une XP ouverte depuis le Hub est là.
            var hub = Evaveo.MRKit.Flow.XpHub.CanReturn;
            if (hub != m_HubAction)
            {
                m_HubAction = hub;
                if (hub) SetActions(typeof(Evaveo.MRKit.Flow.XpHub), (Evaveo.MRKit.Flow.XpHub.ReturnLabel, Evaveo.MRKit.Flow.XpHub.Return));
                else ClearActions(typeof(Evaveo.MRKit.Flow.XpHub));
            }
            if ((m_Video360 as Object) == null)
                m_Video360 = FindImmersiveView();
            foreach (var doc in FindObjectsByType<UIDocument>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (doc == m_OverlayDoc || m_Known.Contains(doc) || s_Ignored.Contains(doc))
                    continue;
                if (m_ScreenPanel == null)
                {
                    Debug.LogError("DesktopScreenUI: no screen panel settings (Kit DesktopPanelSettings).", this);
                    enabled = false;
                    return;
                }
                m_Known.Add(doc);
                EnsureOverlay();
                Convert(doc);
            }
        }

        void Convert(UIDocument doc)
        {
            var d = new Docked { Doc = doc, Order = doc.sortingOrder };
            doc.TryGetComponent(out d.Layout);
            doc.panelSettings = ScreenFor(doc.panelSettings);

            if (doc.TryGetComponent<MRKeyLayer>(out var keys))
            {
                keys.enabled = false;
                // The key layer hid the flat buttons (invisible, not pickable): they are the buttons now.
                doc.rootVisualElement?.Query<Button>().ForEach(b =>
                {
                    b.style.opacity = StyleKeyword.Null;
                    Pickable(b);
                });
            }
            if (doc.TryGetComponent<MRButtonPanel>(out var buttons))
                buttons.Follow = false;

            // Handle bar, depth quad, colliders of the 3D panel: nothing of it stays in the scene.
            var holder = MRGrabbablePanel.RootOf(doc);
            foreach (var fit in holder.GetComponentsInChildren<MRPanelColliders>(true))
                fit.enabled = false;   // Would switch back on a collider it had switched off itself.
            foreach (var r in holder.GetComponentsInChildren<Renderer>(true))
                if (!r.GetType().Name.Contains("UIRenderer"))
                    r.enabled = false;
            foreach (var c in holder.GetComponentsInChildren<Collider>(true))
                c.enabled = false;
            m_Docked.Add(d);
        }

        /// <summary>
        /// The screen panel for a headset panel: the Kit's screen settings with that panel's theme (an XP may have its
        /// own). Panels of one theme share one screen panel (one panel = one picking and sorting space).
        /// </summary>
        PanelSettings ScreenFor(PanelSettings source)
        {
            // Le thème de la fiche (MRThemes.Current) prime : une seule source de vérité pour tous les panneaux de l'XP.
            var theme = Evaveo.MRKit.UI.MRThemes.Current != null ? Evaveo.MRKit.UI.MRThemes.Current
                : source != null ? source.themeStyleSheet : null;
            if (theme == null || theme == m_ScreenPanel.themeStyleSheet)
                return m_ScreenPanel;
            if (!m_ByTheme.TryGetValue(theme, out var settings))
            {
                settings = Instantiate(m_ScreenPanel);
                settings.name = $"{m_ScreenPanel.name} ({theme.name})";
                settings.themeStyleSheet = theme;
                settings.sortingOrder = m_ScreenPanel.sortingOrder - 1;   // the Kit overlay (« Quitter ») stays on top
                m_ByTheme[theme] = settings;
            }
            return settings;
        }

        static void Pickable(VisualElement element)
        {
            element.pickingMode = PickingMode.Position;
            for (var i = 0; i < element.childCount; i++)
                Pickable(element[i]);
        }


        void EnsureOverlay()
        {
            if (m_OverlayDoc != null)
                return;
            m_BackdropElement = new VisualElement { name = "desktop-backdrop" };
            m_BackdropElement.style.position = Position.Absolute;
            m_BackdropElement.style.left = 0;
            m_BackdropElement.style.top = 0;
            m_BackdropElement.style.backgroundColor = Evaveo.MRKit.Phone.PhoneMode.Active ? m_PhoneBackdrop : m_Backdrop;

            m_OverlayDoc = NewDocument("Desktop Overlay", k_OverlayOrder);
            var root = m_OverlayDoc.rootVisualElement;
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.style.position = Position.Absolute;
            bar.style.left = 0;
            bar.style.right = 0;
            bar.style.bottom = m_Margin * 2f;
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.justifyContent = Justify.Center;
            m_Quit = new Button(() =>
            {
                if ((m_Video360 as Object) != null)
                    m_Video360.RequestQuit();
            }) { text = m_QuitLabel };
            m_Quit.AddToClassList("mr-button");
            m_Quit.AddToClassList("mr-button--primary");
            m_Quit.style.paddingLeft = 32;
            m_Quit.style.paddingRight = 32;
            m_Quit.style.paddingTop = 12;
            m_Quit.style.paddingBottom = 12;
            m_Quit.style.height = StyleKeyword.Auto;
            m_Quit.style.minWidth = 0;
            m_Quit.style.fontSize = 18;
            m_Quit.style.display = DisplayStyle.None;
            bar.Add(m_Quit);
            m_ActionBar = new VisualElement { pickingMode = PickingMode.Ignore };
            m_ActionBar.style.flexDirection = FlexDirection.Row;
            bar.Add(m_ActionBar);
            root.Add(bar);
        }

        void RebuildActions()
        {
            m_ShownActions = s_ActionsVersion;
            m_ActionBar.Clear();
            foreach (var a in s_Actions)
            {
                var click = a.Click;
                m_ActionBar.Add(BarButton(a.Label, () => click?.Invoke()));
            }
        }

        Button BarButton(string label, System.Action click)
        {
            var b = new Button(click) { text = label };
            b.AddToClassList("mr-button");
            b.AddToClassList("mr-button--primary");
            b.style.paddingLeft = 32;
            b.style.paddingRight = 32;
            b.style.paddingTop = 12;
            b.style.paddingBottom = 12;
            b.style.height = StyleKeyword.Auto;
            b.style.minWidth = 0;
            b.style.fontSize = 18;
            b.style.marginLeft = 8;
            b.style.marginRight = 8;
            return b;
        }

        UIDocument NewDocument(string name, float order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = m_ScreenPanel;
            doc.sortingOrder = order;
            var root = doc.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            root.style.position = Position.Absolute;
            root.style.left = 0;
            root.style.top = 0;
            root.style.right = 0;
            root.style.bottom = 0;
            return doc;
        }

        /// <summary>Premier MonoBehaviour de la scène (inactifs compris) qui est une vue immersive.</summary>
        static IImmersiveView FindImmersiveView()
        {
            foreach (var b in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (b is IImmersiveView view) return view;
            return null;
        }
    }
}
