using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Keeps a world-space panel's colliders on what is drawn, whatever changes its size: the body collider (on the
    /// <see cref="UIDocument"/>) covers the card (element <see cref="m_CardName"/>, else the whole document), the handle
    /// collider covers the grab row (element <see cref="m_HandleRowName"/>), <see cref="m_HandleWidthPx"/> wide.
    /// <para>
    /// Checked every frame after layout (<c>LateUpdate</c>), written only when the card or the row moved: a content
    /// change, a <c>Dynamic</c> document, a screen shown in the panel, a hidden row… nothing needs to call it. A world-space
    /// panel's <see cref="VisualElement.worldBound"/> is already in the document's local space (1 unit = 1 / pixels per
    /// unit, y up, centred on the pivot): the rects are used as they are, converted only to each collider's transform.
    /// </para>
    /// <para>
    /// Depth (z centre and thickness) stays as authored in the prefab: the Kit puts the body behind the panel's plane so
    /// that nothing stands in front of the 3D keys. A hidden card or row switches its collider off; only colliders this
    /// component switched off are switched back on (the desktop mode switches them all off and this component too).
    /// </para>
    /// <para>
    /// Also runs outside Play (2026-11-25) : in the Scene view and in Prefab mode the colliders follow the layout too,
    /// and the fitted values are recorded on the object (prefab asset or scene instance), so what is saved and what is
    /// drawn always match. Outside Play a collider is only resized, never switched on or off.
    /// </para>
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(UIDocument))]
    [DefaultExecutionOrder(100)]
    public sealed class MRPanelColliders : MonoBehaviour
    {
        [Tooltip("Collider of the panel's body. Empty = the BoxCollider on this GameObject.")]
        [SerializeField]
        BoxCollider m_Body;

        [Tooltip("Collider of the grab handle. Empty = the other BoxCollider of the grabbable panel (child « Handle »).")]
        [SerializeField]
        BoxCollider m_Handle;

        [Tooltip("Name of the visible card in the layout (Kit layouts: « panel »). Not found = the whole document.")]
        [SerializeField]
        string m_CardName = "panel";

        /// <summary>Classe d'une carte qui prend la hauteur de son contenu, même sous la hauteur d'origine (fiche texte seule).</summary>
        public const string FitClass = "mr-panel--fit";

        [Tooltip("Name of the grab row in the layout (Kit layouts: « grab-row »).")]
        [SerializeField]
        string m_HandleRowName = "grab-row";

        [Tooltip("Width of the handle collider, in panel pixels (the bar is 360 px, 460 px when lit).")]
        [SerializeField, Min(0f)]
        float m_HandleWidthPx = 500f;

        [Tooltip("In Play, a Fixed-size document grows taller when its content no longer fits in the card (longer texts, " +
                 "more buttons…) and comes back down to its authored height when the content shrinks: the content never " +
                 "spills over the grab bar. Width is kept. A Dynamic document already follows its content.")]
        [SerializeField]
        bool m_GrowWithContent = true;

        UIDocument m_Document;
        float m_AuthoredHeight = -1f;   // the Fixed height set by the prefab / the XP: the minimum
        float m_WrittenHeight = -1f;    // the last height written here, to tell it from a height set by someone else
        float m_AuthoredWidth = -1f;
        VisualElement m_StyledCard;     // the card whose flex-grow / min-height this component set
        readonly System.Collections.Generic.Stack<VisualElement> m_Walk = new();
        bool m_Grew;                    // the last frame raised the height…
        float m_GrewFor;                // …for this many missing pixels
        bool m_Stuck;                   // growing did not help: stopped for this content
        float m_StuckOverflow;
        int m_Signature;                // what the card holds (texts, shown elements), to see it change
        Rect m_LastBody = Rect.zero;
        Rect m_LastHandle = Rect.zero;
        // What is fitted: the serialized fields if set, else what Resolve found. Kept apart from the serialized fields
        // so that resolving outside Play never writes references into the prefab or the scene.
        BoxCollider m_BodyBox;
        BoxCollider m_HandleBox;
        bool m_BodyOffByMe;
        bool m_HandleOffByMe;
        bool m_Resolved;

        /// <summary>The body collider being fitted (null if the panel has none).</summary>
        public BoxCollider Body => m_BodyBox;

        /// <summary>The handle collider being fitted (null if the panel has none).</summary>
        public BoxCollider Handle => m_HandleBox;

        void Awake()
        {
            m_Document = GetComponent<UIDocument>();
            Resolve();
        }

        void OnEnable()
        {
            m_LastBody = Rect.zero;
            m_LastHandle = Rect.zero;
#if UNITY_EDITOR
            // Outside Play, LateUpdate only runs when the scene changes: a layout edited in UI Builder, a stylesheet or a
            // panel setting would leave the colliders behind. The editor tick checks every frame (rects compared, cheap).
            if (!Application.isPlaying)
                UnityEditor.EditorApplication.update += EditorTick;
#endif
        }

        void OnDisable()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.update -= EditorTick;
#endif
        }

