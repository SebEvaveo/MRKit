using System.Collections.Generic;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Permissions;
using Evaveo.MRKit.UI;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Meta;

namespace Evaveo.MRKit.Platform.Meta
{
    /// <summary>
    /// Image de la pièce réelle pour le flou des panneaux (<see cref="MRPanelBlur"/>), sur Quest 3 / 3S : caméra gauche du
    /// casque, lue directement sur la carte graphique. Demande l'autorisation caméra du casque au visiteur ; refusée, ou sur un
    /// autre casque, la pièce reste nette derrière les panneaux. L'image n'est ni enregistrée ni envoyée.
    /// Prérequis : option « Camera Image Support » de la feature OpenXR « Meta Quest: Camera (Passthrough) », Vulkan.
    /// </summary>
    public sealed class MetaRoomImage : MonoBehaviour, IMRRoomImage
    {
        [Tooltip("Place de la caméra gauche par rapport au milieu des yeux (m). Le casque ne la donne pas à Unity : valeur relevée à l'œil, à ajuster au casque.")]
        [SerializeField] Vector3 m_CameraOffset = new(-0.032f, -0.017f, 0.062f);
        [Tooltip("Inclinaison de la caméra vers le bas (°).")]
        [SerializeField, Range(-10f, 30f)] float m_CameraPitch = 11f;
        [Tooltip("Retard de l'image de la caméra (s) : elle est recalée sur la position qu'avait la tête à ce moment-là.")]
        [SerializeField, Range(0f, 0.15f)] float m_Latency = 0.04f;
        [Tooltip("Cocher si l'image de la pièce apparaît la tête en bas derrière les panneaux.")]
        [SerializeField] bool m_FlipY = true;

        readonly Queue<(float time, Matrix4x4 pose)> m_Head = new();
        Matrix4x4 m_Pose = Matrix4x4.identity;

#if UNITY_ANDROID && !UNITY_EDITOR
        const string k_Permission = "horizonos.permission.HEADSET_CAMERA";

        ARCameraManager m_Manager;
        MetaOpenXRCameraSubsystem m_Subsystem;
        Texture2D m_Image;
        XRTextureDescriptor m_Held;
        bool m_Holding, m_Ready;
        Vector4 m_Intrinsics;

        System.Collections.IEnumerator Start()
        {
            // La caméra du casque démarre avec la session AR, parfois après la scène.
            while (m_Subsystem == null)
            {
                if (m_Manager == null) m_Manager = FindFirstObjectByType<ARCameraManager>();
                if (m_Manager != null && m_Manager.subsystem != null)
                {
                    m_Subsystem = m_Manager.subsystem as MetaOpenXRCameraSubsystem;
                    if (m_Subsystem == null) yield break;   // autre casque
                    if (m_Subsystem.running) break;
                    m_Subsystem = null;
                }
                yield return null;
            }
            var feature = OpenXRSettings.Instance != null ? OpenXRSettings.Instance.GetFeature<ARCameraFeature>() : null;
            if (feature == null || !feature.cameraImageSupportEnabled)
            {
                MRKitLog.Info("Flou de la pièce : « Camera Image Support » non coché dans ce build, la pièce reste nette.");
                yield break;
            }
            var had = UnityEngine.Android.Permission.HasUserAuthorizedPermission(k_Permission);
            var answered = false;
            PermissionQueue.Request(k_Permission, () => { m_Ready = true; answered = true; }, _ => answered = true);
            while (!answered) yield return null;
            if (!m_Ready)
            {
                MRKitLog.Info("Flou de la pièce : caméra refusée, la pièce reste nette derrière les panneaux.");
                yield break;
            }
            if (!had)
            {
                // Le sous-système ne lit l'autorisation qu'à son démarrage : une relance, une seule fois.
                m_Ready = false;
                m_Manager.enabled = false;
                yield return null;
                m_Manager.enabled = true;
                yield return null;
                m_Ready = true;
            }
        }

        void OnEnable()
        {
            MRPanelBlur.Room = this;
            RenderPipelineManager.endCameraRendering += Release;
        }

        void OnDisable()
        {
            if (ReferenceEquals(MRPanelBlur.Room, this)) MRPanelBlur.Room = null;
            RenderPipelineManager.endCameraRendering -= Release;
            Release(default, null);
        }

        void OnDestroy()
        {
            if (m_Image != null) Destroy(m_Image);
        }

        void Release(ScriptableRenderContext context, Camera cam)
        {
            if (!m_Holding) return;
            m_Holding = false;
            m_Subsystem.ReleaseGpuImage(m_Held);
        }

        public bool TryGet(Camera cam, out Texture image, out Matrix4x4 worldToCamera, out Vector4 intrinsics, out bool flipY)
        {
            image = null;
            worldToCamera = Matrix4x4.identity;
            intrinsics = m_Intrinsics;
            flipY = m_FlipY;
            if (!m_Ready || m_Holding || m_Subsystem == null || !m_Subsystem.running) return false;
            if (m_Intrinsics == Vector4.zero)
            {
                if (!m_Subsystem.TryGetIntrinsics(out var i) || i.resolution.x <= 0 || i.resolution.y <= 0) return false;
                m_Intrinsics = intrinsics = new Vector4(i.focalLength.x / i.resolution.x, i.focalLength.y / i.resolution.y,
                    i.principalPoint.x / i.resolution.x, i.principalPoint.y / i.resolution.y);
            }
            if (!m_Subsystem.TryAcquireLatestGpuImage(out m_Held)) return false;
            m_Holding = true;
            if (m_Image == null)
            {
                m_Image = Texture2D.CreateExternalTexture(m_Held.width, m_Held.height, m_Held.format, false, false, m_Held.nativeTexture);
                m_Image.wrapMode = TextureWrapMode.Clamp;
            }
            else m_Image.UpdateExternalTexture(m_Held.nativeTexture);
            image = m_Image;
            worldToCamera = WorldToCamera(m_Pose, m_CameraOffset, m_CameraPitch);
            return true;
        }
#else
        public bool TryGet(Camera cam, out Texture image, out Matrix4x4 worldToCamera, out Vector4 intrinsics, out bool flipY)
        {
            image = null;
            worldToCamera = WorldToCamera(m_Pose, m_CameraOffset, m_CameraPitch);
            intrinsics = Vector4.zero;
            flipY = m_FlipY;
            return false;   // pas de caméra de casque dans l'Editor ni par le Link
        }
#endif

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null) return;
            var now = Time.unscaledTime;
            m_Head.Enqueue((now, Matrix4x4.TRS(cam.transform.position, cam.transform.rotation, Vector3.one)));
            while (m_Head.Count > 0 && m_Head.Peek().time <= now - m_Latency) m_Pose = m_Head.Dequeue().pose;
        }

        /// <summary>Monde → caméra du casque, d'après la pose de la tête et la place de la caméra sur le casque.</summary>
        public static Matrix4x4 WorldToCamera(Matrix4x4 head, Vector3 offset, float pitchDown) =>
            (head * Matrix4x4.TRS(offset, Quaternion.Euler(pitchDown, 0f, 0f), Vector3.one)).inverse;
    }
}
