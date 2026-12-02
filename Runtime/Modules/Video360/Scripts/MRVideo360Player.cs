using System;
using System.IO;
using Evaveo.MRKit.Core;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.Video;

namespace Evaveo.MRKit.Video360
{
    /// <summary>
    /// Full-immersion 360 video (mono equirectangular): the passthrough is covered by the skybox, which shows the
    /// video through the Skybox/Panoramic material <see cref="m_SkyboxMaterial"/> — no mesh. Everything is restored
    /// on <see cref="Close"/>. Local by default; an XP that wants the same view on every headset shares
    /// <see cref="State"/> (<see cref="Video360State.Encode"/>) through its host and calls <see cref="Apply"/>.
    /// </summary>
    [RequireComponent(typeof(VideoPlayer))]
    [RequireComponent(typeof(AudioSource))]
    public sealed class MRVideo360Player : MonoBehaviour, Evaveo.MRKit.Core.Modules.IImmersiveView
    {
        [Tooltip("Skybox/Panoramic material supplied by the XP (e.g. Experis: M_Video360_Skybox_Experis). Its texture is set at runtime.")]
        [SerializeField]
        Material m_SkyboxMaterial;

        [Tooltip("Camera whose background becomes the video (the XR main camera). Empty: Camera.main.")]
        [SerializeField]
        Camera m_Camera;

        [Tooltip("Hidden while immersed (board, panels...). The kit does not guess what the XP shows.")]
        [SerializeField]
        GameObject[] m_HideWhileImmersed = Array.Empty<GameObject>();

        [Tooltip("Turns the video around the vertical axis, in degrees (where its front faces).")]
        [SerializeField, Range(0f, 360f)]
        float m_Yaw;

        [Tooltip("Video render texture size, in pixels (2:1 for equirectangular).")]
        [SerializeField]
        Vector2Int m_Resolution = new(4096, 2048);

        [Tooltip("Volume.")]
        [SerializeField, Range(0f, 1f)]
        float m_Volume = 0.8f;

        [Tooltip("No sound at all: the audio track is not even decoded.")]
        [SerializeField]
        bool m_Muted = true;

        [Tooltip("Applied state: seek when the player is more than this off the expected time, in seconds. Not too small: " +
                 "each seek flushes the decoder (black frame), and a 4K clip that starts slowly would seek forever.")]
        [SerializeField, Range(0.5f, 10f)]
        float m_SeekTolerance = 3f;

        [Tooltip("Shortest time between two drift seeks, in seconds.")]
        [SerializeField, Range(1f, 30f)]
        float m_SeekCooldown = 5f;

        [Tooltip("Loop the clip.")]
        [SerializeField]
        bool m_Loop;

        [Tooltip("Hexagon transition (shader GodMode/Kit/Video360 Hex), in seconds: the video grows from the floor up on " +
                 "open, and goes back down on close. 0: no transition. The look is set on the material.")]
        [SerializeField, Range(0f, 10f)]
        float m_TransitionDuration = 1.2f;

        static readonly int k_MainTex = Shader.PropertyToID("_MainTex");
        static readonly int k_Rotation = Shader.PropertyToID("_Rotation");
        static readonly int k_Reveal = Shader.PropertyToID("_Reveal");

        float m_Reveal;          // 0 passthrough .. 1 video.
        bool m_ObjectsHidden;
        bool m_FirstFrameSeen;   // The hexagons must not grow on a black render texture.

        VideoPlayer m_Player;
        AudioSource m_Audio;
        RenderTexture m_Texture;
        Video360State m_Applied = Video360State.Closed;
        float m_AppliedAt;
        float m_LastSeekAt = float.NegativeInfinity;
        bool m_Immersed;
        Material m_SavedSkybox;
        CameraClearFlags m_SavedFlags;
        bool[] m_SavedActive = Array.Empty<bool>();
        AsyncOperationHandle<VideoClip> m_ClipHandle;   // Clip loaded by Addressables key, released on change / destroy.
        bool m_Ended;   // Finished already raised for this opening: the stopped player is not restarted.

