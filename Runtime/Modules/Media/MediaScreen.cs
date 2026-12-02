using System;
using System.IO;
using Evaveo.MRKit.Core;
using UnityEngine;
using UnityEngine.Video;

namespace Evaveo.MRKit.Media
{
    /// <summary>
    /// The generic part of a media panel: a <see cref="VideoPlayer"/> drawing into a <see cref="RenderTexture"/>
    /// (clip, or file in StreamingAssets / URL), play and pause, and the "cinema" pose of a screen standing behind a
    /// board (<see cref="PlaceCinema"/>). The XP owns the panel, the captions and which file goes with what; the
    /// tuning values stay serialized on the XP's component and are passed in.
    /// </summary>
    public sealed class MediaScreen : IDisposable
    {
        readonly VideoPlayer m_Player;
        readonly AudioSource m_Audio;
        readonly Vector2Int m_Resolution;
        RenderTexture m_Texture;
        double m_StartTime;

        /// <summary>The video reached its end (not raised by <see cref="Stop"/>).</summary>
        public event Action Ended;

        public MediaScreen(VideoPlayer player, AudioSource audio, Vector2Int resolution, string logName = "media")
        {
            m_Player = player;
            m_Audio = audio;
            m_Resolution = resolution;
            m_Player.playOnAwake = false;
            m_Player.isLooping = false;
            m_Player.renderMode = VideoRenderMode.RenderTexture;
            m_Player.audioOutputMode = VideoAudioOutputMode.AudioSource;
            m_Player.SetTargetAudioSource(0, m_Audio);
            m_Player.errorReceived += (_, message) => SandboxLog.Error($"{logName}: video error: {message}");
            m_Player.loopPointReached += _ => Ended?.Invoke();
            // One long video can serve several parts: start on this part as soon as the file is ready.
            m_Player.prepareCompleted += _ => m_Player.time = m_StartTime;
            m_Audio.playOnAwake = false;
            m_Audio.spatialBlend = 0f;
        }

        /// <summary>The file given to <see cref="Load"/> is not on disk (never known inside an APK).</summary>
        public bool MissingFile { get; private set; }

        public bool IsPrepared => m_Player.isPrepared;

        public bool IsPlaying => m_Player.isPlaying;

        public double Time => m_Player.time;

        public double Length => m_Player.length;

        /// <summary>The texture the video draws into, created on first use.</summary>
        public RenderTexture Texture
        {
            get
            {
                if (m_Texture == null)
                {
                    m_Texture = new RenderTexture(m_Resolution.x, m_Resolution.y, 0) { name = "Media Screen" };
                    m_Texture.Create();
                    m_Player.targetTexture = m_Texture;
                }
                return m_Texture;
            }
        }

        /// <summary>
        /// New source: <paramref name="clip"/> if set, else <paramref name="file"/> (a URL, or a path in
        /// StreamingAssets). Prepares it and starts at <paramref name="startTime"/>. False when the file is missing.
        /// </summary>
        public bool Load(VideoClip clip, string file, double startTime)
        {
            m_Player.Stop();
            m_StartTime = startTime;
            MissingFile = false;
            // The WebGL player cannot play an embedded VideoClip at all (Unity: "Embedded video clips are not
            // supported by the WebGL player") : always go through the URL there, even when a clip is assigned.
            if (clip != null && Application.platform == RuntimePlatform.WebGLPlayer)
            {
                if (string.IsNullOrWhiteSpace(file))
                {
                    MissingFile = true;
                    SandboxLog.Error($"media: clip '{clip.name}' sans fichier StreamingAssets pour WebGL, vidéo non jouée.");
                    return false;
                }
                clip = null;
            }
            if (clip != null)
            {
                m_Player.source = VideoSource.VideoClip;
                m_Player.clip = clip;
            }
            else
            {
                m_Player.source = VideoSource.Url;
                file = (file ?? string.Empty).Trim();
                var url = file.Contains("://") ? file : Path.Combine(Application.streamingAssetsPath, file);
                // Inside an APK StreamingAssets is not a folder, and in a browser (WebGL) it is a web address: File.Exists
                // was always false there, so the presentation video was declared missing and never played (2026-11-16).
                // Only checkable on disk elsewhere.
                MissingFile = Application.platform != RuntimePlatform.Android &&
                              Application.platform != RuntimePlatform.WebGLPlayer &&
                              !file.Contains("://") && !File.Exists(url);
                m_Player.url = url;
            }
            if (MissingFile)
                return false;
            m_Player.Prepare();
            return true;
        }

