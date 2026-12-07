using UnityEngine.InputSystem;
using UnityEngine.XR.Hands;
using InputTrackedPoseDriver = UnityEngine.InputSystem.XR.TrackedPoseDriver;

namespace UnityEngine.XR.Templates.MRTTabletopAssets
{
    /// <summary>
    /// Drives a hand's <c>Aim Pose</c> (the far ray's cast origin) from the runtime's pointer pose, and nothing else.
    /// <para><b>One aim for every XP</b> (2026-11-17, headset video Experis 10:20): the system pointer pose
    /// (<c>XR_FB_hand_tracking_aim</c>, <see cref="MetaAimHand"/>), the same ray as the Quest's own menus. No estimated
    /// shoulder, no blend with the hand's joints, no glitch hold, no pinch rewind: each of those layers moved the ray
    /// somewhere the hand was not pointing, and the old « Main seule » aim cast from 3.5 cm in front of the index knuckle,
    /// in a direction mixed from two lines (estimated shoulder → knuckle, wrist → knuckle).</para>
    /// <para>Why not the stock <see cref="InputTrackedPoseDriver"/>: its action binds several devices (MetaAimHand,
    /// XRHandDevice, HandInteraction…) and reads whichever changed last, with a tracking state from yet another one.
    /// Here: one device, and the ray is shown only while the runtime says the aim is valid (<see cref="MetaAimFlags.Valid"/>,
    /// not <see cref="MetaAimFlags.SystemGesture"/>) — the runtime's own flags, not a guess from a frozen value.</para>
    /// <para>Written in <c>Update</c> (before the interactors cast) <b>and</b> just before rendering, like the stock driver:
    /// written in <c>Update</c> only, the laser trailed behind a moving hand by a frame of prediction.</para>
    /// Put one on each hand's <c>Aim Pose</c> object; the stock driver is switched off while this is enabled.
    /// </summary>
    [DefaultExecutionOrder(-30000)] // Before the interactors cast from this pose.
    [RequireComponent(typeof(InputTrackedPoseDriver))]
    public class HandAimRayGuard : MonoBehaviour
    {
        public Handedness Handedness => m_Handedness;

        [SerializeField]
        Handedness m_Handedness = Handedness.Left;

        [SerializeField]
        [Tooltip("Objects hidden while the aim is not valid (e.g. the Near-Far Interactor's LineVisual).")]
        GameObject[] m_HideWhenHandLost = System.Array.Empty<GameObject>();

        InputTrackedPoseDriver m_Driver;
        bool m_VisualsShown = true;

        /// <summary>True while the runtime publishes a valid aim for this hand (the ray is shown and cast).</summary>
        public bool AimValid { get; private set; }

        /// <summary>
        /// Set while the hand is within reach of something it can touch (<c>MRHandProximity</c>): the far ray waits, the
        /// finger acts. This component is the only writer of the ray's <c>enableFarCasting</c>: far casting = aim valid
        /// and not suppressed, written every frame. The rig ships far casting off; before this, it came on only after a
        /// tracking loss (the guard wrote it on changes only) and the hub, which never called
        /// <c>XrUiSetup.EnableFarPointing</c>, often had no laser at all (PICO, 2026-12-04).
        /// </summary>
        public bool FarSuppressed { get; set; }

        Interaction.Toolkit.Interactors.NearFarInteractor m_Ray;

        void Awake()
        {
            m_Driver = GetComponent<InputTrackedPoseDriver>();
            // Invalid aim = no far ray at all: not cast (nothing hovered or clicked from a stale pose) and not drawn.
            // The near (touch) interaction of the same interactor is untouched.
            if (transform.parent != null)
                m_Ray = transform.parent.GetComponentInChildren<Interaction.Toolkit.Interactors.NearFarInteractor>(true);
            if (m_HideWhenHandLost.Length == 0 && m_Ray != null)
            {
                var line = m_Ray.GetComponentInChildren<LineRenderer>(true);
                if (line != null)
                    m_HideWhenHandLost = new[] { line.gameObject };
            }
        }

        // The driver keeps its input actions (references owned by the action manager); only its writes to the transform
        // are switched off, so there is a single writer.
        void OnEnable()
        {
            m_Driver.enabled = false;
            Application.onBeforeRender += OnBeforeRender;
        }

        void OnDisable()
        {
            Application.onBeforeRender -= OnBeforeRender;
            if (m_Driver != null)
                m_Driver.enabled = true;
            SetVisuals(true);
        }

        void Update() => Apply();

        [BeforeRenderOrder(-1000)] // Before XRI's line (101) and RayLineToHit (1000) draw from this pose.
        void OnBeforeRender() => Apply();

        void Apply()
        {
            AimValid = TryReadAim(out var position, out var rotation);
            SetVisuals(AimValid);
            if (!AimValid)
                return;
            // Same space as the stock driver: the aim is local to the parent (Camera Offset / hand root).
            var parent = transform.parent;
            if (parent != null)
                transform.SetPositionAndRotation(parent.TransformPoint(position), parent.rotation * rotation);
            else
                transform.SetPositionAndRotation(position, rotation);
        }

        /// <summary>The runtime pointer pose of this hand, if the runtime says it is valid.</summary>
        bool TryReadAim(out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            var device = m_Handedness == Handedness.Left ? MetaAimHand.left : MetaAimHand.right;
            if (device == null || !device.added || !device.isTracked.isPressed)
                return false;
            var flags = (MetaAimFlags)(ulong)(uint)device.aimFlags.ReadValue();
            if ((flags & MetaAimFlags.Valid) == 0 || (flags & MetaAimFlags.SystemGesture) != 0)
                return false;
            position = device.devicePosition.ReadValue();
            rotation = device.deviceRotation.ReadValue();
            // An all-zero quaternion means the device did not answer.
            return rotation.x != 0f || rotation.y != 0f || rotation.z != 0f || rotation.w != 0f;
        }

        void SetVisuals(bool shown)
        {
            var far = shown && !FarSuppressed;
            if (m_Ray != null && m_Ray.enableFarCasting != far)
                m_Ray.enableFarCasting = far;
            if (m_VisualsShown == shown)
                return;
            m_VisualsShown = shown;
            foreach (var go in m_HideWhenHandLost)
                if (go != null)
                    go.SetActive(shown);
        }
    }
}
