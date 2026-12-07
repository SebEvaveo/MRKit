using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Hands;

namespace Evaveo.MRKit.Platform.Pico
{
    /// <summary>
    /// Rayon et pincement des mains sur PICO. Le rig du Kit lit le pincement, le rayon et la sélection sur les
    /// périphériques <see cref="MetaAimHand"/> (extension XR_FB_hand_tracking_aim), que le runtime PICO ne fournit
    /// pas. Ce composant crée ces deux périphériques et les nourrit avec le rayon et le pincement du système PICO
    /// (XR_EXT_hand_interaction, « Hand Interaction Profile », PICO 4 Ultra) ; à défaut, avec les articulations de
    /// XR Hands (pincement = distance pouce-index, rayon = de l'épaule estimée vers la base du pincement). Les
    /// liaisons du rig restent les mêmes sur les deux casques.
    /// </summary>
    public sealed class PicoAimHands : MonoBehaviour
    {
        [SerializeField, Tooltip("Distance pouce-index (m) en dessous de laquelle le pincement est complet.")]
        float m_PinchClosed = 0.03f;   // Articulations PICO : ~3 cm entre pouce et index pincés à fond (mesuré).

        [SerializeField, Tooltip("Distance pouce-index (m) au-dessus de laquelle il n'y a aucun pincement.")]
        float m_PinchOpen = 0.065f;

        [SerializeField, Tooltip("Épaule estimée sous la tête (m).")]
        float m_ShoulderDrop = 0.15f;

        [SerializeField, Tooltip("Épaule estimée sur le côté de la tête (m).")]
        float m_ShoulderWidth = 0.18f;

        [SerializeField, Tooltip("Écart maximal (m) entre le rayon du système et le poignet suivi : au-delà, la pose du système est périmée.")]
        float m_MaxPointerFromWrist = 0.3f;

        [SerializeField, Tooltip("Journal des mains toutes les N secondes (0 = jamais) : suivi, pincement, rayon, mode d'entrée.")]
        float m_LogEvery = 2f;

        XRHandSubsystem m_Hands;
        float m_NextLog;
        static readonly List<XRHandSubsystem> s_Subsystems = new();

        void Update()
        {
            if (Application.isEditor) return;
            if (m_Hands == null || !m_Hands.running)
            {
                SubsystemManager.GetSubsystems(s_Subsystems);
                m_Hands = s_Subsystems.Find(s => s.running);
                if (m_Hands == null) return;
            }
            if (MetaAimHand.left == null) MetaAimHand.left = MetaAimHand.CreateHand(InputDeviceCharacteristics.Left);
            if (MetaAimHand.right == null) MetaAimHand.right = MetaAimHand.CreateHand(InputDeviceCharacteristics.Right);
            var head = HeadPose();
            var left = Feed(MetaAimHand.left, m_Hands.leftHand, head, -1f);
            var right = Feed(MetaAimHand.right, m_Hands.rightHand, head, 1f);
            if (m_LogEvery > 0f && Time.unscaledTime >= m_NextLog)
            {
                m_NextLog = Time.unscaledTime + m_LogEvery;
                Evaveo.MRKit.Core.MRKitLog.Info($"pico hands: mode={UnityEngine.XR.Interaction.Toolkit.Inputs.XRInputModalityManager.currentInputMode.Value} " +
                                           $"head={head.position:F2} L={left} [{Seen(MetaAimHand.left)}] R={right} [{Seen(MetaAimHand.right)}] {Drawn()}");
            }
        }