        public void SetPlaying(bool playing, float volume)
        {
            if (MissingFile)
                return;
            m_Audio.volume = volume;
            if (playing && !m_Player.isPlaying)
                m_Player.Play();
            else if (!playing && m_Player.isPlaying)
                m_Player.Pause();
        }

        /// <summary>The sound's volume, without touching play / pause (a voice-over ducks the video).</summary>
        public void SetVolume(float volume) => m_Audio.volume = volume;

        public void Seek(double time) => m_Player.time = time;

        public void Pause() => m_Player.Pause();

        public void Stop()
        {
            if (m_Player != null && (m_Player.isPlaying || m_Player.isPrepared))
                m_Player.Stop();
        }

        public void Dispose()
        {
            if (m_Texture != null)
                m_Texture.Release();
            m_Texture = null;
        }

        /// <summary>Bounds of the visible renderers of <paramref name="board"/>, in the board's own space.</summary>
        public static Bounds MeasureBoard(Transform board)
        {
            var bounds = new Bounds();
            var first = true;
            foreach (var r in board.GetComponentsInChildren<Renderer>())
            {
                if (r is LineRenderer || r is ParticleSystemRenderer || !r.enabled || r.forceRenderingOff)
                    continue;
                var b = r.bounds;
                for (var i = 0; i < 8; i++)
                {
                    var corner = board.InverseTransformPoint(new Vector3(
                        (i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z));
                    if (first)
                        bounds = new Bounds(corner, Vector3.zero);
                    else
                        bounds.Encapsulate(corner);
                    first = false;
                }
            }
            return bounds;
        }

        /// <summary>
        /// A cinema screen as long as the board, standing behind it (seen from <paramref name="camera"/>), upright and
        /// turned towards the viewer, its bottom edge <paramref name="lift"/> metres above the board.
        /// </summary>
        /// <param name="root">What moves: the panel's root, at <paramref name="baseScale"/> before scaling.</param>
        /// <param name="panel">The panel's own collider: gives its width and its bottom edge.</param>
        /// <param name="widthShare">Width of the screen as a share of the board's long side.</param>
        /// <param name="back">How far behind the board's centre, as a share of the board's depth.</param>
        public static void PlaceCinema(Transform root, Vector3 baseScale, BoxCollider panel, Transform board, Bounds boardBounds,
            Camera camera, float widthShare, float lift, float back, out Vector3 position, out Quaternion rotation)
        {
            var centre = board.TransformPoint(boardBounds.center);
            var size = Vector3.Scale(boardBounds.size, board.lossyScale);
            var length = Mathf.Max(size.x, size.z);
            var depth = Mathf.Min(size.x, size.z);

            var away = centre - camera.transform.position;
            away.y = 0f;
            if (away.sqrMagnitude < 1e-6f)
                away = board.forward;
            away.Normalize();
            rotation = Quaternion.LookRotation(away, Vector3.up);

            // Width of the panel at its prefab scale, then the scale that makes it as long as the board.
            root.localScale = baseScale;
            var width = panel == null ? 0f : panel.transform.TransformVector(new Vector3(panel.size.x, 0f, 0f)).magnitude;
            if (width > 1e-4f)
                root.localScale = baseScale * (widthShare * length / width);

            position = centre + away * (depth * back);
            root.SetPositionAndRotation(position, rotation);
            var bottom = panel == null
                ? root.position.y
                : panel.transform.TransformPoint(panel.center - new Vector3(0f, panel.size.y * 0.5f, 0f)).y;
            position.y += board.position.y + lift - bottom;
            root.position = position;
        }
    }
}