#if UNITY_EDITOR
        void EditorTick()
        {
            if (this == null || Application.isPlaying)
            {
                UnityEditor.EditorApplication.update -= EditorTick;
                return;
            }
            FitColliders(false);
        }
#endif

        void LateUpdate()
        {
            if (!Application.isPlaying)
                return;
            FitHeightToContent();
            FitColliders(false);
        }

        /// <summary>
        /// Fixed-size document: the card takes the height of its content (never less than the authored layout: its
        /// minimum is the authored document height minus the grab row), and the document takes card + row. Longer texts
        /// or more buttons make the panel taller, shorter content brings it back to its authored height, in one layout,
        /// and the grab row always sits right under the whole content. Width is kept. A Dynamic document (e.g.
        /// <c>MRButtonPanel.ShowScreen</c>) already sizes itself: the card is then left as that code set it.
        /// </summary>
        void FitHeightToContent()
        {
            if (!m_GrowWithContent || m_Document == null)
                return;
            var root = m_Document.rootVisualElement;
            if (root == null || root.panel == null || !(root.layout.height > 0f))
                return;
            var card = Shallowest(root, m_CardName);
            if (card == null)
                return;
            if (m_Document.worldSpaceSizeMode != UIDocument.WorldSpaceSizeMode.Fixed)
            {
                if (m_StyledCard == card)
                {
                    card.style.minHeight = StyleKeyword.Null;   // the Dynamic layout must be free to shrink
                    m_StyledCard = null;
                }
                return;
            }
            if (!Shown(card))
                return;
            var size = m_Document.worldSpaceSize;
            // A height set by the prefab, the XP or other code (not by us) is the new minimum.
            if (m_AuthoredHeight < 0f || Mathf.Abs(size.y - m_WrittenHeight) > 0.5f || Mathf.Abs(size.x - m_AuthoredWidth) > 0.5f)
            {
                // New size from outside: it is the new minimum, and everything is measured again from it.
                m_AuthoredHeight = size.y;
                m_AuthoredWidth = size.x;
                m_WrittenHeight = size.y;
                m_Signature = 0;
                m_Stuck = false;
                m_Grew = false;
            }
            // Judge only a layout made at the current size (a size just written is laid out a frame later; texts
            // measured at the old width would ask for a height they do not need).
            if (Mathf.Abs(root.layout.height - size.y) > 0.5f || Mathf.Abs(root.layout.width - size.x) > 0.5f)
                return;

            // The card is not stretched (no flex-grow: a stretched card hides how short its content is); it may still
            // be squeezed, so that pictures keep fitting the card as authored. What does not fit any more is measured
            // below (ContentOverflowPx) and makes the document taller.
            if (card.style.flexGrow.keyword != StyleKeyword.Undefined || card.style.flexGrow.value != 0f)
                card.style.flexGrow = 0f;
            m_StyledCard = card;

            // Height of what is laid out under the root, and how much of it is not the card (grab row, margins…).
            var needed = 0f;
            for (var i = 0; i < root.hierarchy.childCount; i++)
            {
                var child = root.hierarchy[i];
                if (child.resolvedStyle.display == DisplayStyle.None || child.resolvedStyle.position == Position.Absolute)
                    continue;
                needed = Mathf.Max(needed, child.layout.yMax + child.resolvedStyle.marginBottom);
            }
            var rs = root.resolvedStyle;
            needed += rs.paddingBottom + rs.borderBottomWidth;
            var cs = card.resolvedStyle;
            var others = needed - (card.layout.height + cs.marginTop + cs.marginBottom);
            if (float.IsNaN(needed) || float.IsNaN(others))
                return;

            var fit = card.ClassListContains(FitClass);
            var minCard = fit ? 0f : Mathf.Max(0f, m_AuthoredHeight - others);
            if (Mathf.Abs(card.resolvedStyle.minHeight.value - minCard) > 0.5f ||
                card.style.minHeight.keyword != StyleKeyword.Undefined)
                card.style.minHeight = minCard;

            // needed = card + row as laid out (less than the document when the content left room: it shrinks back);
            // overflow = what the squeezed card no longer holds (more is needed: it grows).
            var overflow = ContentOverflowPx(root, card, out var signature);
            if (float.IsNaN(overflow))
                return;
            overflow = Mathf.Max(0f, overflow);
            // New content (texts, elements): start again from the authored height and grow only by what is missing.
            // Elastic content (a picture that fills whatever room it gets) would otherwise keep a grown panel tall.
            if (signature != m_Signature)
            {
                var first = m_Signature == 0;
                m_Signature = signature;
                m_Stuck = false;
                m_Grew = false;
                if (!first && size.y > m_AuthoredHeight + 0.5f)
                {
                    m_Document.worldSpaceSize = new Vector2(size.x, m_AuthoredHeight);
                    m_WrittenHeight = m_AuthoredHeight;
                    return;
                }
            }
            // Growing must help: a box of fixed height that its text overflows would make the panel grow forever.
            // If the last growth did not reduce what is missing, stop growing for this content (a change of content,
            // i.e. a different shortfall, tries again).
            if (m_Stuck)
            {
                if (Mathf.Abs(overflow - m_StuckOverflow) > 1f)
                    m_Stuck = false;
                else
                    overflow = 0f;
            }
            else if (m_Grew && overflow > 0.5f && overflow >= m_GrewFor - 0.5f)
            {
                m_Stuck = true;
                m_StuckOverflow = overflow;
                overflow = 0f;
            }
            var target = Mathf.Max(fit ? 0f : m_AuthoredHeight, Mathf.Ceil(needed + overflow));
            m_Grew = target > size.y + 0.5f;
            m_GrewFor = overflow;
            if (Mathf.Abs(target - size.y) < 1f)
                return;
            m_Document.worldSpaceSize = new Vector2(size.x, target);
            m_WrittenHeight = target;
        }

        /// <summary>
        /// How many panel pixels are missing for the card's content to fit, the largest of: content below the card's
        /// inner bottom (towards the grab bar), lines of a wrapping text beyond its own box (a squeezed label). Negative or zero when everything fits, NaN when nothing can be measured. Not content: absolutely
        /// positioned elements (badges, decorations meant to stick out) and what is inside a container that clips
        /// (<c>overflow: hidden</c>, e.g. a picture frame).
        /// </summary>
        float ContentOverflowPx(VisualElement root, VisualElement card, out int signature)
        {
            signature = 17;
            var cardPx = VisualElementExtensions.WorldToLocal(root, card.worldBound);
            if (float.IsNaN(cardPx.yMax))
                return float.NaN;
            var cs = card.resolvedStyle;
            var cardInnerBottom = cardPx.yMax - cs.paddingBottom - cs.borderBottomWidth;
            var missing = float.NegativeInfinity;
            m_Walk.Clear();
            for (var i = 0; i < card.hierarchy.childCount; i++)
                m_Walk.Push(card.hierarchy[i]);
            while (m_Walk.Count > 0)
            {
                var e = m_Walk.Pop();
                var style = e.resolvedStyle;
                unchecked
                {
                    signature = signature * 31 + (style.display == DisplayStyle.None ? 1 : 2);
                    if (e is TextElement t)
                        signature = signature * 31 + (t.text?.GetHashCode() ?? 0);
                }
                if (style.display == DisplayStyle.None || style.position == Position.Absolute)
                    continue;
                var b = VisualElementExtensions.WorldToLocal(root, e.worldBound);
                if (b.height > 0f && !float.IsNaN(b.yMax))
                {
                    var yMax = b.yMax;
                    if (e is TextElement text && Wraps(text) && !string.IsNullOrEmpty(text.text) && text.contentRect.width > 0f)
                    {
                        // A squeezed wrapping label keeps its box while its lines run out of it (a single-line label
                        // cannot run down).
                        var wanted = text.MeasureTextSize(text.text, text.contentRect.width, VisualElement.MeasureMode.Exactly,
                            0f, VisualElement.MeasureMode.Undefined).y;
                        if (!float.IsNaN(wanted) && wanted > text.contentRect.height + 0.5f)
                        {
                            missing = Mathf.Max(missing, wanted - text.contentRect.height);
                            yMax += wanted - text.contentRect.height;
                        }
                    }
                    // Below the card's inner bottom = towards the grab bar. (A block a little taller than its row
                    // inside the card is the layout as authored, not something to grow for.)
                    missing = Mathf.Max(missing, yMax + style.marginBottom - cardInnerBottom);
                }
                if (Clips(e))
                    continue;   // a clipping container: what it holds may stick out of it by design
                for (var i = 0; i < e.hierarchy.childCount; i++)
                    m_Walk.Push(e.hierarchy[i]);
            }
            return float.IsNegativeInfinity(missing) ? 0f : missing;
        }

        /// <summary>Fits the colliders now (same as every frame; <paramref name="force"/> rewrites them even if unchanged).</summary>
        public void FitColliders(bool force = true)
        {
            if (!m_Resolved)
                Resolve();
            var root = m_Document != null ? m_Document.rootVisualElement : null;
            if (root == null || root.panel == null)
                return;
            // Pixels → document units, from the root's own layout (no pixels-per-unit to keep in sync).
            var unitsPerPx = root.layout.width > 0f ? root.worldBound.width / root.layout.width : 0f;
            // Outside Play the layout can exist before the document has placed its panel in the world (editor in the
            // background, layout forced by a tool): worldBound is then still in pixels (1 unit per pixel, a 1000 px
            // panel would be 1 km wide). Writing that would save wrong colliders: wait for the real placement.
            if (!Application.isPlaying && !(unitsPerPx > 0f && unitsPerPx < 0.5f))
                return;

            var card = Shallowest(root, m_CardName);
            var body = Shown(card) ? card.worldBound : Shown(root) ? root.worldBound : Rect.zero;
            if (m_BodyBox != null)
                Apply(m_BodyBox, body, ref m_LastBody, ref m_BodyOffByMe, force);

            if (m_HandleBox != null)
            {
                var row = Shallowest(root, m_HandleRowName);
                var handle = Rect.zero;
                if (Shown(row))
                {
                    var r = row.worldBound;
                    var width = Mathf.Min(r.width, m_HandleWidthPx * unitsPerPx);
                    handle = new Rect(r.center.x - width * 0.5f, r.yMin, width, r.height);
                }
                Apply(m_HandleBox, handle, ref m_LastHandle, ref m_HandleOffByMe, force);
            }
        }

        void Apply(BoxCollider box, Rect rect, ref Rect last, ref bool offByMe, bool force)
        {
            var valid = rect.width > 0f && rect.height > 0f;
            var playing = Application.isPlaying;
            if (!playing && !valid)
                return;   // outside Play: never switch a collider off (it would be saved off)
            if (!valid)
            {
                if (box.enabled)
                {
                    box.enabled = false;
                    offByMe = true;
                }
                last = Rect.zero;
                return;
            }
            if (offByMe)
            {
                box.enabled = true;
                offByMe = false;
            }
            if (!force && Same(rect, last))
                return;
            last = rect;

            // Document local space → the collider's local space (same transform for the body, a child for the handle).
            var doc = transform;
            var own = box.transform;
            var centre = own.InverseTransformPoint(doc.TransformPoint(new Vector3(rect.center.x, rect.center.y, 0f)));
            var ds = doc.lossyScale;
            var bs = own.lossyScale;
            var sx = Mathf.Abs(bs.x) > 1e-8f ? Mathf.Abs(ds.x / bs.x) : 1f;
            var sy = Mathf.Abs(bs.y) > 1e-8f ? Mathf.Abs(ds.y / bs.y) : 1f;
            var newCentre = new Vector3(centre.x, centre.y, box.center.z);
            var newSize = new Vector3(rect.width * sx, rect.height * sy, box.size.z);
            if (!playing)
            {
                if (Near(box.center, newCentre) && Near(box.size, newSize))
                    return;   // already right: nothing to record (float noise would otherwise become prefab overrides)
                // Keep each component that is already right as it is: only what really moved becomes an override.
                newCentre = Keep(box.center, newCentre);
                newSize = Keep(box.size, newSize);
            }
            box.center = newCentre;
            box.size = newSize;
#if UNITY_EDITOR
            if (!playing)
            {
                // Saved with the scene / prefab: an instance keeps an override only where it really differs.
                UnityEditor.EditorUtility.SetDirty(box);
                UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(box);
            }
#endif
        }

        void Resolve()
        {
            m_Resolved = true;
            m_BodyBox = m_Body != null ? m_Body : GetComponent<BoxCollider>();
            m_HandleBox = m_Handle;
            if (m_HandleBox != null)
                return;
            var grab = GetComponentInParent<XRGrabInteractable>(true);
            if (grab == null)
                return;
            foreach (var c in grab.colliders)
                if (IsHandle(c))
                {
                    m_HandleBox = c as BoxCollider;
                    return;
                }
            // XRI fills grab.colliders in its own Awake, which does not run outside Play (and not before ours in Play
            // if the list was left empty): the handle is then the grabbable's child « Handle », else its other BoxCollider.
            var boxes = grab.GetComponentsInChildren<BoxCollider>(true);
            foreach (var c in boxes)
                if (c.name == "Handle" && IsHandle(c))
                {
                    m_HandleBox = c;
                    return;
                }
            foreach (var c in boxes)
                if (IsHandle(c))
                {
                    m_HandleBox = c;
                    return;
                }
        }

        bool IsHandle(Collider c) =>
            c is BoxCollider box && box != m_BodyBox && box.GetComponent<UIDocument>() == null &&
            box.GetComponentInParent<MRKey>(true) == null;

        /// <summary>
        /// The element named <paramref name="name"/> closest to <paramref name="root"/> (breadth first), null if none.
        /// A screen shown inside a panel (<c>MRButtonPanel.ShowScreen</c>) may carry its own « panel » / « grab-row »
        /// / « grab »: <c>Q</c> (depth first) could return that inner one instead of the panel's own.
        /// </summary>
        public static VisualElement Shallowest(VisualElement root, string name)
        {
            if (root == null || string.IsNullOrEmpty(name))
                return null;
            var queue = new System.Collections.Generic.Queue<VisualElement>();
            queue.Enqueue(root);
            while (queue.Count > 0)
            {
                var e = queue.Dequeue();
                if (e.name == name)
                    return e;
                for (var i = 0; i < e.hierarchy.childCount; i++)
                    queue.Enqueue(e.hierarchy[i]);
            }
            return null;
        }

        static bool Shown(VisualElement e)
        {
            if (e == null || e.resolvedStyle.display == DisplayStyle.None || !e.visible)
                return false;
            var b = e.worldBound;
            return !float.IsNaN(b.width) && !float.IsNaN(b.height) && b.width > 0f && b.height > 0f;
        }

        static Vector3 Keep(Vector3 old, Vector3 fitted) => new(
            Mathf.Abs(old.x - fitted.x) < 1e-4f ? old.x : fitted.x,
            Mathf.Abs(old.y - fitted.y) < 1e-4f ? old.y : fitted.y,
            Mathf.Abs(old.z - fitted.z) < 1e-4f ? old.z : fitted.z);

        // overflow: hidden is not in resolvedStyle; UI Toolkit's own test (VisualElement.ShouldClip, internal) is read
        // once by reflection. Missing (other Unity version): the inline style only.
        static readonly System.Func<VisualElement, bool> s_ShouldClip = MakeShouldClip();

        static System.Func<VisualElement, bool> MakeShouldClip()
        {
            var m = typeof(VisualElement).GetMethod("ShouldClip",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Public, null, System.Type.EmptyTypes, null);
            return m != null && m.ReturnType == typeof(bool)
                ? (System.Func<VisualElement, bool>)System.Delegate.CreateDelegate(typeof(System.Func<VisualElement, bool>), m)
                : null;
        }

        static bool Clips(VisualElement e) =>
            s_ShouldClip != null ? s_ShouldClip(e) : e.style.overflow.value == Overflow.Hidden;

        static bool Wraps(TextElement text) =>
            text.resolvedStyle.whiteSpace == WhiteSpace.Normal || text.resolvedStyle.whiteSpace == WhiteSpace.PreWrap;

        static bool Near(Vector3 a, Vector3 b) =>
            Mathf.Abs(a.x - b.x) < 1e-4f && Mathf.Abs(a.y - b.y) < 1e-4f && Mathf.Abs(a.z - b.z) < 1e-4f;

        static bool Same(Rect a, Rect b) =>
            Mathf.Abs(a.x - b.x) < 1e-4f && Mathf.Abs(a.y - b.y) < 1e-4f &&
            Mathf.Abs(a.width - b.width) < 1e-4f && Mathf.Abs(a.height - b.height) < 1e-4f;
    }
}
