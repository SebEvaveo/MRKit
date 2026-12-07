using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Evaveo.MRKit.Diorama
{
    /// <summary>
    /// One pole of the site (9 on the board): the spatial part of a step (its point, where the board zooms, its roof).
    /// What its panel shows (title, text, video, quiz) is the step of the same index in <c>ExperisSteps</c>.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    [RequireComponent(typeof(XRSimpleInteractable))]
    public sealed class SiteZone : MonoBehaviour
    {
        [Header("Zoom")]
        [Tooltip("Point the board zooms on (this object if empty).")]
        [SerializeField]
        Transform m_FocusPoint;

        [Tooltip("Board magnification when zoomed on this pole: the most it is magnified (the zone box fills the board " +
                 "up to this scale). Lower it for a zone whose buttons end up too big to reach.")]
        [SerializeField, Range(1f, 8f)]
        float m_ZoomScale = 3f;

        [Tooltip("Optional: the roof removal of this zone (Evaveo.MRKit.Content.HologramLift, its roof renderers filled in). Played when " +
                 "the board zooms on this pole, played backwards on the way back to the overview.")]
        [SerializeField]
        Evaveo.MRKit.Content.HologramLift m_RoofReveal;

        [Header("Étiquette")]
        [Tooltip("Floating name of the pole (shows the title, turns to face whoever looks at it). Optional.")]
        [SerializeField]
        TMPro.TMP_Text m_Label;

        [Tooltip("The zone's coloured frame on the floor: hidden while another pole is selected.")]
        [SerializeField]
        GameObject m_Frame;

        [Header("Point")]
        [Tooltip("The pole's point of interaction on the board (Kit PF_PoiPoint): touching or pointing it opens the pole, " +
                 "its tag shows the title (colour = the XP's theme) and the media panel hangs next to it, linked by a line.")]
        [SerializeField]
        Evaveo.MRKit.Poi.PoiPoint m_Point;

        [Tooltip("Colour of the title on the point's tag (the area of the site the pole belongs to).")]
        [SerializeField]
        Color m_TagColor = Color.white;

        /// <summary>A 360 video of the zone: its point on the board (shown only while zoomed on this zone) and its clip.</summary>
        [Serializable]
        public sealed class Video360Spot
        {
            [Tooltip("Kit PF_PoiPoint placed in the zone (child of the site, so it follows the zoom).")]
            public Evaveo.MRKit.Poi.PoiPoint Point;

            [Tooltip("360 video in Assets/StreamingAssets, or a URL. Empty: the step's « Video 360 File » (ExperisSteps).")]
            public string Clip = "";

            [Tooltip("Text of the point's tag.")]
            public string Label = "Vidéo 360";
        }

        [Header("Coupe")]
        [Tooltip("Extensions of the zoom cut: BoxColliders (edited with the collider tool, disabled at start so rays " +
                 "ignore them) kept in addition to the zone's shape. Seen from above; the zone margin applies to them too.")]
        [SerializeField]
        BoxCollider[] m_CutExtensions = Array.Empty<BoxCollider>();

        public BoxCollider[] CutExtensions => m_CutExtensions;

        /// <summary>Box → world matrix of a cut extension (unit cube centred on the box).</summary>
        public static Matrix4x4 BoxMatrix(BoxCollider box) =>
            box.transform.localToWorldMatrix * Matrix4x4.TRS(box.center, Quaternion.identity, box.size);

        [Header("Vidéos 360")]
        [Tooltip("The zone's 360 videos, one point each (several per zone allowed). Shown only while the board is zoomed " +
                 "on this zone; touching or pointing one opens its video for everybody.")]
        [SerializeField]
        Video360Spot[] m_Videos360 = Array.Empty<Video360Spot>();

        XRSimpleInteractable m_Interactable;
        Transform m_Head;

        public Video360Spot[] Videos360 => m_Videos360;


        /// <summary>Raised when one of this zone's 360 points is touched or pointed on this headset.</summary>
        public event Action<SiteZone, Video360Spot> Video360Selected;

        /// <summary>Shows or hides the zone's 360 points (the board shows them only while zoomed on this zone).</summary>
        public void ShowVideos360(bool shown)
        {
            foreach (var spot in m_Videos360)
            {
                if (spot?.Point != null && spot.Point.gameObject.activeSelf != shown)
                    spot.Point.gameObject.SetActive(shown);
            }
        }

        /// <summary>Shows or hides the zone's coloured frame (the board hides the others while a pole is selected).</summary>
        public void ShowFrame(bool shown)
        {
            if (m_Frame != null && m_Frame.activeSelf != shown)
                m_Frame.SetActive(shown);
        }

        /// <summary>Shows or hides the pole's point (the board reveals the points one after the other).</summary>
        public void ShowPoint(bool shown)
        {
            if (m_Point != null && m_Point.gameObject.activeSelf != shown)
                m_Point.gameObject.SetActive(shown);
        }

        // The name shows only while the zone is pointed at or touched.
        void OnHoverEnter(HoverEnterEventArgs _) => ShowLabel(true);

        void OnHoverExit(HoverExitEventArgs _) => ShowLabel(m_Interactable.isHovered);

        void ShowLabel(bool shown)
        {
            if (m_Label != null && m_Label.gameObject.activeSelf != shown)
                m_Label.gameObject.SetActive(shown);
        }

        /// <summary>The step's title, set by the content from <c>ExperisSteps</c>: shown on the point's tag.</summary>
        public string Title { get; private set; } = "";

        public void SetTitle(string title)
        {
            Title = title ?? "";
            if (m_Label != null)
                m_Label.text = Title;
            if (m_Point != null)
                m_Point.SetLabel(Title);
        }

        public Transform FocusPoint => m_FocusPoint != null ? m_FocusPoint : transform;
        public float ZoomScale => m_ZoomScale;

        /// <summary>
        /// The roof removal to play while the board is zoomed on this zone, if any. Several zones may well share one
        /// (the site has a single <c>Evaveo.MRKit.Content.HologramLift</c> covering the whole warehouse), so the board decides its state
        /// once per view instead of each pole toggling it.
        /// </summary>
        public Evaveo.MRKit.Content.HologramLift RoofReveal => m_RoofReveal;

        /// <summary>Where the media panel hangs and its line starts: the point's dot, else the pole itself.</summary>
        public Transform Anchor => m_Point != null ? m_Point.Anchor : transform;

        /// <summary>Where the point stands on the ground (the dotted path goes from base to base), else null.</summary>
        public Transform PointBase => m_Point != null ? m_Point.transform : null;

        /// <summary>Raised when this pole is selected on this headset.</summary>
        public event Action<SiteZone> Selected;

        void Awake()
        {
            m_Interactable = GetComponent<XRSimpleInteractable>();
            m_Interactable.selectEntered.AddListener(OnSelect);
            m_Interactable.hoverEntered.AddListener(OnHoverEnter);
            m_Interactable.hoverExited.AddListener(OnHoverExit);
            ShowLabel(false);
            if (m_Point != null)
            {
                m_Point.Activated += OnPointActivated;
                m_Point.SetLabelColor(m_TagColor);
            }
            foreach (var spot in m_Videos360)
            {
                if (spot?.Point == null)
                    continue;
                var s = spot;
                s.Point.Activated += _ => Video360Selected?.Invoke(this, s);
                s.Point.SetLabel(string.IsNullOrWhiteSpace(s.Label) ? "Vidéo 360" : s.Label);
                s.Point.SetLabelColor(m_TagColor);
            }
            ShowVideos360(false);
            foreach (var box in m_CutExtensions)
                if (box != null)
                    box.enabled = false;   // Only marks the cut: a live collider would catch the rays.
            if (m_Frame == null)
            {
                var frame = transform.Find("Zone Frame");
                if (frame != null)
                    m_Frame = frame.gameObject;
            }
        }

        void LateUpdate()
        {
            if (m_Label == null)
                return;
            if (m_Head == null)
            {
                var camera = Evaveo.MRKit.UI.XrUiSetup.ResolveCamera();
                if (camera == null)
                    return;
                m_Head = camera.transform;
            }
            var away = m_Label.transform.position - m_Head.position;
            away.y = 0f;
            if (away.sqrMagnitude > 1e-6f)
                m_Label.transform.rotation = Quaternion.LookRotation(away, Vector3.up);
        }

        void OnPointActivated(Evaveo.MRKit.Poi.PoiPoint _) => Selected?.Invoke(this);

        void OnDestroy()
        {
            if (m_Point != null)
                m_Point.Activated -= OnPointActivated;
            if (m_Interactable == null)
                return;
            m_Interactable.selectEntered.RemoveListener(OnSelect);
            m_Interactable.hoverEntered.RemoveListener(OnHoverEnter);
            m_Interactable.hoverExited.RemoveListener(OnHoverExit);
        }

        void OnSelect(SelectEnterEventArgs _) => Selected?.Invoke(this);
    }
}
