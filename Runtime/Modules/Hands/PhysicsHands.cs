using System;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;

namespace Evaveo.MRKit.Hands
{
    /// <summary>What the player sees of the hands (<see cref="PhysicsHands"/>).</summary>
    public enum VisibleHand
    {
        /// <summary>Hand model on the tracked hand: visual only, the physics hand is invisible.</summary>
        Tracking,
        /// <summary>Hand model on the physics bones (stops on what it touches).</summary>
        Physics,
        /// <summary>No model: the rig's own hand (passthrough cut-out).</summary>
        RealHand,
    }

    /// <summary>
    /// Hands that catch things physically, on top of the usual pinch / ray (they stay). Each hand gets a
    /// solid collider per articulation (palm box, a capsule per phalanx, sized on the tracked joints),
    /// moved exactly onto tracking. An object carrying a <see cref="HandTouchBody"/> stays a real
    /// physics object: squeezed between the fingers it is held by contact and friction, and falls when
    /// the hand opens. The physics hand is INVISIBLE (colliders + joints only); what you see is a hand model on the
    /// tracked hand (<see cref="VisibleHand"/>). One per scene, tuned here.
    /// </summary>
    public sealed class PhysicsHands : MonoBehaviour
    {
        [Header("Colliders")]
        [Tooltip("Physics layer of the hand colliders (removed from the XRI casts so the rays and the pinch ignore them).")]
        [SerializeField] string m_Layer = "Hands";
        [Tooltip("Phalanx radius when tracking gives none, m.")]
        [SerializeField] float m_FingerRadius = 0.009f;
        [Tooltip("Tracked joint radius x this = capsule radius (1 = the real finger).")]
        [SerializeField] float m_RadiusScale = 0.85f;
        [SerializeField] float m_MinRadius = 0.005f;
        [SerializeField] float m_MaxRadius = 0.011f;
        [SerializeField] float m_PalmThickness = 0.025f;
        [Tooltip("Friction of the fingers and of what they hold: this is what keeps a food between the fingers.")]
        [SerializeField] PhysicsMaterial m_GripMaterial;
        [Tooltip("Distance (m) at which contacts start, on the fingers and the objects they catch. Unity's default (1 cm) is a finger's width: the food would be touched in thin air, never really squeezed.")]
        [SerializeField] float m_ContactOffset = 0.002f;

        [Header("Bones (dynamic, driven towards tracking)")]
        [Tooltip("Mass of each bone, kg. The grip force grows with it: push = mass x speed. Too light: things slip; too heavy: the hand shoves things around.")]
        [SerializeField] float m_BoneMass = 0.05f;
        [Tooltip("Mass of the palm, root of each hand's articulation, kg. Several times a finger: the fingers' drives and contacts then barely move it (a palm as light as a phalanx was spun by its own fingers, and the thumb thrown past its limits).")]
        [SerializeField] float m_PalmMass = 0.4f;
        [Tooltip("Top speed of a bone chasing its tracked joint, m/s.")]
        [SerializeField] float m_MaxBoneSpeed = 4f;
        [Tooltip("Top turning speed of a bone, rad/s.")]
        [SerializeField] float m_MaxBoneAngularSpeed = 50f;
        [Tooltip("Bone further than this from its tracked joint (m): teleported back (tracking jump, hand stuck behind a wall).")]
        [SerializeField] float m_SnapDistance = 0.12f;

        [Header("Finger joints (articulation drives)")]
        [Tooltip("How hard each finger joint pulls towards the tracked bend. Higher: follows tighter, grips harder.")]
        [SerializeField] float m_JointStiffness = 3f;
        [Tooltip("Damping of the finger joints: kills the wobble.")]
        [SerializeField] float m_JointDamping = 0.1f;
        [Tooltip("Largest torque a finger joint applies (N.m): caps the grip, the finger yields beyond.")]
        [SerializeField] float m_JointForceLimit = 2f;

