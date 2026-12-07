using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Gives every button of a world-space UI Toolkit panel a real 3D key (<see cref="MRKey"/>, prefab <c>PF_MRKey</c>).
    /// The panel keeps laying buttons out and owning their callbacks; each frame this puts a key over every visible
    /// button, copies its text, theme colours (hot, active, disabled…) and enabled state, and hides the flat button
    /// (invisible, not pickable). A key click is sent to its button as a submit, so <c>Button.clicked</c> runs as before.
    /// Panels need nothing else: add this to the GameObject holding the <see cref="UIDocument"/>.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class MRKeyLayer : MonoBehaviour
    {
        const string k_DefaultKey = "PF_MRKey";

        [SerializeField, Tooltip("Empty = Resources/" + k_DefaultKey + " of the Kit.")]
        MRKey m_KeyPrefab;

        const string k_DefaultDepth = "M_MRPanelDepth";

        [SerializeField, Tooltip("Depth-only material put on a quad just behind the panel's card (empty = Resources/" +
                                 k_DefaultDepth + " of the Kit). The panels write no depth and the keys are drawn after " +
                                 "all of them: without it, the keys of a panel further away showed through a nearer one.")]
        Material m_PanelDepthMaterial;

        [SerializeField, Min(0f), Tooltip("How far behind the card the depth quad sits, in metres (the keys stand in front).")]
        float m_PanelDepthOffset = 0.002f;

        [SerializeField, Tooltip("Flat buttons: the keys stay invisible click targets (finger and ray, as usual) and the panel's own " +
                                 "flat buttons stay shown, with the key's hover / press as the classes mr-key-hover / mr-key-pressed. " +
                                 "For buttons whose content is not their text (tab bars: icon + label children), which a key cannot copy.")]
        bool m_FlatButtons;

        Transform m_PanelDepth;

        UIDocument m_Document;
        readonly Dictionary<Button, MRKey> m_Keys = new();
        readonly List<Button> m_Buttons = new();
        readonly List<Button> m_Gone = new();

        void Awake()
        {
            m_Document = GetComponent<UIDocument>();
            if (m_KeyPrefab == null)
                m_KeyPrefab = Resources.Load<MRKey>(k_DefaultKey);
            if (m_KeyPrefab == null)
                Debug.LogError($"[MRKeyLayer] {name}: no key prefab (Resources/{k_DefaultKey})", this);
            if (m_PanelDepthMaterial == null)
                m_PanelDepthMaterial = Resources.Load<Material>(k_DefaultDepth);
        }

        void OnDisable()
        {
            // The document rebuilds its tree when re-enabled: the old buttons are gone.
            foreach (var key in m_Keys.Values)
                if (key != null)
                    Destroy(key.gameObject);
            m_Keys.Clear();
        }

        void LateUpdate()
        {
            var root = m_Document.rootVisualElement;
            if (root == null || m_KeyPrefab == null)
                return;

            PlaceDepth(root);
            m_Buttons.Clear();
            root.Query<Button>().ToList(m_Buttons);
            foreach (var button in m_Buttons)
                Sync(button, Key(button), m_FlatButtons);

            m_Gone.Clear();
            foreach (var pair in m_Keys)
                if (pair.Value == null || pair.Key.panel == null || !m_Buttons.Contains(pair.Key))
                    m_Gone.Add(pair.Key);
            foreach (var button in m_Gone)
            {
                if (m_Keys[button] != null)
                    Destroy(m_Keys[button].gameObject);
                m_Keys.Remove(button);
            }
        }

        /// <summary>
        /// The depth quad over the panel's card (the element named "panel" of every Kit layout, else the whole root),
        /// a little behind it. An invisible built-in quad: no geometry of its own, only the card's depth.
        /// </summary>
        void PlaceDepth(VisualElement root)
        {
            if (m_PanelDepthMaterial == null)
                return;
            var card = root.Q("panel") ?? root;
            var bound = card.worldBound;
            var shown = card.resolvedStyle.display != DisplayStyle.None && card.visible
                        && !float.IsNaN(bound.width) && bound.width > 0f && bound.height > 0f;
            if (m_PanelDepth == null)
            {
                if (!shown)
                    return;
                var go = new GameObject("Panel Depth", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(transform, false);
                go.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = m_PanelDepthMaterial;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                m_PanelDepth = go.transform;
            }
            if (m_PanelDepth.gameObject.activeSelf != shown)
                m_PanelDepth.gameObject.SetActive(shown);
            if (!shown)
                return;
            var scale = Mathf.Abs(transform.lossyScale.z);
            var behind = m_PanelDepthOffset * (scale > 1e-6f ? 1f / scale : 1f);
            m_PanelDepth.localPosition = new Vector3(bound.center.x, bound.center.y, behind);
            m_PanelDepth.localRotation = Quaternion.identity;
            m_PanelDepth.localScale = new Vector3(bound.width, bound.height, 1f);
        }

        MRKey Key(Button button)
        {
            if (m_Keys.TryGetValue(button, out var key) && key != null)
                return key;
            key = Instantiate(m_KeyPrefab, transform, false);
            key.name = $"Key {button.text}";
            key.Clicked += () => Submit(button);
            // The flat button stays for layout and theme only: neither it nor anything inside it (icon, label) can be
            // picked, so the key is the button's only way in — no second click from XRI's UI ray between keys or
            // from MRPokeClick when the finger goes through the key down to the panel.
            if (m_FlatButtons)
            {
                foreach (var r in key.GetComponentsInChildren<Renderer>(true))
                    r.enabled = false;   // the key only catches the finger and the ray; the flat button is what is seen
            }
            else
                button.style.opacity = 0f;
            m_Keys[button] = key;
            return key;
        }

        static void Sync(Button button, MRKey key, bool flat)
        {
            Unpickable(button);   // Every frame: a button may get children (icon, label) after its key was made.
            // A panel's world bound is its local plane (1 unit = 100 px, y up); hidden buttons have an empty bound.
            var bound = button.worldBound;
            var shown = button.resolvedStyle.display != DisplayStyle.None && button.visible
                        && !float.IsNaN(bound.width) && bound.width > 0f && bound.height > 0f;
            if (key.gameObject.activeSelf != shown)
                key.gameObject.SetActive(shown);
            if (!shown)
                return;
            key.Place(bound.center, bound.size);
            key.Interactable = button.enabledInHierarchy;
            if (flat)
            {
                button.EnableInClassList("mr-key-hover", key.Hovered);
                button.EnableInClassList("mr-key-pressed", key.Pressed > 0.2f);
                return;
            }
            var style = button.resolvedStyle;
            var cap = Opaque(button);
            key.SetColour(cap);
            key.SetLabel(button.text, Readable(style.color, cap), style.fontSize,
                style.unityFontStyleAndWeight is FontStyle.Bold or FontStyle.BoldAndItalic);
        }

        /// <summary>
        /// The button's colour as seen on the panel: themes may give buttons a translucent fill (or a border only), and
        /// a key is opaque, so the fill is laid over the first opaque-ish background behind it.
        /// </summary>
        /// <summary>
        /// Text colour of a 3D key: the button's, unless it nearly vanishes on the cap (theme that colours only the
        /// flat label, default black on a dark cap): then white or near-black, whichever reads, as on the panels.
        /// </summary>
        static Color Readable(Color text, Color cap)
        {
            static float L(Color c) => 0.2126f * c.linear.r + 0.7152f * c.linear.g + 0.0722f * c.linear.b;
            float lt = L(text), lc = L(cap);
            var contrast = (Mathf.Max(lt, lc) + 0.05f) / (Mathf.Min(lt, lc) + 0.05f);
            if (contrast >= 3f && text.a > 0.5f) return text;
            return lc < 0.3f ? Color.white : new Color(0.08f, 0.09f, 0.11f);
        }

        static Color Opaque(VisualElement button)
        {
            var fill = button.resolvedStyle.backgroundColor;
            if (fill.a < 0.05f)
                fill = button.resolvedStyle.borderTopColor * new Color(1f, 1f, 1f, 0.35f);
            var behind = new Color(0.5f, 0.5f, 0.5f);
            for (var parent = button.parent; parent != null; parent = parent.parent)
            {
                var colour = parent.resolvedStyle.backgroundColor;
                if (colour.a > 0.5f)
                {
                    behind = colour;
                    break;
                }
            }
            // A faint fill is strengthened, or the key would vanish into the panel.
            var result = Color.Lerp(behind, fill, Mathf.Max(fill.a, 0.45f));
            result.a = 1f;
            return result;
        }

        static void Unpickable(VisualElement element)
        {
            element.pickingMode = PickingMode.Ignore;
            for (var i = 0; i < element.childCount; i++)
                Unpickable(element[i]);
        }

        static void Submit(Button button)
        {
            if (button.panel == null || !button.enabledInHierarchy)
                return;
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }
    }
}