        // Within this of the clip's length (seconds), the clip counts as finished.
        const double k_EndMargin = 0.25;

        /// <summary>Fired when the clip reaches its end (not looping). The host of a shared XP turns it into a state.</summary>
        public event Action Finished;

        public bool IsOpen => m_Applied.IsOpen;

        /// <summary>What this player shows now, time read from the video.</summary>
        public Video360State State => m_Applied.IsOpen
            ? new Video360State { Clip = m_Applied.Clip, Playing = m_Applied.Playing, Time = m_Player.isPrepared ? m_Player.time : m_Applied.Time }
            : Video360State.Closed;

        void Awake()
        {
            m_Player = GetComponent<VideoPlayer>();
            m_Audio = GetComponent<AudioSource>();
            m_Player.playOnAwake = false;
            m_Player.renderMode = VideoRenderMode.RenderTexture;
            if (m_Muted)
            {
                m_Player.audioOutputMode = VideoAudioOutputMode.None;
                m_Audio.mute = true;
            }
            else
            {
                m_Player.audioOutputMode = VideoAudioOutputMode.AudioSource;
                m_Player.SetTargetAudioSource(0, m_Audio);
            }
            m_Player.errorReceived += (_, message) => SandboxLog.Error($"video360: {message}");
            m_Player.loopPointReached += _ => RaiseFinished();
            m_Player.prepareCompleted += _ =>
            {
                // The applied time starts counting when the clip can play, not while a big file was opening.
                m_AppliedAt = UnityEngine.Time.unscaledTime;
                Sync(true);
            };
            m_Audio.playOnAwake = false;
            m_Audio.spatialBlend = 0f;
            if (m_SkyboxMaterial == null)
                SandboxLog.Error("video360: no skybox material on MRVideo360Player");
        }

        void OnDestroy()
        {
            SetImmersed(false);
            ReleaseClip();
            if (m_Texture != null)
                m_Texture.Release();
        }

        /// <summary>Opens <paramref name="clip"/> (StreamingAssets-relative path or URL) and plays it from the start.</summary>
        public void Play(string clip) => Apply(new Video360State { Clip = clip, Playing = true });

        public void Pause() => Apply(WithPlaying(false));
        public void Resume() => Apply(WithPlaying(true));
        public void Seek(double time) { var s = State; s.Time = Math.Max(0, time); Apply(s); }
        public void Close() => Apply(Video360State.Closed);

        /// <summary>
        /// Raised by <see cref="RequestQuit"/>: the user asks to leave the video (desktop « Quitter » button). A shared XP
        /// turns it into its own state; with no listener the player simply closes.
        /// </summary>
        public event Action QuitRequested;

        /// <summary>The user wants out of the 360 video: asks the XP (<see cref="QuitRequested"/>), else closes.</summary>
        public void RequestQuit()
        {
            if (QuitRequested != null)
                QuitRequested();
            else
                Close();
        }

        Video360State WithPlaying(bool playing) { var s = State; s.Playing = playing; return s; }

        /// <summary>Shows <paramref name="state"/> (local call, or a state received from the host).</summary>
        public void Apply(Video360State state)
        {
            var clipChanged = state.Clip != m_Applied.Clip;
            if (clipChanged || !state.IsOpen || state.Time < m_Applied.Time)
                m_Ended = false;   // A new opening, or sent back before the end: it can finish again.
            m_Applied = state;
            m_AppliedAt = UnityEngine.Time.unscaledTime;
            if (!state.IsOpen)
            {
                // Pause, not Stop: the last frame stays in the hexagons while they close. Stopped in SetImmersed(false).
                m_Player.Pause();
                m_Audio.Stop();
                if (m_TransitionDuration <= 0f || !m_FirstFrameSeen)
                    SetImmersed(false);   // Nothing shown yet (or no transition): leave at once.
                return;   // Otherwise Update closes the hexagons, then leaves the immersion.
            }
            SetImmersed(true);
            if (clipChanged)
            {
                m_Player.Stop();
                m_Player.isLooping = m_Loop;
                ReleaseClip();
                if (IsAddressKey(state.Clip))
                {
                    LoadAddressable(state.Clip);
                    return;   // Prepared once the clip is loaded; prepareCompleted syncs.
                }
                m_Player.source = VideoSource.Url;
                m_Player.url = ToUrl(state.Clip);
                m_Player.Prepare();
                return;   // prepareCompleted syncs.
            }
            Sync(true);
        }