        [Header("Tracking filter (One Euro)")]
        [Tooltip("Cutoff (Hz) of the joint filter when the hand is still. Lower: steadier grip, more lag on slow moves. Without a filter every tracking jitter reaches the contacts: a squeezed object shakes and slips out.")]
        [SerializeField] float m_FilterMinCutoff = 1.5f;
        [Tooltip("Cutoff added per m/s of joint speed: higher = less lag on fast gestures.")]
        [SerializeField] float m_FilterBeta = 20f;
        [Tooltip("Cutoff added per rad/s of joint turning speed.")]
        [SerializeField] float m_FilterAngularBeta = 3f;
        [Tooltip("Cutoff (Hz) of the speed estimate that opens the filter. Low: the filter opens late at the start of a gesture (1 Hz = 160 ms, 1-2 cm behind the real hand).")]
        [SerializeField] float m_FilterSpeedCutoff = 1f;
        [Tooltip("Push each joint ahead by the filter's own lag (its time constant), along its real speed: smooth like the filter, on time like the raw tracking.")]
        [SerializeField] bool m_CompensateFilterLag = true;
        [Tooltip("Seconds pushed ahead on top of that: the physics reads the hand data of the PREVIOUS frame (XR Hands updates after FixedUpdate). One frame at 72 Hz = 0.014.")]
        [SerializeField] float m_PredictTime = 0.014f;
        [Tooltip("Tracking lost for less than this (s): the hand and what it holds stay put (Quest drops a frame or two now and then). Longer: the hand disappears.")]
        [SerializeField] float m_TrackingGrace = 0.2f;
        [Tooltip("The hand counts as FREE (compensation and prediction on) while no joint is held back further than this (m) from where it is sent. Beyond: something holds it (grasp, table), the pose is not pushed ahead.")]
        [SerializeField] float m_FreeLag = 0.004f;
        [Tooltip("Cutoff (Hz) of the velocity used to push the pose on time (of the already smoothed pose: can be fast).")]
        [SerializeField] float m_FilterMotionCutoff = 5f;
        [Tooltip("Touching something, the palm catches the real one over this time (s) instead of in one step: it presses, it does not crush (the fingers were driven through the table).")]
        [SerializeField] float m_ContactResponse = 0.1f;
        [Tooltip("Consecutive tracked samples before a hand appears; its bone lengths are their average (the first frames of a hand entering the view are often wrong: one of them made the whole hand stretched or squashed until the next tracking loss).")]
        [SerializeField] int m_SettleSamples = 8;

        [Header("Visible hand")]
        [Tooltip("What the player sees. TRACKING (default): a hand model posed on the tracked hand, at render time: purely visual, it never touches anything and the physics hand stays invisible (it may go through what the physics hand holds). PHYSICS: the model is posed on the physics bones (stops on the table, closes on the food; Hand Physics Lab style). REAL HAND: no model, the rig's own hand (passthrough cut-out) is seen.")]
        [SerializeField] VisibleHand m_VisibleHand = VisibleHand.Tracking;
        [Tooltip("PHYSICS mode only: the real hand shows as a ghost once the physics hand is this far from it (m).")]
        [SerializeField] float m_GhostDistance = 0.015f;
        [Tooltip("Material of that ghost (on the rig's own hand model).")]
        [SerializeField] Material m_GhostMaterial;

        [Header("Divergence guard")]
        [Tooltip("Fastest a finger joint may turn (deg/s). A real finger peaks around 1500: beyond, it is a solver kick, not a finger.")]
        [SerializeField] float m_MaxJointSpeed = 1800f;
        [Tooltip("Top speed (m/s) at which PhysX pushes a phalanx out of something it got into: low = no finger flung away.")]
        [SerializeField] float m_BoneDepenetration = 0.5f;
        [Tooltip("A FREE finger (touching nothing) whose shape differs from the tracked one by more than this (m, in the palm's frame) ...")]
        [SerializeField] float m_FingerResetDistance = 0.03f;
        [Tooltip("... for this long (s) is put straight back onto the tracked finger (collisions off until it is out of everything).")]
        [SerializeField] float m_FingerResetTime = 0.1f;
        [Tooltip("A finger TOUCHING something is only put back past this gap (m): stuck under the table, hooked on the plate. Less: it is just closed on an object.")]
        [SerializeField] float m_FingerStuckDistance = 0.08f;
        [Tooltip("... held for this long (s).")]
        [SerializeField] float m_FingerStuckTime = 0.3f;

