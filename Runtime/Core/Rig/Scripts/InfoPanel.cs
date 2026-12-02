using TMPro;
using UnityEngine.UI;
using UnityEngine.Video;

namespace UnityEngine.XR.Templates.MRTTabletopAssets
{
    /// <summary>What an <see cref="InfoPanel"/> shows. Any part left empty is hidden.</summary>
    [System.Serializable]
    public class InfoPanelContent
    {
        public string title;

        [TextArea(3, 10)]
        public string text;

        public Texture image;

        [Tooltip("Video shipped in the build. Takes precedence over the URL.")]
        public VideoClip videoClip;

        [Tooltip("Streamed video (http(s) or file path), used when no clip is set.")]
        public string videoUrl;

        public bool hasVideo => videoClip != null || !string.IsNullOrEmpty(videoUrl);
    }

    /// <summary>
    /// World-space panel showing a title, text, an image and/or a video. Local to this player: opened by
    /// <see cref="InfoPanelTrigger"/>, it is placed in front of the player's head, facing them.
    /// </summary>
    public class InfoPanel : MonoBehaviour
    {
        [SerializeField]
        GameObject m_Root;

        [SerializeField]
        TMP_Text m_Title;

        [SerializeField]
        TMP_Text m_Body;

        [SerializeField]
        RawImage m_Image;

        [SerializeField]
        RawImage m_VideoSurface;

        [SerializeField]
        VideoPlayer m_VideoPlayer;

        [SerializeField]
        Button m_CloseButton;

        [SerializeField]
        [Tooltip("Distance from the head at which the panel opens.")]
        float m_Distance = 0.6f;

        [SerializeField]
        [Tooltip("Vertical offset from the head at which the panel opens.")]
        float m_HeightOffset = -0.1f;

        [SerializeField]
        [Tooltip("Resolution of the texture the video is rendered into.")]
        Vector2Int m_VideoResolution = new(1280, 720);

        RenderTexture m_VideoTexture;

        /// <summary>The content currently shown, or null when the panel is closed.</summary>
        public InfoPanelContent current { get; private set; }

        public bool isOpen => m_Root != null && m_Root.activeSelf;

        void Awake()
        {
            if (m_CloseButton != null)
                m_CloseButton.onClick.AddListener(Hide);
            if (m_VideoPlayer != null)
                m_VideoPlayer.prepareCompleted += OnVideoPrepared;
            Hide();
        }

        void OnDestroy()
        {
            if (m_VideoTexture != null)
                m_VideoTexture.Release();
        }

        public void Toggle(InfoPanelContent content)
        {
            if (isOpen && current == content)
                Hide();
            else
                Show(content);
        }

        public void Show(InfoPanelContent content)
        {
            if (content == null || m_Root == null)
                return;

            current = content;
            SetText(m_Title, content.title);
            SetText(m_Body, content.text);

            if (m_Image != null)
            {
                m_Image.texture = content.image;
                m_Image.gameObject.SetActive(content.image != null);
                if (content.image != null)
                    FitAspect(m_Image, content.image.width, content.image.height);
            }

            m_Root.SetActive(true); // Before the video: a VideoPlayer on an inactive object cannot prepare.
            ShowVideo(content);
            PlaceInFrontOfHead();
        }

        public void Hide()
        {
            current = null;
            if (m_VideoPlayer != null)
                m_VideoPlayer.Stop();
            if (m_Root != null)
                m_Root.SetActive(false);
        }

        void ShowVideo(InfoPanelContent content)
        {
            bool show = content.hasVideo && m_VideoPlayer != null && m_VideoSurface != null;
            if (m_VideoSurface != null)
                m_VideoSurface.gameObject.SetActive(show);
            if (m_VideoPlayer == null)
                return;

            m_VideoPlayer.Stop();
            if (!show)
                return;

            if (m_VideoTexture == null)
            {
                m_VideoTexture = new RenderTexture(m_VideoResolution.x, m_VideoResolution.y, 0);
                m_VideoTexture.Create();
            }

            m_VideoPlayer.renderMode = VideoRenderMode.RenderTexture;
            m_VideoPlayer.targetTexture = m_VideoTexture;
            m_VideoSurface.texture = m_VideoTexture;

            if (content.videoClip != null)
            {
                m_VideoPlayer.source = VideoSource.VideoClip;
                m_VideoPlayer.clip = content.videoClip;
            }
            else
            {
                m_VideoPlayer.source = VideoSource.Url;
                m_VideoPlayer.url = content.videoUrl;
            }

            m_VideoPlayer.Prepare();
        }

        void OnVideoPrepared(VideoPlayer player)
        {
            if (m_VideoSurface != null)
                FitAspect(m_VideoSurface, (int)player.width, (int)player.height);
            player.Play();
        }

        void PlaceInFrontOfHead()
        {
            var head = Camera.main != null ? Camera.main.transform : null;
            if (head == null)
                return;

            var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-6f)
                forward = Vector3.forward;
            forward.Normalize();

            var position = head.position + forward * m_Distance + Vector3.up * m_HeightOffset;
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward, Vector3.up));
        }

        static void SetText(TMP_Text label, string value)
        {
            if (label == null)
                return;
            label.text = value;
            label.gameObject.SetActive(!string.IsNullOrEmpty(value));
        }

        static void FitAspect(RawImage image, int width, int height)
        {
            if (width <= 0 || height <= 0)
                return;
            var fitter = image.GetComponent<AspectRatioFitter>();
            if (fitter != null)
                fitter.aspectRatio = (float)width / height;
        }
    }
}