        void Update()
        {
            if (m_Applied.IsOpen && m_Applied.Playing && m_Player.isPrepared && !m_Loop)
                Sync(false);
            if (m_Immersed)
                UpdateReveal();
        }

        /// <summary>Moves the hexagon reveal towards open / closed; leaves the immersion once fully closed.</summary>
        void UpdateReveal()
        {
            // Opening: wait for the decoder to have written a frame into the render texture. Preparing a 4K clip takes
            // longer than the transition, so without this the hexagons opened on black and the video only appeared after.
            if (m_Applied.IsOpen && !m_FirstFrameSeen)
            {
                if (!m_Player.isPrepared || (m_Applied.Playing && m_Player.frame <= 0))
                    return;
                m_FirstFrameSeen = true;
            }
            var target = m_Applied.IsOpen ? 1f : 0f;
            m_Reveal = m_TransitionDuration <= 0f
                ? target
                : Mathf.MoveTowards(m_Reveal, target, UnityEngine.Time.unscaledDeltaTime / m_TransitionDuration);
            m_SkyboxMaterial.SetFloat(k_Rotation, m_Yaw);
            m_SkyboxMaterial.SetFloat(k_Reveal, m_Reveal);
            // The XP's objects go once the video covers everything, and only come back once it is fully gone
            // (SetImmersed(false)): during the closing they stay hidden, the room shows between the hexagons.
            if (m_Applied.IsOpen && m_Reveal >= 1f)
                SetObjectsHidden(true);
            if (!m_Applied.IsOpen && m_Reveal <= 0f)
                SetImmersed(false);
        }

        void SetObjectsHidden(bool hidden)
        {
            if (hidden == m_ObjectsHidden)
                return;
            m_ObjectsHidden = hidden;
            if (hidden)
            {
                m_SavedActive = new bool[m_HideWhileImmersed.Length];
                for (var i = 0; i < m_HideWhileImmersed.Length; i++)
                {
                    var go = m_HideWhileImmersed[i];
                    if (go == null) continue;
                    m_SavedActive[i] = go.activeSelf;
                    go.SetActive(false);
                }
            }
            else
            {
                for (var i = 0; i < m_HideWhileImmersed.Length && i < m_SavedActive.Length; i++)
                    if (m_HideWhileImmersed[i] != null)
                        m_HideWhileImmersed[i].SetActive(m_SavedActive[i]);
            }
        }

        /// <summary>Brings the player to the applied state: play / pause, and seek when it drifted (or when forced).</summary>
        void Sync(bool force)
        {
            if (!m_Player.isPrepared || m_Ended)
                return;
            var now = UnityEngine.Time.unscaledTime;
            var expected = m_Applied.TimeAfter(now - m_AppliedAt);
            // The end, by time as well: loopPointReached alone was missed on the headset (a drift seek past the end, or
            // the stopped player restarted below), and the viewer stayed in the video.
            var length = m_Player.length;
            if (!m_Loop && m_Applied.Playing && length > 0
                && (m_Player.time >= length - k_EndMargin || expected >= length + k_EndMargin))
            {
                RaiseFinished();
                return;
            }
            var seek = force
                ? Video360State.NeedsSeek(m_Player.time, expected, 0.05)
                : Video360State.ShouldSeek(m_Player.time, expected, m_SeekTolerance, now - m_LastSeekAt, m_SeekCooldown);
            if (seek && m_Player.canSetTime)
            {
                m_Player.time = expected;
                m_LastSeekAt = now;
            }
            m_Audio.volume = m_Muted ? 0f : m_Volume;
            if (m_Applied.Playing && !m_Player.isPlaying)
                m_Player.Play();
            else if (!m_Applied.Playing && m_Player.isPlaying)
                m_Player.Pause();
        }