        [Header("Debug")]
        [Tooltip("Show the opaque debug pieces placed on the colliders in the prefab.")]
        [SerializeField] bool m_ShowColliders = true;
        [Tooltip("Log the phalanx lengths and radii (mm) every 10 s, to check them against a real hand.")]
        [SerializeField] bool m_LogSizes = true;
        [Tooltip("Log each held object twice a second: hand contacts, speed relative to the hand, how far the bones are pushed back by it.")]
        [SerializeField] bool m_LogGrip = true;

        [Header("Grip assist (HandTouchBody)")]
        [Tooltip("Once an object is grasped (a finger, and the thumb or the palm opposite, same hand), a SOFT joint ties it to that palm until the hand opens. The fingers still touch it for real; the joint only absorbs the tracking noise that otherwise shakes it out of the fingers.")]
        [SerializeField] bool m_GripAssist = true;
        [Tooltip("Stiffness of the assist joint, as a natural frequency (Hz). Higher: follows the palm more tightly.")]
        [SerializeField] float m_AssistFrequency = 8f;
        [Tooltip("Largest pull of the assist joint (N): the table or another object can still stop the held one.")]
        [SerializeField] float m_AssistMaxForce = 5f;
        [Tooltip("Held from both sides this long (s) before the assist ties it.")]
        [SerializeField] float m_AssistGraspTime = 0.05f;
        [Tooltip("No longer held from both sides for this long (s): let go.")]
        [SerializeField] float m_AssistReleaseTime = 0.12f;
        [Tooltip("Object held back this far (m) from where the joint wants it (stuck behind something): let go.")]
        [SerializeField] float m_AssistBreakDistance = 0.05f;

        [Header("Held objects (HandTouchBody)")]
        [SerializeField] float m_ObjectMass = 0.1f;
        [Tooltip("Top speed (m/s) at which a squeezed object is pushed out of the fingers: low = it stays wedged instead of popping out.")]
        [SerializeField] float m_MaxDepenetration = 0.3f;
        [Tooltip("Untouched by the hands for this long (s) before it can count as set down.")]
        [SerializeField] float m_UntouchedTime = 0.3f;
        [Tooltip("Moved this far from its spot (m): the object counts as taken. Less: put back when it settles.")]
        [SerializeField] float m_TakeDistance = 0.06f;
        [Tooltip("Let go, then slower than this (m/s)...")]
        [SerializeField] float m_SettleSpeed = 0.05f;
        [Tooltip("...for this long (s): the object is set down.")]
        [SerializeField] float m_SettleTime = 0.3f;
        [Tooltip("Fallen this far below where it was taken (m): set down too (off the table).")]
        [SerializeField] float m_FallDepth = 0.4f;
        [Tooltip("Let go and still moving after this long (s): set down anyway.")]
        [SerializeField] float m_MaxLooseTime = 4f;

        public static PhysicsHands Instance { get; private set; }

        /// <summary>Physics layer of the hands, -1 when the layer does not exist.</summary>
        public int LayerIndex { get; private set; } = -1;

        public float ObjectMass => m_ObjectMass;
        public float MaxDepenetration => m_MaxDepenetration;
        public float UntouchedTime => m_UntouchedTime;
        public PhysicsMaterial GripMaterial => m_GripMaterial;
        public float ContactOffset => m_ContactOffset;
        public float TakeDistance => m_TakeDistance;
        public float SettleSpeed => m_SettleSpeed;
        public float SettleTime => m_SettleTime;
        public float FallDepth => m_FallDepth;
        public float MaxLooseTime => m_MaxLooseTime;
        public bool GripAssist => m_GripAssist;
        public float AssistFrequency => m_AssistFrequency;
        public float AssistMaxForce => m_AssistMaxForce;
        public float AssistGraspTime => m_AssistGraspTime;
        public float AssistReleaseTime => m_AssistReleaseTime;
        public float AssistBreakDistance => m_AssistBreakDistance;

