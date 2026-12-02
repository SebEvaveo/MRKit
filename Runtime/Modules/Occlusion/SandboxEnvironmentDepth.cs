using Evaveo.MRKit.Core;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
#if !UNITY_WEBGL
using UnityEngine.XR.OpenXR.Features.Meta;
#endif

namespace Evaveo.MRKit.Occlusion
{
    /// <summary>
    /// Real objects (hands, arms, a mug on the table) hide the board.
    /// <para>
    /// AR Foundation 6 does NOT write the environment depth into the depth buffer: it only publishes
    /// it as shader globals (<see cref="ARShaderOcclusion"/>) for shaders that sample it. The board is
    /// URP Lit, so this puts a full-screen pass on the camera (Resources/SandboxEnvDepth) drawn before
    /// every opaque, which writes that depth into the buffer. Ordinary ZTest then does the rest.
    /// </para>
    /// </summary>
    public class SandboxEnvironmentDepth : MonoBehaviour
    {
        static readonly int k_WorldToTracking = Shader.PropertyToID("_SandboxWorldToTracking");
        static readonly int k_FlipV = Shader.PropertyToID("_SandboxDepthFlipV");
        static readonly int k_Bias = Shader.PropertyToID("_SandboxDepthBias");
        static readonly int k_Iterations = Shader.PropertyToID("_SandboxDepthIterations");
        static readonly int k_Opacity = Shader.PropertyToID("_Opacity");

        // All of these are applied live: tweak them in the Inspector during Play mode.
        [Tooltip("Real objects hide the board. Off = no occlusion at all and the depth sensor is stopped " +
                 "(saves GPU); same as the DEPTH: ON/OFF button.")]
        [SerializeField]
        bool m_OcclusionEnabled = true;

        [Header("Sensor")]
        [Tooltip("Quality of the headset's environment depth. Best = cleaner edges, a bit more GPU.")]
        [SerializeField]
        EnvironmentDepthMode m_DepthMode = EnvironmentDepthMode.Medium;

        [Tooltip("Smooths the depth over time: steadier edges, but it lags behind fast hand moves.")]
        [SerializeField]
        bool m_TemporalSmoothing = true;

        [Header("Occlusion")]
        [Tooltip("Pushes the real surface back (m). Lower: a hand hides the board even when touching it, " +
                 "but the real table may flicker through. Higher: no flicker, real objects must be further in front.")]
        [Range(0f, 0.15f)]
        [SerializeField]
        float m_Bias = 0.04f;

        [Tooltip("Sensor -> eye reprojection steps. More = more accurate edges at grazing angles (cheap).")]
        [Range(1, 6)]
        [SerializeField]
        int m_Iterations = 3;

        [Header("Debug")]
        [Tooltip("Paint the depth over the view (same as the DEPTH: DEBUG button).")]
        [SerializeField]
        bool m_ShowDebug;

        [Range(0f, 1f)]
        [SerializeField]
        float m_DebugOpacity = 0.55f;

        [Tooltip("Read the depth texture upside down. Off = Meta's reference convention; testing only.")]
        [SerializeField]
        bool m_FlipV;

        Material m_WriteMaterial;
        MeshRenderer m_Write;

        public bool OcclusionEnabled => m_OcclusionEnabled;

        /// <summary>
        /// Take the user's real hands OUT of the environment depth (Meta hand removal). Off by default: the real
        /// hand hides virtual things behind it. On when a virtual hand stands for the real one (physics hands):
        /// otherwise the real hand, at the same place, would hide the virtual hand that shows it.
        /// </summary>
        public static bool HandRemoval
        {
            get => Evaveo.MRKit.Core.Modules.OcclusionHints.HandRemoval;
            set => Evaveo.MRKit.Core.Modules.OcclusionHints.HandRemoval = value;
        }

        AROcclusionManager m_Occlusion;
        Transform m_TrackingSpace;
        MeshRenderer m_Debug;
        Mesh m_Triangle;
        bool m_HandRemovalSet;
        bool m_HandRemovalApplied;
        bool m_HandRemovalFailed;

        public string Describe()
        {
            if (m_Occlusion == null)
                return "off";
            if (!m_OcclusionEnabled)
                return "<color=#FF8080>DISABLED</color>";
            var state = m_Occlusion.subsystem is { running: true } ? $"{m_Occlusion.currentEnvironmentDepthMode}" : "starting";
            state += m_FlipV ? " flipV" : "";
            return m_Debug != null && m_Debug.enabled ? state + " <color=#FFD37C>(DEBUG VIEW)</color>" : state;
        }

        /// <summary>Called once the headset camera is known.</summary>
        public void Bind(Camera camera)
        {
            if (m_Occlusion != null || camera == null)
                return;
            if (Evaveo.MRKit.Desktop.DesktopMode.Active)
                return;   // Browser: no room depth (and AR managers on the desktop camera would only fail).
            if (Evaveo.MRKit.VR.VrMode.Active)
                return;   // Full VR: opaque virtual room, no real room to occlude with.

            // The camera's pose is tracked in its parent's local space: that parent IS tracking space,
            // the space the environment depth matrices are expressed in.
            m_TrackingSpace = camera.transform.parent;
            Application.onBeforeRender += PushWorldToTracking;
            SandboxLog.Info($"depth: {SystemInfo.graphicsDeviceType}, vertical flip {(m_FlipV ? "ON" : "OFF")}");
            PushWorldToTracking();

            var go = camera.gameObject;
            m_Occlusion = go.GetComponent<AROcclusionManager>();
            if (m_Occlusion == null)
                m_Occlusion = go.AddComponent<AROcclusionManager>();
            if (go.GetComponent<ARShaderOcclusion>() == null)
                go.AddComponent<ARShaderOcclusion>();

            var shader = Resources.Load<Shader>("SandboxEnvDepth");
            if (shader == null)
            {
                SandboxLog.Error("depth: shader Resources/SandboxEnvDepth missing");
                return;
            }

            // A 3-vertex mesh the shader turns into a full-screen triangle; huge bounds so it is never culled.
            m_Triangle = new Mesh { name = "Fullscreen Triangle", vertices = new Vector3[3], triangles = new[] { 0, 1, 2 } };
            m_Triangle.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);
            m_Write = AddFullscreen(camera.transform, "Environment Depth Write", shader);
            m_WriteMaterial = m_Write.sharedMaterial;