        /// <summary>Once per opening: the player pauses on its last frame, then <see cref="Finished"/>.</summary>
        void RaiseFinished()
        {
            if (m_Loop || m_Ended || !m_Applied.IsOpen)
                return;
            m_Ended = true;
            m_Player.Pause();
            Finished?.Invoke();
        }

        void SetImmersed(bool on)
        {
            if (on == m_Immersed || m_SkyboxMaterial == null)
                return;
            var cam = m_Camera != null ? m_Camera : Camera.main;
            m_Immersed = on;
            if (on)
            {
                if (m_Texture == null)
                {
                    m_Texture = new RenderTexture(m_Resolution.x, m_Resolution.y, 0) { name = "Video360" };
                    m_Player.targetTexture = m_Texture;
                }
                // A fresh render texture holds garbage until the first decoded frame lands in it.
                var active = RenderTexture.active;
                RenderTexture.active = m_Texture;
                GL.Clear(false, true, Color.black);
                RenderTexture.active = active;
                m_SkyboxMaterial.SetTexture(k_MainTex, m_Texture);
                m_FirstFrameSeen = false;
                m_Reveal = m_TransitionDuration <= 0f ? 1f : 0f;
                m_SkyboxMaterial.SetFloat(k_Reveal, m_Reveal);
                m_SavedSkybox = RenderSettings.skybox;
                RenderSettings.skybox = m_SkyboxMaterial;
                if (cam != null)
                {
                    m_SavedFlags = cam.clearFlags;
                    cam.clearFlags = CameraClearFlags.Skybox;
                }
            }
            else
            {
                if (!m_Applied.IsOpen)
                    m_Player.Stop();
                SetObjectsHidden(false);
                RenderSettings.skybox = m_SavedSkybox;
                if (cam != null)
                    cam.clearFlags = m_SavedFlags;
            }
        }

        /// <summary>
        /// A clip without folder nor extension (« 01_Dechargement_des_camions ») is an Addressables address of a
        /// VideoClip; anything else is a StreamingAssets-relative path or a URL. Addressables group of the videos:
        /// uncompressed bundles (Android cannot stream a VideoClip out of a compressed bundle).
        /// </summary>
        public static bool IsAddressKey(string clip) =>
            !string.IsNullOrEmpty(clip) && clip.IndexOfAny(new[] { '/', '\\', ':' }) < 0 && !Path.HasExtension(clip);

        void LoadAddressable(string key)
        {
            m_ClipHandle = Addressables.LoadAssetAsync<VideoClip>(key);
            var handle = m_ClipHandle;
            handle.Completed += h =>
            {
                if (!m_ClipHandle.Equals(handle) || m_Applied.Clip != key)
                    return;   // Superseded (another clip, or closed) while loading; already released.
                if (h.Status != AsyncOperationStatus.Succeeded || h.Result == null)
                {
                    SandboxLog.Error($"video360: no Addressables VideoClip at '{key}'");
                    return;
                }
                m_Player.source = VideoSource.VideoClip;
                m_Player.clip = h.Result;
                m_Player.Prepare();
            };
        }

        void ReleaseClip()
        {
            if (!m_ClipHandle.IsValid())
                return;
            m_Player.clip = null;
            Addressables.Release(m_ClipHandle);
            m_ClipHandle = default;
        }

        static string ToUrl(string clip) =>
            clip.Contains("://") ? clip : Path.Combine(Application.streamingAssetsPath, clip);
    }
}