        internal float BoneMass => m_BoneMass;
        internal float PalmMass => m_PalmMass;
        internal float MaxBoneSpeed => m_MaxBoneSpeed;
        internal float MaxBoneAngularSpeed => m_MaxBoneAngularSpeed;
        internal float SnapDistance => m_SnapDistance;
        internal float JointStiffness => m_JointStiffness;
        internal float JointDamping => m_JointDamping;
        internal float JointForceLimit => m_JointForceLimit;
        internal float FilterMinCutoff => m_FilterMinCutoff;
        internal float FilterBeta => m_FilterBeta;
        internal float FilterAngularBeta => m_FilterAngularBeta;
        internal float FilterSpeedCutoff => m_FilterSpeedCutoff;
        internal float PredictTime => m_PredictTime;
        internal bool CompensateFilterLag => m_CompensateFilterLag;
        internal float TrackingGrace => m_TrackingGrace;
        internal float FreeLag => m_FreeLag;
        internal float FilterMotionCutoff => m_FilterMotionCutoff;
        internal float ContactResponse => m_ContactResponse;
        internal int SettleSamples => Mathf.Max(1, m_SettleSamples);
        public bool LogGrip => m_LogGrip;

        /// <summary>Largest gap between a bone and its tracked joint, both hands (m).</summary>
        public float MaxLag => Mathf.Max(m_Left != null ? m_Left.MaxLag() : 0f, m_Right != null ? m_Right.MaxLag() : 0f);

        internal float FingerRadius => m_FingerRadius;
        internal float PalmThickness => m_PalmThickness;
        internal float RadiusScale => m_RadiusScale;
        internal float MinRadius => m_MinRadius;
        internal float MaxRadius => m_MaxRadius;
        internal bool LogSizes => m_LogSizes;
        internal bool ShowColliders => m_ShowColliders;
        internal VisibleHand VisibleMode => m_VisibleHand;
        internal float MaxJointSpeed => m_MaxJointSpeed;
        internal float BoneDepenetration => m_BoneDepenetration;
        internal float FingerResetDistance => m_FingerResetDistance;
        internal float FingerResetTime => m_FingerResetTime;
        internal float FingerStuckDistance => m_FingerStuckDistance;
        internal float FingerStuckTime => m_FingerStuckTime;

        [Header("Hands (children of this prefab, built in the Editor)")]
        [SerializeField] PhysicsHand m_Left;
        [SerializeField] PhysicsHand m_Right;
        XRHandSubsystem m_Hands;
        XROrigin m_Origin;
        float m_NextLookup;
        readonly List<XRHandSubsystem> m_Subsystems = new();

        /// <summary>True when a hand collider is within <paramref name="radius"/> of <paramref name="point"/>.</summary>
        public static bool HandNear(Vector3 point, float radius)
            => Instance != null && Instance.LayerIndex >= 0
               && Physics.CheckSphere(point, radius, 1 << Instance.LayerIndex, QueryTriggerInteraction.Ignore);

        void OnEnable()
        {
            Instance = this;
            LayerIndex = LayerMask.NameToLayer(m_Layer);
            if (LayerIndex < 0)
            {
                Debug.LogError($"PhysicsHands: physics layer '{m_Layer}' is missing (Project Settings > Tags and Layers). Collision grab off.");
                enabled = false;
                return;
            }
            Physics.IgnoreLayerCollision(LayerIndex, LayerIndex, true);
            if (m_Left != null) m_Left.Init(this);
            if (m_Right != null) m_Right.Init(this);
            m_NextLookup = 0f;
            if (m_Origin == null)
                m_Origin = FindAnyObjectByType<XROrigin>();
        }

        /// <summary>
        /// Replaces live tracking (replay of a recording, measurements): called once per physics step for each hand.
        /// Null = the XR Hands subsystem.
        /// </summary>
        public Func<Handedness, HandSample> Feed { get; set; }

        /// <summary>Each live sample, as read, before the hand follows it (recording).</summary>
        public event Action<Handedness, HandSample> Sampled;

        readonly HandSample m_LeftSample = new();
        readonly HandSample m_RightSample = new();

        public PhysicsHand Left => m_Left;
        public PhysicsHand Right => m_Right;

        void OnDisable()
        {
            if (Instance == this)
                Instance = null;
            Listen(null);
            RestoreRigHands();
        }

        void Update()
        {
            if (Time.unscaledTime < m_NextLookup)
                return;
            m_NextLookup = Time.unscaledTime + 2f;
            if (m_Origin == null)
                m_Origin = FindAnyObjectByType<XROrigin>();
            KeepHandsOutOfCasts();
            if (m_RigHands.Count == 0)
                FindRigHands();
            FindInteractionColliders();
        }

