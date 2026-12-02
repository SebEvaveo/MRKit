using System;
using System.Collections.Generic;
using Evaveo.MRKit.Media;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.Video;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// A <see cref="StoryCard"/> on screen (the welcome, the end of a guided visit): the Kit's media panel
    /// (<see cref="MRMediaPanel"/>, child of this object) with the card's title and text, its video if it has one (text
    /// only otherwise), and its voice-over. The picture loops while the voice speaks and the video's sound is ducked
    /// (<see cref="NarrationMix"/>). Put in front of the user when it opens; the XP gives the buttons and listens to
    /// <see cref="ActionClicked"/>. Prefab: <c>Resources/PF_MRStoryCard</c> (<see cref="Create"/>).
    /// </summary>
    [RequireComponent(typeof(VideoPlayer))]
    [RequireComponent(typeof(AudioSource))]
    public sealed class MRStoryCard : MonoBehaviour
    {
        [Tooltip("The panel showing the card (a PF_MRMediaPanel under this object). Empty: the first one found below.")]
        [SerializeField]
        MRMediaPanel m_Panel;

        [Tooltip("Distance from the head when the card opens, in metres.")]
        [SerializeField, Range(0.3f, 2f)]
        float m_Distance = 0.7f;

        [Tooltip("Sideways offset from the line of sight when the card opens, in metres (negative = left).")]
        [SerializeField, Range(-1f, 1f)]
        float m_SideOffset;

        [Tooltip("Height of the card's centre relative to the eyes, in metres (negative = below).")]
        [SerializeField, Range(-0.6f, 0.4f)]
        float m_EyeOffset = -0.1f;

        [Tooltip("Video render texture size, in pixels.")]
        [SerializeField]
        Vector2Int m_VideoResolution = new(1280, 720);

        [Tooltip("Volume of the voice-over and of the video.")]
        [SerializeField, Range(0f, 1f)]
        float m_Volume = 1f;

        [Tooltip("The video's sound when the card has a voice-over, as a share of its volume: kept that low the whole " +
                 "time, even once the voice is over (the video is background).")]
        [SerializeField, Range(0f, 1f)]
        float m_VideoDuck = 0.02f;

        [Tooltip("Without a video, the card starts from this height (document pixels) and grows to fit its text " +
                 "(MRPanelColliders), instead of keeping the empty room of the video frame.")]
        [SerializeField, Min(50f)]
        float m_TextOnlyHeight = 300f;

        [Tooltip("Seconds without head tracking before the card is put anyway (Editor without a headset).")]
        [SerializeField, Min(0f)]
        float m_TrackingGrace = 3f;

        MediaScreen m_Screen;
        Narration m_Narration;
        StoryCard m_Card;
        bool m_Ready;
        bool m_Placed;
        bool m_Placing;
        bool m_VideoEnded;
        Vector3 m_BaseScale = Vector3.one;
        UIDocument m_Document;
        Vector2 m_AuthoredSize;

        /// <summary>True (default): put in front of the user when it opens. False: the XP places it (<see cref="Place"/>,
        /// or the transform directly), e.g. relative to its board.</summary>
        public bool AutoPlace { get; set; } = true;

        /// <summary>The card's scale as authored in its prefab, before an XP sizes it.</summary>
        public Vector3 BaseScale => m_BaseScale;

        /// <summary>The panel's own collider (its size and bottom edge), null if none.</summary>
        public BoxCollider PanelCollider => m_Panel != null ? m_Panel.GetComponent<BoxCollider>() : null;

        /// <summary>One of the card's buttons, by index (in the order given to <see cref="Show"/>).</summary>
        public event Action<int> ActionClicked;

        /// <summary>The card is open.</summary>
        public bool Showing => gameObject.activeSelf && m_Card != null;

        /// <summary>The card shown, null when closed.</summary>
        public StoryCard Card => Showing ? m_Card : null;

        /// <summary>The Kit's card (<c>Resources/PF_MRStoryCard</c>), instantiated and hidden.</summary>
        public static MRStoryCard Create(Transform parent = null, string name = "Story Card")
        {
            var prefab = Resources.Load<MRStoryCard>("PF_MRStoryCard");
            if (prefab == null)
            {
                Debug.LogError("MRStoryCard: Resources/PF_MRStoryCard missing from the Kit");
                return null;
            }
            var card = Instantiate(prefab, parent);
            card.name = name;
            card.gameObject.SetActive(false);
            return card;
        }

        void Awake() => Init();

        void Init()
        {
            if (m_Ready)
                return;
            m_Ready = true;
            m_BaseScale = transform.localScale;
            m_Document = GetComponentInChildren<UIDocument>(true);
            if (m_Document != null)
                m_AuthoredSize = m_Document.worldSpaceSize;
            if (m_Panel == null)
                m_Panel = GetComponentInChildren<MRMediaPanel>(true);
            if (m_Panel == null)
                Debug.LogError("MRStoryCard: no MRMediaPanel under the card", this);
            else
                m_Panel.ActionClicked += OnClicked;
            var sources = GetComponents<AudioSource>();
            var voice = sources.Length > 1 ? sources[1] : gameObject.AddComponent<AudioSource>();
            m_Screen = new MediaScreen(GetComponent<VideoPlayer>(), sources[0], m_VideoResolution, "story card");
            m_Screen.Ended += () => m_VideoEnded = true;
            m_Narration = new Narration(voice);
        }

        void OnDestroy()
        {
            if (m_Panel != null)
                m_Panel.ActionClicked -= OnClicked;
            m_Screen?.Dispose();
        }

        /// <summary>
        /// Opens <paramref name="card"/> with these buttons, voice and video from their start. Put in front of the user
        /// the first time it opens after a <see cref="Hide"/> (once the head is tracked); otherwise it stays where it is.
        /// </summary>
        public void Show(StoryCard card, IList<MRPanel.Entry> actions)
        {
            Init();
            var reopen = !gameObject.activeSelf;
            m_Card = card ?? new StoryCard();
            gameObject.SetActive(true);
            if (reopen && AutoPlace)
            {
                m_Placed = false;
                m_Placing = true;
                TryPlace();
            }
            // Text only: a small starting height, the panel grows to its text (no empty video room).
            if (m_Document != null && m_Document.worldSpaceSizeMode == UIDocument.WorldSpaceSizeMode.Fixed)
                m_Document.worldSpaceSize = m_Card.HasVideo
                    ? m_AuthoredSize
                    : new Vector2(m_AuthoredSize.x, Mathf.Min(m_TextOnlyHeight, m_AuthoredSize.y));
            KeepContentWhole();
            if (m_Panel != null)
            {
                m_Panel.SetContent(m_Card.Title, m_Card.Body);
                m_Panel.SetCaption("");
                m_Panel.SetPictureVisible(m_Card.HasVideo);
                m_Panel.SetPicture(m_Card.HasVideo ? m_Screen.Texture : null);
                m_Panel.SetActions(actions ?? Array.Empty<MRPanel.Entry>());
            }
            m_Narration.Load(m_Card.Narration);
            m_VideoEnded = false;
            if (m_Card.HasVideo && m_Screen.Load(m_Card.Video, m_Card.VideoFile, 0))
                m_Screen.SetPlaying(true, VideoVolume);
            else
                m_Screen.Stop();
            m_Narration.SetPlaying(true, m_Volume);
        }

        /// <summary>
        /// Title, text, caption and buttons keep their own height: none of them may be squeezed to fit the document.
        /// Squeezed, the button row went down to 0 px and its buttons covered the text, and as nothing overflowed the
        /// panel never grew (MRPanelColliders grows the document only for content that does not fit).
        /// </summary>
        void KeepContentWhole()
        {
            var root = m_Document != null ? m_Document.rootVisualElement : null;
            if (root == null)
                return;
            foreach (var name in new[] { "title", "body", "caption", "actions" })
            {
                var element = root.Q(name);
                if (element != null)
                    element.style.flexShrink = 0f;
            }
        }

        /// <summary>New buttons, the content and the sound left as they are.</summary>
        public void SetActions(IList<MRPanel.Entry> actions)
        {
            if (m_Panel != null && Showing)
                m_Panel.SetActions(actions ?? Array.Empty<MRPanel.Entry>());
        }

        /// <summary>Voice and video from their start again.</summary>
        public void Replay()
        {
            if (!Showing)
                return;
            m_VideoEnded = false;
            m_Narration.Restart(true, m_Volume);
            if (m_Card.HasVideo)
            {
                m_Screen.Seek(0);
                m_Screen.SetPlaying(true, VideoVolume);
            }
        }

        /// <summary>Closes the card, sound and video stopped.</summary>
        public void Hide()
        {
            m_Card = null;
            m_Narration?.Stop();
            m_Screen?.Stop();
            m_Placing = false;
            if (gameObject.activeSelf)
                gameObject.SetActive(false);
        }

        /// <summary>
        /// The XP's look: <paramref name="theme"/> on a copy of each panel settings of the card (the Kit's shared asset is
        /// never written), as <c>XpBootstrap</c> does for its welcome panel. Null: unchanged. Call before the first
        /// <see cref="Show"/>.
        /// </summary>
        public void SetTheme(ThemeStyleSheet theme) => MRThemes.Apply(gameObject, theme);

        /// <summary>Puts the card at <paramref name="pose"/> instead of in front of the user.</summary>
        public void Place(Pose pose)
        {
            transform.SetPositionAndRotation(pose.position, pose.rotation);
            m_Placed = true;
            m_Placing = false;
        }

        void Update()
        {
            if (m_Card == null)
                return;
            if (AutoPlace && m_Placing && !m_Placed)
                TryPlace();
            m_Screen.SetVolume(VideoVolume);
            // A short video beside a longer voice: the picture starts again until the voice is over.
            if (m_VideoEnded && m_Card.HasVideo && NarrationMix.LoopVideo(m_Narration.IsPlaying))
            {
                m_VideoEnded = false;
                m_Screen.Seek(0);
                m_Screen.SetPlaying(true, VideoVolume);
            }
        }

        float VideoVolume => NarrationMix.VideoVolume(m_Volume, m_Card != null && m_Card.Narration != null, m_VideoDuck);

        void TryPlace()
        {
            var camera = XrUiSetup.ResolveCamera();
            if (camera == null || !XrUiSetup.HeadReady(camera, m_TrackingGrace))
                return;
            var head = camera.transform;
            MRPanelPlacement.Pose(head.position, head.forward, m_Distance, m_SideOffset, m_EyeOffset, out var position, out var rotation);
            transform.SetPositionAndRotation(position, rotation);
            m_Placed = true;
            m_Placing = false;
        }

        void OnClicked(int index) => ActionClicked?.Invoke(index);
    }
}
