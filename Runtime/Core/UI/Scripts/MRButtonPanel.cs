using System;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Kit replacement for the IMGUI <c>FloatingPanel</c>: title, status, text lines and a list of buttons whose labels
    /// can be recomputed every frame. The XP fills it from code (<see cref="AddButton(Func{string},Action,bool)"/>…)
    /// and never builds UI. Never follows the head (docs/kit/ui.md): placed once in front, then stays put; <see cref="Recentre"/> calls it back in front of the user. Opt-in follow via <see cref="Follow"/>.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class MRButtonPanel : MonoBehaviour
    {
        [SerializeField]
        string m_Title = "Panneau";

        [SerializeField, Tooltip("Recompute labels and follow the head from Update.")]
        bool m_AutoRefresh = true;

        [Header("Placement")]
        [SerializeField, Tooltip("Opt-in: follow the head until the user grabs the panel. Off by default: panels never follow the gaze.")]
        bool m_Follow;

        [SerializeField, Min(0.2f)]
        float m_Distance = 0.8f;

        [SerializeField, Tooltip("Height of the panel centre relative to the eyes, in metres (negative = below).")]
        float m_EyeOffset = -0.25f;

        [SerializeField, Tooltip("Sideways offset from straight ahead, in metres (positive = right).")]
        float m_SideOffset;

        [SerializeField, Min(0f), Tooltip("Follow: the panel stays put until its target pose is this far away, in metres.")]
        float m_FollowDeadZone = 0.35f;

        [SerializeField, Min(0.01f), Tooltip("Follow: how fast the panel catches up with its target pose (higher = snappier).")]
        float m_FollowSharpness = 2.5f;

        public MRButtonPanelModel Model { get; } = new();

        public bool AutoRefresh { get => m_AutoRefresh; set => m_AutoRefresh = value; }
        public bool Follow { get => m_Follow; set => m_Follow = value; }
        public float Distance { get => m_Distance; set => m_Distance = value; }
        public float EyeOffset { get => m_EyeOffset; set => m_EyeOffset = value; }
        public float SideOffset { get => m_SideOffset; set => m_SideOffset = value; }

        UIDocument m_Document;
        MRGrabbablePanel m_Grab;
        bool m_Dirty = true;

        VisualElement Root => m_Document != null ? m_Document.rootVisualElement : null;

        Transform Target => m_Grab != null ? m_Grab.transform : transform;

        void Awake()
        {
            m_Document = GetComponent<UIDocument>();
            // Le thème de l'XP en cours d'abord ; un thème explicite (MRThemes.Apply par le contenu) passe ensuite par-dessus.
            MRThemes.ApplyCurrent(gameObject);
            m_Grab = GetComponentInParent<MRGrabbablePanel>(true);
            Model.Title = m_Title;
            Model.OnError = message => Debug.LogError($"[MRButtonPanel] {name}: {message}", this);
            Model.StructureChanged += () => m_Dirty = true;
        }

        void OnEnable()
        {
            m_Dirty = true;
            if (m_Grab != null)
                m_Grab.Grabbed += OnGrabbed;
        }

        void OnDisable()
        {
            if (m_Grab != null)
                m_Grab.Grabbed -= OnGrabbed;
        }

        void OnGrabbed() => m_Follow = false;

        void Update()
        {
            if (m_AutoRefresh)
                Refresh();
        }

        public void SetTitle(string title)
        {
            m_Title = title;
            Model.Title = title;
            m_Dirty = true;
        }

        public void SetStatus(Func<string> status) => Model.Status = status;

        public void SetStatus(string status) => Model.Status = () => status;

        /// <summary>Drops every button and line (pages are rebuilt rather than toggled).</summary>
        public void ClearContent() => Model.Clear();

        public int AddButton(string label, Action onClick, bool hot = false) => Model.AddButton(() => label, onClick, hot);

        /// <summary>A button whose label is recomputed every frame (toggles, cycling choices, counters).</summary>
        public int AddButton(Func<string> label, Action onClick, bool hot = false) => Model.AddButton(label, onClick, hot);

        public int AddLine(Func<string> text) => Model.AddLine(text);

        public int AddLine(string text) => Model.AddLine(() => text);

        public void SetButtonEnabled(int index, bool enabled)
        {
            if (index < 0 || index >= Model.Buttons.Count)
                return;
            Model.Buttons[index].Enabled = enabled;
            m_Dirty = true;
        }

        /// <summary>Redraws what changed and moves the panel after the head. Cheap: only differing texts are written.</summary>
        public void Refresh()
        {
            var root = Root;
            if (root == null)
                return;
            // Kit Langues: the whole panel mirrors in a right-to-left language (Arabic).
            var direction = Evaveo.MRKit.Core.Modules.TextSources.Current.IsRtl ? LanguageDirection.RTL : LanguageDirection.LTR;
            if (root.languageDirection != direction)
                root.languageDirection = direction;
            if (m_Dirty)
            {
                Rebuild(root);
                Model.Invalidate();
            }
            if (Model.Evaluate())
                Redraw(root);
            FollowHead();
        }

        VisualElement m_Screen;

        /// <summary>
        /// Shows a whole screen (an XP's UXML, e.g. a settings form with <see cref="MRSelector"/> and
        /// <see cref="MRGauge"/>) in the panel instead of its title, lines and buttons; the panel keeps its placement,
        /// grab handle and theme. Returns the screen's root to bind; null if the panel is not ready yet.
        /// </summary>
        public VisualElement ShowScreen(VisualTreeAsset screen)
        {
            var root = Root;
            var panel = root?.Q<VisualElement>("panel");
            if (panel == null || screen == null)
                return null;
            ClearContent();
            m_Dirty = true;
            if (m_Screen == null)
            {
                m_Screen = new VisualElement { name = "screen" };
                m_Screen.AddToClassList("mr-screen");
                panel.Add(m_Screen);
            }
            m_Screen.Clear();
            screen.CloneTree(m_Screen);
            foreach (var child in panel.Children())
                if (child != m_Screen)
                    child.style.display = DisplayStyle.None;
            m_Screen.style.display = DisplayStyle.Flex;
            // A screen's height follows what it holds: the document grows or shrinks with its layout (width kept).
            if (m_Document.worldSpaceSizeMode != UIDocument.WorldSpaceSizeMode.Dynamic)
            {
                m_FixedWidth = m_Document.worldSpaceSize.x;
                m_Document.worldSpaceSizeMode = UIDocument.WorldSpaceSizeMode.Dynamic;
            }
            panel.style.flexGrow = 0;
            panel.style.width = m_FixedWidth > 0f ? m_FixedWidth : StyleKeyword.Auto;
            return m_Screen;
        }

        /// <summary>Back to the title / lines / buttons view.</summary>
        public void HideScreen()
        {
            var panel = Root?.Q<VisualElement>("panel");
            if (panel == null || m_Screen == null)
                return;
            foreach (var child in panel.Children())
                child.style.display = child == m_Screen ? DisplayStyle.None : DisplayStyle.Flex;
            if (m_FixedWidth > 0f)
            {
                m_Document.worldSpaceSizeMode = UIDocument.WorldSpaceSizeMode.Fixed;
                panel.style.flexGrow = StyleKeyword.Null;
                panel.style.width = StyleKeyword.Null;
            }
        }

        float m_FixedWidth;

        /// <summary>Puts the panel back in front of the head, once (« rappeler devant moi ») ; it does not start following.</summary>
        public void Recentre()
        {
            if (m_Grab != null)
                m_Grab.ForgetMove();
            if (TryGetPose(out var position, out var rotation))
                Target.SetPositionAndRotation(position, rotation);
        }

        void Rebuild(VisualElement root)
        {
            m_Dirty = false;
            root.Q<Label>("title").text = Model.Title;

            var lines = root.Q<VisualElement>("lines");
            lines.Clear();
            foreach (var _ in Model.Lines)
            {
                var label = new Label();
                label.AddToClassList("mr-help");
                lines.Add(label);
            }

            var buttons = root.Q<VisualElement>("buttons");
            buttons.Clear();
            for (var i = 0; i < Model.Buttons.Count; i++)
            {
                var index = i;
                var spec = Model.Buttons[i];
                var button = new Button(() => Model.Click(index));
                button.AddToClassList("mr-tool");
                if (spec.Hot)
                    button.AddToClassList("mr-tool--hot");
                button.SetEnabled(spec.Enabled);
                buttons.Add(button);
            }
        }

        void Redraw(VisualElement root)
        {
            var lines = root.Q<VisualElement>("lines");
            for (var i = 0; i < Model.Lines.Count && i < lines.childCount; i++)
                ((Label)lines[i]).text = Model.Lines[i].Shown;

            var buttons = root.Q<VisualElement>("buttons");
            for (var i = 0; i < Model.Buttons.Count && i < buttons.childCount; i++)
                ((Button)buttons[i]).text = Model.Buttons[i].Shown;

            var status = root.Q<Label>("status");
            status.text = Model.ShownStatus ?? "";
            status.style.display = string.IsNullOrEmpty(status.text) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        void FollowHead()
        {
            if (!m_Follow || (m_Grab != null && m_Grab.Moved) || !TryGetPose(out var position, out var rotation))
                return;
            var target = Target;
            if (Vector3.Distance(position, target.position) <= m_FollowDeadZone)
                return;
            var t = 1f - Mathf.Exp(-m_FollowSharpness * Time.unscaledDeltaTime);
            target.SetPositionAndRotation(Vector3.Lerp(target.position, position, t), Quaternion.Slerp(target.rotation, rotation, t));
        }

        bool TryGetPose(out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = default;
            var camera = ResolveCamera();
            if (camera == null)
                return false;
            MRPanelPlacement.Pose(camera.transform.position, camera.transform.forward, m_Distance, m_SideOffset, m_EyeOffset,
                out position, out rotation);
            return true;
        }

        /// <summary>The headset camera, from the XROrigin: the project's MR rig tags nothing MainCamera.</summary>
        public static Camera ResolveCamera() => XrUiSetup.ResolveCamera();
    }
}