        // ------------------------------------------------------------ UI / interaction colliders: not physical

        readonly HashSet<Collider> m_Interaction = new();
        readonly List<Collider> m_NewInteraction = new();

        /// <summary>
        /// The colliders XRI uses to point and poke (panels, keys, a panel's grab handle) are NOT solid for the
        /// physics hands: a finger knocking into an invisible panel collider bent for no visible reason. What the hands
        /// should touch keeps colliding: objects with a <see cref="HandTouchBody"/> (foods), plain scene colliders
        /// (table, shelves).
        /// </summary>
        void FindInteractionColliders()
        {
            m_NewInteraction.Clear();
            foreach (var interactable in FindObjectsByType<XRBaseInteractable>(FindObjectsSortMode.None))
            {
                if (interactable.GetComponentInParent<HandTouchBody>(true) != null)
                    continue;
                foreach (var collider in interactable.colliders)
                {
                    if (collider != null && !collider.isTrigger && m_Interaction.Add(collider))
                        m_NewInteraction.Add(collider);
                }
            }
            if (m_NewInteraction.Count == 0)
                return;
            foreach (var hand in new[] { m_Left, m_Right })
            {
                if (hand == null || hand.Colliders == null)
                    continue;
                foreach (var own in hand.Colliders)
                {
                    if (own == null || !own.enabled || !own.gameObject.activeInHierarchy)
                        continue;
                    foreach (var other in m_NewInteraction)
                        Physics.IgnoreCollision(own, other, true);
                }
            }
        }

        /// <summary>Sets the ignore again for a hand's colliders (Unity forgets it when a collider is disabled).</summary>
        internal void IgnoreInteractionColliders(Collider[] colliders)
        {
            if (colliders == null)
                return;
            m_Interaction.RemoveWhere(c => c == null);
            foreach (var own in colliders)
            {
                if (own == null || !own.enabled || !own.gameObject.activeInHierarchy)
                    continue;
                foreach (var other in m_Interaction)
                    Physics.IgnoreCollision(own, other, true);
            }
        }

        // ------------------------------------------------------------ the rig's own hands: hidden, or a ghost

        sealed class RigHand
        {
            public SkinnedMeshRenderer Renderer;
            public Material Original;
            public Handedness Hand;
        }

        readonly List<RigHand> m_RigHands = new();

        void FindRigHands()
        {
            foreach (var driver in FindObjectsByType<XRHandSkeletonDriver>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (driver.transform.IsChildOf(transform))
                    continue;
                var hand = driver.handTrackingEvents != null ? driver.handTrackingEvents.handedness
                    : driver.name.Contains("Right") ? Handedness.Right : Handedness.Left;
                foreach (var renderer in driver.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (m_RigHands.Exists(r => r.Renderer == renderer))
                        continue;
                    m_RigHands.Add(new RigHand { Renderer = renderer, Original = renderer.sharedMaterial, Hand = hand });
                }
            }
        }

        void LateUpdate()
        {
            // The real hand leaves the depth (and the rig's hand is hidden) only where a hand model stands for it.
            var model = m_VisibleHand != VisibleHand.RealHand;
            var replaced = model && ((m_Left != null && m_Left.HasVisual) || (m_Right != null && m_Right.HasVisual));
            Evaveo.MRKit.Core.Modules.OcclusionHints.HandRemoval = replaced;
            foreach (var rig in m_RigHands)
            {
                if (rig.Renderer == null)
                    continue;
                var hand = rig.Hand == Handedness.Right ? m_Right : m_Left;
                if (!model || hand == null || !hand.HasVisual)
                {
                    Restore(rig);
                    continue;
                }
                var ghost = m_VisibleHand == VisibleHand.Physics && hand.Visible && hand.MaxLag() > m_GhostDistance
                    && m_GhostMaterial != null;
                rig.Renderer.forceRenderingOff = !ghost;
                var material = ghost ? m_GhostMaterial : rig.Original;
                if (rig.Renderer.sharedMaterial != material)
                    rig.Renderer.sharedMaterial = material;
            }
        }

        // ------------------------------------------------------------ visible hand on tracking, at render time