        string Feed(MetaAimHand device, XRHand hand, Pose head, float side)
        {
            if (device == null) return "no device";
            // Rayon et pincement du système (ceux de ses propres menus), quand le runtime les donne.
            var system = UnityEngine.InputSystem.InputSystem.GetDevice<UnityEngine.XR.OpenXR.Features.Interactions.HandInteractionProfile.HandInteraction>(
                side < 0f ? UnityEngine.InputSystem.CommonUsages.LeftHand : UnityEngine.InputSystem.CommonUsages.RightHand);
            // Le runtime garde parfois le pointeur « suivi » avec une pose figée (0 ; 1,17 ; 0) alors que la main est
            // perdue : le laser partait d'un point fixe (PICO, 2026-12-04). Retenu seulement près du poignet suivi.
            var pointer = system != null && system.pointer.isTracked.isPressed ? system.pointer.position.ReadValue() : Vector3.zero;
            if (system != null && system.pointer.isTracked.isPressed && hand.isTracked &&
                hand.GetJoint(XRHandJointID.Wrist).TryGetPose(out var wrist) &&
                Vector3.Distance(wrist.position, pointer) <= m_MaxPointerFromWrist)
            {
                var aim = new Pose(pointer, system.pointer.rotation.ReadValue());
                // Pincé selon le système (bouton), même si la valeur continue plafonne sous le seuil (0,70 relevé).
                var value = Mathf.Max(system.pinchValue.ReadValue(), system.pointerActivateValue.ReadValue());
                if (system.pinchTouched.isPressed || system.pointerActivated.isPressed) value = 1f;
                var systemFlags = MetaAimFlags.Computed | MetaAimFlags.Valid;
                if (value >= MetaAimHand.pressThreshold) systemFlags |= MetaAimFlags.IndexPinching;
                device.UpdateHand(true, systemFlags, aim, value, 0f, 0f, 0f);
                Resync(device, true, systemFlags, value);
                return $"system pinch {value:F2} aim {aim.position:F2}";
            }
            if (!hand.isTracked ||
                !hand.GetJoint(XRHandJointID.ThumbTip).TryGetPose(out var thumb) ||
                !hand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out var index) ||
                !hand.GetJoint(XRHandJointID.IndexProximal).TryGetPose(out var knuckle) ||
                !hand.GetJoint(XRHandJointID.ThumbProximal).TryGetPose(out var thumbBase))
            {
                device.UpdateHand(false, MetaAimFlags.None, Pose.identity, 0f, 0f, 0f, 0f);
                Resync(device, false, MetaAimFlags.None, 0f);
                return hand.isTracked ? "tracked, joints missing" : "not tracked";
            }
            var pinch = Mathf.InverseLerp(m_PinchOpen, m_PinchClosed, Vector3.Distance(thumb.position, index.position));
            var right = Vector3.ProjectOnPlane(head.rotation * Vector3.right, Vector3.up).normalized;
            var shoulder = head.position + Vector3.down * m_ShoulderDrop + right * (side * m_ShoulderWidth);
            var origin = Vector3.Lerp(knuckle.position, thumbBase.position, 0.5f);
            var direction = origin - shoulder;
            if (direction.sqrMagnitude < 1e-6f) direction = head.rotation * Vector3.forward;
            var flags = MetaAimFlags.Computed | MetaAimFlags.Valid;
            if (pinch >= MetaAimHand.pressThreshold) flags |= MetaAimFlags.IndexPinching;
            device.UpdateHand(true, flags, new Pose(origin, Quaternion.LookRotation(direction, Vector3.up)), pinch, 0f, 0f, 0f);
            Resync(device, true, flags, pinch);
            return $"pinch {pinch:F2} aim {origin:F2}->{direction.normalized:F2}";
        }

        /// <summary>
        /// <see cref="MetaAimHand.UpdateHand"/> sends tracked, flags and « pressed » only when they change, judged from its
        /// own memory. When the Input System resets the device (focus lost: permission dialog, system menu, headset
        /// taken off), they fall back to their defaults and that memory does not know: the hand stayed « not tracked »
        /// for the rig (no ray, no pinch) while it was fed as tracked, until tracking was lost and found again (PICO
        /// logs, 2026-12-04 : <c>tracked=False flags=3</c>). The device's state is compared with what is fed, and sent
        /// again where they differ (the state read here is the previous frame's: a change is sent twice, harmless).
        /// </summary>
        static void Resync(MetaAimHand device, bool tracked, MetaAimFlags flags, float pinch)
        {
            if (device.isTracked.isPressed != tracked)
            {
                var state = tracked ? (int)(InputTrackingState.Position | InputTrackingState.Rotation) : 0;
                UnityEngine.InputSystem.InputSystem.QueueDeltaStateEvent(device.trackingState, state);
                UnityEngine.InputSystem.InputSystem.QueueDeltaStateEvent(device.isTracked, tracked);
            }
            if (device.aimFlags.ReadValue() != (int)flags)
                UnityEngine.InputSystem.InputSystem.QueueDeltaStateEvent(device.aimFlags, (int)flags);
            var pressed = pinch > MetaAimHand.pressThreshold;
            if (device.indexPressed.isPressed != pressed)
                UnityEngine.InputSystem.InputSystem.QueueDeltaStateEvent(device.indexPressed, pressed);
        }

        /// <summary>The aim device as the rig reads it (HandAimRayGuard): tracked, flags.</summary>
        static string Seen(MetaAimHand d) =>
            d == null ? "null" : $"added={d.added} tracked={d.isTracked.isPressed} flags={d.aimFlags.ReadValue()}";

        /// <summary>What is actually drawn: rays (LineVisual) and hand meshes.</summary>
        static string Drawn()
        {
            var rays = "";
            foreach (var line in FindObjectsByType<LineRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (line.name == "LineVisual")
                    rays += $"{line.transform.parent?.name}:{(line.gameObject.activeInHierarchy ? (line.enabled ? line.positionCount.ToString() : "off") : "inactive")} ";
            int hands = 0, shown = 0;
            foreach (var mesh in FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                hands++;
                if (mesh.enabled && mesh.gameObject.activeInHierarchy) shown++;
            }
            return $"rays[{rays.Trim()}] handMeshes {shown}/{hands}";
        }

        /// <summary>Head pose in tracking space, the space of the hand joints and of the aim devices.</summary>
        static Pose HeadPose()
        {
            var headDevice = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            headDevice.TryGetFeatureValue(CommonUsages.devicePosition, out var position);
            if (!headDevice.TryGetFeatureValue(CommonUsages.deviceRotation, out var rotation)) rotation = Quaternion.identity;
            return new Pose(position, rotation);
        }
    }
}