            var debugShader = Resources.Load<Shader>("SandboxEnvDepthDebug");
            if (debugShader != null)
            {
                m_Debug = AddFullscreen(camera.transform, "Environment Depth Debug", debugShader);
            }
            Apply();

            SandboxLog.Ok("depth: environment depth written to the depth buffer (real objects hide the board)");
        }

        /// <summary>
        /// Paints the depth the occlusion uses over the view: one colour per 50 cm (red near ->
        /// violet far), dark line every 10 cm, nothing where there is no data.
        /// </summary>
        public void ToggleDebug()
        {
            if (m_Debug == null)
            {
                SandboxLog.Warn("depth: debug view unavailable (no camera yet, or shader SandboxEnvDepthDebug missing)");
                return;
            }
            m_ShowDebug = !m_ShowDebug;
            Apply();
            SandboxLog.Info(m_ShowDebug
                ? "depth: DEBUG view on -- red <0.5 m, orange, yellow, green, cyan, blue, violet >3 m; lines every 10 cm"
                : "depth: debug view off");
        }

        /// <summary>Occlusion on / off; off also stops the depth sensor.</summary>
        public void ToggleOcclusion()
        {
            m_OcclusionEnabled = !m_OcclusionEnabled;
            Apply();
            SandboxLog.Info($"depth: occlusion {(m_OcclusionEnabled ? "ON" : "OFF (sensor stopped)")}");
        }

        /// <summary>Reads the depth texture the other way up (if the occlusion is upside down).</summary>
        public void ToggleFlipV()
        {
            m_FlipV = !m_FlipV;
            Apply();
            SandboxLog.Info($"depth: vertical flip {(m_FlipV ? "ON" : "OFF")} ({SystemInfo.graphicsDeviceType})");
        }

        /// <summary>Pushes the Inspector values to the occlusion manager and the shaders.</summary>
        void Apply()
        {
            Shader.SetGlobalFloat(k_FlipV, m_FlipV ? 1f : 0f);
            Shader.SetGlobalFloat(k_Iterations, m_Iterations);
            // Global: every pass that puts the real world back in the depth buffer uses the same push-back.
            Shader.SetGlobalFloat(k_Bias, m_Bias);
            if (m_Write != null)
                m_Write.enabled = m_OcclusionEnabled;
            if (m_Debug != null)
            {
                m_Debug.enabled = m_ShowDebug && m_OcclusionEnabled;
                m_Debug.sharedMaterial.SetFloat(k_Opacity, m_DebugOpacity);
            }
            if (m_Occlusion != null)
            {
                m_HandRemovalSet = false;   // A sensor restart may forget it: apply it again.
                var mode = m_OcclusionEnabled ? m_DepthMode : EnvironmentDepthMode.Disabled;
                if (m_Occlusion.requestedEnvironmentDepthMode != mode)
                    m_Occlusion.requestedEnvironmentDepthMode = mode;
                if (m_Occlusion.environmentDepthTemporalSmoothingRequested != m_TemporalSmoothing)
                    m_Occlusion.environmentDepthTemporalSmoothingRequested = m_TemporalSmoothing;
            }
        }

        void OnValidate()
        {
            if (Application.isPlaying)
                Apply();
        }

        MeshRenderer AddFullscreen(Transform camera, string objectName, Shader shader)
        {
            var go = new GameObject(objectName);
            go.transform.SetParent(camera, false);
            go.AddComponent<MeshFilter>().sharedMesh = m_Triangle;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = new Material(shader);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        /// <summary>Latest possible, right before rendering, so an origin move this frame is included.</summary>
        void PushWorldToTracking()
        {
            Shader.SetGlobalMatrix(k_WorldToTracking, m_TrackingSpace != null ? m_TrackingSpace.worldToLocalMatrix : Matrix4x4.identity);
        }

        void OnDestroy()
        {
            Application.onBeforeRender -= PushWorldToTracking;
        }

        void Update()
        {
            // The subsystem only exists once the manager has started. Hands stay IN the depth unless HandRemoval.
#if !UNITY_WEBGL   // No Meta OpenXR in a browser build.
            if ((m_HandRemovalSet && m_HandRemovalApplied == HandRemoval) || m_Occlusion == null
                || m_Occlusion.subsystem is not MetaOpenXROcclusionSubsystem { running: true } meta)
                return;
            var result = meta.TrySetHandRemovalEnabled(HandRemoval);
            if (!UnityEngine.XR.OpenXR.NativeTypes.XrResultExtensions.IsSuccess(result))
            {
                // Not ready yet (or unsupported): try again next frame, say it once.
                if (!m_HandRemovalFailed)
                    SandboxLog.Warn($"depth: hand removal {(HandRemoval ? "ON" : "OFF")} refused ({result}), retrying");
                m_HandRemovalFailed = true;
                return;
            }
            m_HandRemovalFailed = false;
            m_HandRemovalApplied = HandRemoval;
            m_HandRemovalSet = true;
            SandboxLog.Info($"depth: real hands {(HandRemoval ? "REMOVED from" : "kept in")} the depth");
#endif
        }
    }
}