        readonly HandSample m_LeftView = new();
        readonly HandSample m_RightView = new();
        XRHandSubsystem m_Listened;

        void Listen(XRHandSubsystem hands)
        {
            if (m_Listened == hands)
                return;
            if (m_Listened != null)
                m_Listened.updatedHands -= OnUpdatedHands;
            m_Listened = hands;
            if (m_Listened != null)
                m_Listened.updatedHands += OnUpdatedHands;
        }

        /// <summary>
        /// XR Hands updates once more just before rendering, with the freshest pose: the visible hand model is posed
        /// there (TRACKING mode), as late as the rig's own hand. It never feeds the physics.
        /// </summary>
        void OnUpdatedHands(XRHandSubsystem hands, XRHandSubsystem.UpdateSuccessFlags flags, XRHandSubsystem.UpdateType type)
        {
            if (type != XRHandSubsystem.UpdateType.BeforeRender || Feed != null || m_VisibleHand != VisibleHand.Tracking)
                return;
            var space = TrackingSpace();
            if (space == null)
                return;
            m_LeftView.From(hands.leftHand, space, Time.time);
            m_RightView.From(hands.rightHand, space, Time.time);
            if (m_Left != null) m_Left.PoseVisual(m_LeftView);
            if (m_Right != null) m_Right.PoseVisual(m_RightView);
        }

        Transform TrackingSpace()
            => m_Origin != null && m_Origin.CameraFloorOffsetObject != null ? m_Origin.CameraFloorOffsetObject.transform : null;

        static void Restore(RigHand rig)
        {
            rig.Renderer.forceRenderingOff = false;
            if (rig.Renderer.sharedMaterial != rig.Original)
                rig.Renderer.sharedMaterial = rig.Original;
        }

        void RestoreRigHands()
        {
            foreach (var rig in m_RigHands)
            {
                if (rig.Renderer != null)
                    Restore(rig);
            }
            Evaveo.MRKit.Core.Modules.OcclusionHints.HandRemoval = false;
        }

        void FixedUpdate()
        {
            if (Feed != null)
            {
                if (m_Left != null) m_Left.Step(Feed(Handedness.Left));
                if (m_Right != null) m_Right.Step(Feed(Handedness.Right));
                return;
            }
            // Joint poses are in TRACKING space: without the origin they would be taken for world poses and the hand
            // would appear at the wrong place (then jump). Wait for it.
            var space = TrackingSpace();
            var hands = space != null ? Subsystem() : null;
            Listen(hands);
            if (hands == null)
            {
                if (m_Left != null) m_Left.Step(null);
                if (m_Right != null) m_Right.Step(null);
                return;
            }
            m_LeftSample.From(hands.leftHand, space, Time.time);
            m_RightSample.From(hands.rightHand, space, Time.time);
            Sampled?.Invoke(Handedness.Left, m_LeftSample);
            Sampled?.Invoke(Handedness.Right, m_RightSample);
            if (m_Left != null) m_Left.Step(m_LeftSample);
            if (m_Right != null) m_Right.Step(m_RightSample);
        }

        XRHandSubsystem Subsystem()
        {
            if (m_Hands != null && m_Hands.running)
                return m_Hands;
            m_Hands = null;
            SubsystemManager.GetSubsystems(m_Subsystems);
            foreach (var subsystem in m_Subsystems)
            {
                if (subsystem.running)
                {
                    m_Hands = subsystem;
                    break;
                }
            }
            return m_Hands;
        }

        /// <summary>The rays and the pinch start inside the hand: they must not hit its colliders.</summary>
        void KeepHandsOutOfCasts()
        {
            var bit = ~(1 << LayerIndex);
            foreach (var caster in FindObjectsByType<CurveInteractionCaster>(FindObjectsSortMode.None))
                caster.raycastMask &= bit;
            foreach (var caster in FindObjectsByType<SphereInteractionCaster>(FindObjectsSortMode.None))
                caster.physicsLayerMask &= bit;
            foreach (var poke in FindObjectsByType<XRPokeInteractor>(FindObjectsSortMode.None))
                poke.physicsLayerMask &= bit;
            foreach (var ray in FindObjectsByType<XRRayInteractor>(FindObjectsSortMode.None))
                ray.raycastMask &= bit;
        }
    }
}
