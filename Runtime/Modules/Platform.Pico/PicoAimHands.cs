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
        [SerializeField, Tooltip("Distance pouce-index (m) à partir de laquelle la main pince. Doigts collés = ~3 cm (articulations PICO, mesuré).")]
        float m_PinchPress = 0.042f;

        [SerializeField, Tooltip("Distance pouce-index (m) au-dessus de laquelle un pincement en cours est lâché.")]
        float m_PinchRelease = 0.055f;

        [SerializeField, Tooltip("Distance pouce-index (m) au-dessus de laquelle il n'y a aucun pincement, même si le système en voit un.")]
        float m_PinchOpen = 0.065f;

        [SerializeField, Tooltip("Main perdue pendant un pincement (doigts masqués l'un par l'autre) : pincement et visée tenus encore ce temps (s).")]
        float m_LostHold = 0.2f;

        [SerializeField, Tooltip("Épaule estimée sous la tête (m).")]
        float m_ShoulderDrop = 0.15f;

        [SerializeField, Tooltip("Épaule estimée sur le côté de la tête (m).")]
        float m_ShoulderWidth = 0.18f;

        [SerializeField, Tooltip("Écart maximal (m) entre le rayon du système et le poignet suivi : au-delà, la pose du système est périmée.")]
        float m_MaxPointerFromWrist = 0.3f;

        [SerializeField, Tooltip("Journal des mains toutes les N secondes (0 = jamais) : suivi, pincement, rayon, mode d'entrée.")]
        float m_LogEvery = 2f;

        sealed class HandState
        {
            public readonly PinchLatch Pinch = new();
            public Pose Aim = Pose.identity;
        }

        readonly HandState m_Left = new(), m_Right = new();
        XRHandSubsystem m_Hands;
        float m_NextBindings;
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
            UseOnlyThisPinch();
            var left = Feed(MetaAimHand.left, m_Hands.leftHand, head, -1f, m_Left);
            var right = Feed(MetaAimHand.right, m_Hands.rightHand, head, 1f, m_Right);
            if (m_LogEvery > 0f && Time.unscaledTime >= m_NextLog)
            {
                m_NextLog = Time.unscaledTime + m_LogEvery;
                Evaveo.MRKit.Core.MRKitLog.Info($"pico hands: mode={UnityEngine.XR.Interaction.Toolkit.Inputs.XRInputModalityManager.currentInputMode.Value} " +
                                           $"head={head.position:F2} L={left} [{Seen(MetaAimHand.left)}] R={right} [{Seen(MetaAimHand.right)}] {Drawn()}");
            }
        }

        string Feed(MetaAimHand device, XRHand hand, Pose head, float side, HandState state)
        {
            if (device == null) return "no device";
            var latch = state.Pinch;
            latch.Close = m_PinchPress;
            latch.Release = m_PinchRelease;
            latch.Open = m_PinchOpen;
            latch.LostHold = m_LostHold;
            var now = Time.unscaledTime;

            var tips = -1f;
            if (hand.isTracked && hand.GetJoint(XRHandJointID.ThumbTip).TryGetPose(out var thumb) &&
                hand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out var index))
                tips = Vector3.Distance(thumb.position, index.position);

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
                state.Aim = new Pose(pointer, system.pointer.rotation.ReadValue());
                var value = Mathf.Max(system.pinchValue.ReadValue(), system.pointerActivateValue.ReadValue());
                latch.Update(tips, value, system.pinchTouched.isPressed || system.pointerActivated.isPressed, now);
                Send(device, state, value);
                return $"system pinch {value:F2} tips {tips:F3} {(latch.Pressed ? "PINCHED" : "open")} aim {state.Aim.position:F2}";
            }
            if (tips < 0f ||
                !hand.GetJoint(XRHandJointID.IndexProximal).TryGetPose(out var knuckle) ||
                !hand.GetJoint(XRHandJointID.ThumbProximal).TryGetPose(out var thumbBase))
            {
                if (latch.Lost(now))
                {
                    Send(device, state, 1f);   // doigts masqués un instant pendant le geste : ni lâché ni refait
                    return "lost, pinch held";
                }
                device.UpdateHand(false, MetaAimFlags.None, Pose.identity, 0f, 0f, 0f, 0f);
                Resync(device, false, MetaAimFlags.None, 0f);
                return hand.isTracked ? "tracked, joints missing" : "not tracked";
            }
            latch.Update(tips, -1f, false, now);
            var right = Vector3.ProjectOnPlane(head.rotation * Vector3.right, Vector3.up).normalized;
            var shoulder = head.position + Vector3.down * m_ShoulderDrop + right * (side * m_ShoulderWidth);
            var origin = Vector3.Lerp(knuckle.position, thumbBase.position, 0.5f);
            var direction = origin - shoulder;
            if (direction.sqrMagnitude < 1e-6f) direction = head.rotation * Vector3.forward;
            state.Aim = new Pose(origin, Quaternion.LookRotation(direction, Vector3.up));
            Send(device, state, Mathf.InverseLerp(m_PinchOpen, m_PinchPress, tips));
            return $"tips {tips:F3} {(latch.Pressed ? "PINCHED" : "open")} aim {origin:F2}->{direction.normalized:F2}";
        }

        // Pincé = 1, ouvert = jamais assez pour tenir le bouton du rig (relâché à 0,5) : un seul juge, PinchLatch.
        const float k_OpenMax = 0.45f;

        static void Send(MetaAimHand device, HandState state, float value)
        {
            var pinch = state.Pinch.Pressed ? 1f : Mathf.Min(value, 1f) * k_OpenMax;
            var flags = MetaAimFlags.Computed | MetaAimFlags.Valid;
            if (state.Pinch.Pressed) flags |= MetaAimFlags.IndexPinching;
            device.UpdateHand(true, flags, state.Aim, pinch, 0f, 0f, 0f);
            Resync(device, true, flags, pinch);
        }

        /// <summary>
        /// Les actions « Select » et « UI Press » du rig écoutent aussi, en direct, le pincement brut et la <b>prise à pleine
        /// main</b> du système (<c>graspValue</c>, <c>graspFirm</c>). Doigts repliés pour viser, la prise tenait l'action
        /// enfoncée : le pincement suivant n'était plus un nouvel appui, donc rien ne se passait (PICO, 2026-12-23). Sur
        /// PICO, seules les mains nourries ici comptent ; les manettes gardent leurs liaisons.
        /// </summary>
        void UseOnlyThisPinch()
        {
            if (Time.unscaledTime < m_NextBindings) return;
            m_NextBindings = Time.unscaledTime + 2f;   // un rig peut arriver avec une autre scène
            foreach (var ray in FindObjectsByType<UnityEngine.XR.Interaction.Toolkit.Interactors.NearFarInteractor>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Mute(ray.selectInput.inputActionReferencePerformed);
                Mute(ray.selectInput.inputActionReferenceValue);
                Mute(ray.uiPressInput.inputActionReferencePerformed);
                Mute(ray.uiPressInput.inputActionReferenceValue);
            }
        }

        static void Mute(UnityEngine.InputSystem.InputActionReference reference)
        {
            var action = reference != null ? reference.action : null;
            if (action == null) return;
            for (var i = 0; i < action.bindings.Count; i++)
                if (IsRawHand(action.bindings[i].effectivePath))
                    UnityEngine.InputSystem.InputActionRebindingExtensions.ApplyBindingOverride(action, i, string.Empty);
        }

        /// <summary>Liaison directe à une main du système (ni <see cref="MetaAimHand"/>, ni manette).</summary>
        public static bool IsRawHand(string path) =>
            !string.IsNullOrEmpty(path) && (path.StartsWith("<HandInteraction>") || path.StartsWith("<XRHandDevice>"));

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
