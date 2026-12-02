using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.XR.Hands;

namespace Evaveo.MRKit.Hands
{
    /// <summary>
    /// One hand as an ARTICULATION, authored in the prefab (<c>PF_PhysicsHands</c>): the palm is the root
    /// (<see cref="ArticulationBody"/>, driven towards the tracked palm by velocity), each phalanx a child link nested
    /// under the previous one. The phalanges can never come apart: a finger stopped by an object bends its joints
    /// instead. Joint drives (stiffness, damping, force limit from <see cref="PhysicsHands"/>) pull each joint towards
    /// the tracked bend (<see cref="FingerJoint"/>) and are fed its speed; the joint anchors take the user's bone
    /// lengths each time the hand appears. Colliders: a palm box and a capsule per phalanx. The physics hand is
    /// invisible; the hand model (<see cref="m_Visual"/>) is posed on the TRACKED hand (or, optionally, on the physics
    /// bones: <see cref="VisibleHand"/>). Drive targets are clamped to the authored (anatomical) limits, joint speed
    /// and depenetration are capped, and a finger whose shape leaves the tracked one is put straight back onto it.
    /// <para>Fed one <see cref="HandSample"/> per physics step (live tracking or a recording).</para>
    /// </summary>
    public sealed class PhysicsHand : MonoBehaviour
    {
        [Serializable]
        public sealed class Bone
        {
            [Tooltip("Joint the body sits on.")]
            public XRHandJointID Joint;
            [Tooltip("Next joint along the finger: the capsule reaches it.")]
            public XRHandJointID Next;
            [Tooltip("The phalanx link, nested under its parent link (palm or previous phalanx).")]
            public ArticulationBody Body;
            [Tooltip("Capsule along Y, on a child of the body.")]
            public CapsuleCollider Capsule;
            [Tooltip("Optional opaque piece on the collider (Unity capsule: 1 wide, 2 high).")]
            public Transform Debug;
        }

        [Serializable]
        public sealed class VisualJoint
        {
            public XRHandJointID Joint;
            public Transform Bone;
        }

        [SerializeField] Handedness m_Handedness = Handedness.Left;
        [Tooltip("Root of the hand's articulation.")]
        [SerializeField] ArticulationBody m_Palm;
        [SerializeField] BoxCollider m_PalmBox;
        [Tooltip("Optional opaque piece on the palm collider (unit cube).")]
        [SerializeField] Transform m_PalmDebug;
        [SerializeField] List<Bone> m_Bones = new();

        [Tooltip("Hand model the player sees: posed on the TRACKED hand (PhysicsHands > Visible Hand = Tracking) or on the physics bones (Physics). Never solid.")]
        [SerializeField] GameObject m_Visual;
        [Tooltip("Model bone of each tracked joint, parents first (wrist, palm, then each finger from its base).")]
        [SerializeField] List<VisualJoint> m_VisualJoints = new();

        readonly int m_Count = HandSample.Count;
        readonly Dictionary<Bone, XRHandJointID> m_Parent = new();
        readonly Dictionary<XRHandJointID, Bone> m_ByJoint = new();
        readonly Dictionary<XRHandJointID, Bone> m_ByNext = new();

        // Per joint: as tracked (raw), smoothed (lengths and sizes), and pushed on time (what the drives follow).
        Pose[] m_Raw;
        Pose[] m_Smoothed;
        Pose[] m_Tracked;
        PoseFilter[] m_Filters;
        float[] m_Radius;
        bool[] m_Has;

        Vector3[] m_Target;
        bool[] m_TargetValid;
        Collider[] m_Colliders;
        PhysicsHands m_Settings;
        bool m_Active = true;
        bool m_Teleport = true;
        bool m_HadSample;
        Pose m_LastRawPalm;
        float m_SampleAge;
        float m_Lost;
        bool m_Phasing;
        float m_PhasingTime;
        float m_NextReport;

        public Handedness Handedness => m_Handedness;

        /// <summary>Tracked, calibrated and shown this frame.</summary>
        internal bool Visible => m_Active && !m_Teleport;

        internal bool HasVisual => m_Visual != null;

        /// <summary>Collisions off while catching up with a far real hand.</summary>
        internal bool Phasing => m_Phasing;

        internal IReadOnlyList<Bone> Bones => m_Bones;

        internal ArticulationBody Palm => m_Palm;

        internal bool HasJoint(XRHandJointID id) => m_Has != null && m_Has[id.ToIndex()];

        /// <summary>The joint as tracking gave it, unfiltered (the reference the physics hand is measured against).</summary>
        internal Pose RawPose(XRHandJointID id) => m_Raw[id.ToIndex()];

        /// <summary>Where the drives send the joint (filtered, pushed on time).</summary>
        internal Pose TargetPose(XRHandJointID id) => m_Tracked[id.ToIndex()];

        internal void Init(PhysicsHands settings)
        {
            m_Settings = settings;
            m_Raw = new Pose[m_Count];
            m_Smoothed = new Pose[m_Count];
            m_Tracked = new Pose[m_Count];
            m_Radius = new float[m_Count];
            m_Has = new bool[m_Count];
            m_Filters = new PoseFilter[m_Count];
            for (var i = 0; i < m_Count; i++)
            {
                m_Filters[i] = new PoseFilter
                {
                    MinCutoff = settings.FilterMinCutoff, Beta = settings.FilterBeta, AngularBeta = settings.FilterAngularBeta,
                    SpeedCutoff = settings.FilterSpeedCutoff, MotionCutoff = settings.FilterMotionCutoff,
                    CompensateLag = settings.CompensateFilterLag,
                    Predict = settings.PredictTime,
                };
            }
            m_Target = new Vector3[m_Bones.Count];
            m_TargetValid = new bool[m_Bones.Count];
            m_AnchorSum = new Vector3[m_Bones.Count];
            m_AnchorCount = new int[m_Bones.Count];
            m_Settled = 0;

            // Not serialized by Unity: set at start. 0 is not allowed by PhysX (contacts found too late: the object
            // sinks into the fingers, then is shot out instead of squeezed).
            foreach (var collider in GetComponentsInChildren<Collider>(true))
                collider.contactOffset = Mathf.Max(0.001f, settings.ContactOffset);
            foreach (var body in GetComponentsInChildren<ArticulationBody>(true))
            {
                body.mass = body.isRoot ? settings.PalmMass : settings.BoneMass;
                body.useGravity = false;
                body.maxAngularVelocity = settings.MaxBoneAngularSpeed;
                // A finger crosses 2-5 cm per step on a fast gesture: discrete detection lets it tunnel through thin
                // colliders (scanned planes, a plate's rim).
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                // A solver kick (deep contact, tracking glitch) must not fling a phalanx: capped push-out speed.
                body.maxDepenetrationVelocity = settings.BoneDepenetration;
                if (!body.isRoot)
                {
                    // Joint type, locked axes and limits are AUTHORED on the prefab (X = flexion, Y = side spread,
                    // Z = roll): anatomical ranges. Never overwritten here.
                    body.maxJointVelocity = settings.MaxJointSpeed * Mathf.Deg2Rad;
                    body.anchorRotation = Quaternion.identity;
                    body.parentAnchorRotation = Quaternion.identity;
                    body.matchAnchors = false;
                    body.xDrive = Drive(body.xDrive, 0f);
                    body.yDrive = Drive(body.yDrive, 0f);
                    body.zDrive = Drive(body.zDrive, 0f);
                }
                else
                {
                    // Only the root's solver counts are used, for the whole articulation.
                    body.solverIterations = 30;
                    body.solverVelocityIterations = 10;
                }
            }
            m_Parent.Clear();
            m_ByJoint.Clear();
            m_ByNext.Clear();
            foreach (var bone in m_Bones)
            {
                var parent = m_Bones.Find(b => b.Next == bone.Joint);
                m_Parent[bone] = parent != null ? parent.Joint : XRHandJointID.Palm;
                m_ByJoint[bone.Joint] = bone;
                m_ByNext[bone.Next] = bone;
            }
            var colliders = new List<Collider>();
            foreach (var collider in GetComponentsInChildren<Collider>(true))
            {
                if (!collider.isTrigger && (m_Visual == null || !collider.transform.IsChildOf(m_Visual.transform)))
                    colliders.Add(collider);
            }
            m_Colliders = colliders.ToArray();
            BuildFingers();
            // A re-initialisation (live tuning) during a pass-through must not leave the hand without collisions.
            m_Phasing = false;
            SetCollisions(true);
            m_HadSample = false;
            m_Lost = 0f;
            SetActive(false);
        }

        /// <summary>One physics step towards this tracking sample (null or untracked: tracking lost).</summary>
        internal void Step(HandSample sample)
        {
            if (m_Settings == null)
                return;
            var dt = Time.fixedDeltaTime;
            if (sample == null || !sample.HasRoot)
            {
                // A frame or two without tracking is common on Quest: keep the hand (and what it holds) where it is;
                // only a real loss hides it.
                m_Lost += dt;
                if (!m_Active)
                    ResetAnchors();   // Settling interrupted: start again.
                else if (m_Lost > m_Settings.TrackingGrace)
                    SetActive(false);
                else
                    Hold();
                return;
            }
            m_Lost = 0f;
            m_LastSample = sample;
            if (!m_Active)
            {
                // The first frames of a hand entering the view are often wrong: bone lengths taken from ONE of them
                // stayed wrong (hand stretched or squashed) until the next tracking loss. Settle: average the lengths
                // over a few samples before showing the hand.
                ReadPose(sample, dt);
                AccumulateAnchors();
                if (++m_Settled < m_Settings.SettleSamples)
                    return;
                // The articulation only exists in PhysX from the next simulation step: writing its joint positions now
                // is rejected (engine assert "GetInboundJointDof(link) == data.dofCount", found by the replay). Activate
                // now, take the hand on the next step. Until then it is not calibrated (prefab pose, somewhere else):
                // not shown, not solid.
                SetActive(true);
                SetCollisions(false);
                return;
            }

            ReadPose(sample, dt);
            if (m_Teleport)
            {
                Calibrate();
                if (!m_Phasing)
                    SetCollisions(true);
            }
            DrivePalm(dt);
            // Colliders are NOT refitted here: refitted each step on the tracked (jittery) lengths, they changed size
            // under a squeezed object and kicked it out. Fitted once, with the joint anchors (Calibrate).
            for (var i = 0; i < m_Bones.Count; i++)
            {
                var bone = m_Bones[i];
                if (bone.Body == null || !m_Has[bone.Joint.ToIndex()] || !m_Has[bone.Next.ToIndex()])
                {
                    m_TargetValid[i] = false;   // Back later: no speed measured across the gap.
                    continue;
                }
                // Clamped to the joint's limits: a drive aimed past a limit fights it every step (the finger buzzes
                // against the limit, then the solver gives way). Tracked bends a real finger cannot make stop there.
                var t = FingerJoint.Clamp(bone.Body, FingerJoint.Targets(Tracked(m_Parent[bone]).rotation, Tracked(bone.Joint).rotation));
                // Feed-forward: the damping pulls towards the finger's OWN speed, not towards stillness (measured: a
                // moving finger trailed 27.8 deg without it, 0.6 deg with it).
                var speed = m_TargetValid[i] && !m_Teleport
                    ? Vector3.ClampMagnitude((t - m_Target[i]) / dt, k_MaxJointSpeed)
                    : Vector3.zero;
                m_Target[i] = t;
                m_TargetValid[i] = true;
                bone.Body.xDrive = Drive(bone.Body.xDrive, t.x, speed.x);
                bone.Body.yDrive = Drive(bone.Body.yDrive, t.y, speed.y);
                bone.Body.zDrive = Drive(bone.Body.zDrive, t.z, speed.z);
            }
            m_Teleport = false;
            KeepInsideLimits();
            GuardFingers(dt);
            ShowDebug(m_Settings.ShowColliders);

            if (m_Settings.LogSizes && Time.unscaledTime >= m_NextReport)
            {
                m_NextReport = Time.unscaledTime + 10f;
                UnityEngine.Debug.Log(Report());
            }
        }

        Vector3[] m_AnchorSum;
        int[] m_AnchorCount;
        int m_Settled;

        /// <summary>Adds this sample's bone vectors (child joint in its parent's frame) to the settling average.</summary>
        void AccumulateAnchors()
        {
            for (var i = 0; i < m_Bones.Count; i++)
            {
                var bone = m_Bones[i];
                if (bone.Body == null || !m_Has[bone.Joint.ToIndex()] || !m_Has[m_Parent[bone].ToIndex()])
                    continue;
                m_AnchorSum[i] += FingerJoint.Anchor(m_Raw[m_Parent[bone].ToIndex()], m_Raw[bone.Joint.ToIndex()]);
                m_AnchorCount[i]++;
            }
        }

        void ResetAnchors()
        {
            m_Settled = 0;
            for (var i = 0; i < m_Bones.Count; i++)
            {
                m_AnchorSum[i] = Vector3.zero;
                m_AnchorCount[i] = 0;
            }
        }

        /// <summary>Longest a repeated sample is pushed along the motion before being filtered again (s).</summary>
        const float k_MaxSampleAge = 0.05f;

        /// <summary>Fastest a finger joint turns (deg/s): beyond, it is a tracking glitch, not a finger.</summary>
        const float k_MaxJointSpeed = 3000f;

        /// <summary>Tracking briefly lost: everything stays put, the joints hold their last bend.</summary>
        void Hold()
        {
            if (m_Palm == null)
                return;
            m_Palm.linearVelocity = Vector3.zero;
            m_Palm.angularVelocity = Vector3.zero;
            for (var i = 0; i < m_Bones.Count; i++)
            {
                var body = m_Bones[i].Body;
                if (body == null || !m_TargetValid[i])
                    continue;
                body.xDrive = Drive(body.xDrive, m_Target[i].x);
                body.yDrive = Drive(body.yDrive, m_Target[i].y);
                body.zDrive = Drive(body.zDrive, m_Target[i].z);
            }
        }

        /// <summary>
        /// Takes the sample in. The filters only step on a NEW sample (a physics step may come with the same one: read
        /// twice it would look like a stop then a double jump); in between, their output is pushed along the motion.
        /// </summary>
        void ReadPose(HandSample sample, float dt)
        {
            var palm = sample.Poses[XRHandJointID.Palm.ToIndex()];
            // A sample repeated for long (hand perfectly still, tracking frozen) is filtered again: pushed along the
            // last motion without limit it ran away (440 mm in the replay of a still hand).
            var fresh = m_Teleport || !m_HadSample || palm.position != m_LastRawPalm.position
                || palm.rotation != m_LastRawPalm.rotation || m_SampleAge + dt > k_MaxSampleAge;
            m_SampleAge += dt;
            // Pushed on time only while the hand is FREE: a finger held back by an object means grasping, where the
            // tracking noise matters and the lag does not (measured: leading the pose shook a squeezed object 11 mm).
            var free = MaxLag() < m_Settings.FreeLag;
            for (var i = 0; i < m_Count; i++)
            {
                m_Filters[i].CompensateLag = free && m_Settings.CompensateFilterLag;
                m_Filters[i].Predict = free ? m_Settings.PredictTime : 0f;
            }
            var sampleDt = m_SampleAge;
            if (fresh)
            {
                m_SampleAge = 0f;
                m_LastRawPalm = palm;
                m_HadSample = true;
            }
            for (var i = XRHandJointID.BeginMarker.ToIndex(); i < m_Count; i++)
            {
                m_Has[i] = sample.Has[i];
                if (!m_Has[i])
                {
                    m_Filters[i].Reset();
                    continue;
                }
                m_Raw[i] = sample.Poses[i];
                m_Radius[i] = sample.Radius[i] > 0f ? sample.Radius[i] : m_Settings.FingerRadius;
                if (fresh)
                {
                    if (m_Teleport)
                        m_Filters[i].Reset();   // Hand reappearing: start from where it is, not from where it was lost.
                    m_Tracked[i] = m_Filters[i].Step(m_Raw[i], sampleDt);
                }
                else
                    m_Tracked[i] = m_Filters[i].Output(m_SampleAge);
                m_Smoothed[i] = m_Filters[i].Filtered;
            }
        }

        Pose Tracked(XRHandJointID id) => m_Tracked[id.ToIndex()];
        Pose Smoothed(XRHandJointID id) => m_Smoothed[id.ToIndex()];

        ArticulationDrive Drive(ArticulationDrive drive, float target, float targetSpeed = 0f)
        {
            drive.stiffness = m_Settings.JointStiffness;
            drive.damping = m_Settings.JointDamping;
            drive.forceLimit = m_Settings.JointForceLimit;
            drive.target = target;
            drive.targetVelocity = targetSpeed;
            return drive;
        }

        /// <summary>The user's bone lengths into the joint anchors and the colliders, the hand put straight onto tracking.</summary>
        void Calibrate()
        {
            FitPalm();
            for (var i = 0; i < m_Bones.Count; i++)
            {
                var bone = m_Bones[i];
                if (bone.Body == null || !m_Has[bone.Joint.ToIndex()])
                    continue;
                // Lengths AVERAGED over the settling samples (else from the smoothed joints: the predicted ones are
                // pushed along each joint's own speed).
                bone.Body.parentAnchorPosition = m_AnchorCount[i] > 0
                    ? m_AnchorSum[i] / m_AnchorCount[i]
                    : FingerJoint.Anchor(Smoothed(m_Parent[bone]), Smoothed(bone.Joint));
                bone.Body.anchorPosition = Vector3.zero;
                if (m_Has[bone.Next.ToIndex()])
                    FitBone(bone);
            }
            if (m_Palm == null)
                return;
            var palm = Tracked(XRHandJointID.Palm);
            m_Palm.TeleportRoot(palm.position, palm.rotation);
            m_Palm.linearVelocity = Vector3.zero;
            m_Palm.angularVelocity = Vector3.zero;
            StringBuilder mismatch = null;
            for (var i = 0; i < m_Bones.Count; i++)
            {
                var bone = m_Bones[i];
                m_TargetValid[i] = false;
                if (bone.Body == null)
                    continue;
                var t = FingerJoint.Targets(Tracked(m_Parent[bone]).rotation, Tracked(bone.Joint).rotation) * Mathf.Deg2Rad;
                var position = Reduced(bone.Body, t, out var count);
                if (bone.Body.dofCount != count)
                {
                    // PhysX would reject it (assert) and leave the joint wherever it is: say which joint, skip it.
                    (mismatch ??= new StringBuilder()).Append($" {bone.Body.name} (PhysX {bone.Body.dofCount}, free axes {count})");
                    continue;
                }
                bone.Body.jointPosition = position;
                bone.Body.jointVelocity = Reduced(bone.Body, Vector3.zero, out _);
            }
            if (mismatch != null && !m_MismatchReported)
            {
                m_MismatchReported = true;
                UnityEngine.Debug.LogWarning($"PhysicsHands {m_Handedness}: joint positions not set, axis count differs:{mismatch}");
            }
        }

        bool m_MismatchReported;

        /// <summary>Joint coordinates for the free axes only (in X, Y, Z order), clamped to the authored limits.</summary>
        static ArticulationReducedSpace Reduced(ArticulationBody body, Vector3 radians, out int count)
        {
            var values = new float[3];
            var n = 0;
            Add(body.twistLock, body.xDrive, radians.x);
            Add(body.swingYLock, body.yDrive, radians.y);
            Add(body.swingZLock, body.zDrive, radians.z);
            count = n;
            return n switch
            {
                0 => new ArticulationReducedSpace(),
                1 => new ArticulationReducedSpace(values[0]),
                2 => new ArticulationReducedSpace(values[0], values[1]),
                _ => new ArticulationReducedSpace(values[0], values[1], values[2]),
            };

            void Add(ArticulationDofLock dofLock, ArticulationDrive drive, float value)
            {
                if (dofLock == ArticulationDofLock.LockedMotion)
                    return;
                if (dofLock == ArticulationDofLock.LimitedMotion)
                    value = Mathf.Clamp(value, drive.lowerLimit * Mathf.Deg2Rad, drive.upperLimit * Mathf.Deg2Rad);
                values[n++] = value;
            }
        }

        /// <summary>The root follows the tracked palm by velocity; far off: passes through to it (collisions off).</summary>
        void DrivePalm(float dt)
        {
            if (m_Palm == null)
                return;
            var palm = Tracked(XRHandJointID.Palm);
            // Non-finite palm (solver blow-up): taken back onto tracking like a far one.
            if (!IsFinite(m_Palm.transform.position)
                || (palm.position - m_Palm.transform.position).sqrMagnitude > m_Settings.SnapDistance * m_Settings.SnapDistance)
            {
                // Real hand far away (pushed deep into the table, tracking jump): the physics hand PASSES THROUGH to
                // it, collisions off, instead of being teleported INTO the table and blown out of it. Collisions come
                // back once it is out of everything.
                SetCollisions(false);
                m_Phasing = true;
                m_PhasingTime = 0f;
                m_HasPalmTarget = false;
                Calibrate();
                return;
            }
            if (m_Phasing)
            {
                m_PhasingTime += dt;
                if (OutOfEverything())
                {
                    m_Phasing = false;
                    SetCollisions(true);
                }
                else if (m_PhasingTime > 2f && m_PhasingTime - dt <= 2f)
                    UnityEngine.Debug.LogWarning($"PhysicsHands {m_Handedness}: still inside something after 2 s, collisions stay off " +
                                                 "until the hand is out of it.");
            }
            var origin = m_Palm.transform.position;
            // Free: catch the real palm in ONE step (exact follow). Touching something: catch it over ContactResponse
            // seconds instead. Measured (replay, real hand 2 cm through a table): with the one-step catch-up the palm
            // stayed on the table but its endless push went into the fingers, which were driven THROUGH the table
            // (16 mm, then 74 mm and stuck under it).
            // "Touching" = held BACK (the last target was not reached) next to something: a hand gliding past a surface
            // reaches its targets and stays exact (measured: near-miss counted as contact made it trail 37 mm).
            var heldBack = m_HasPalmTarget && (origin - m_PalmTarget).sqrMagnitude > k_HeldBack * k_HeldBack;
            var catchUp = heldBack && Touching() ? Mathf.Max(dt, m_Settings.ContactResponse) : dt;
            m_PalmTarget = palm.position;
            m_HasPalmTarget = true;
            var (linear, angular) = BoneDrive.Velocities(origin, m_Palm.transform.rotation, palm, catchUp,
                m_Settings.MaxBoneSpeed, m_Settings.MaxBoneAngularSpeed);
            // The body's velocity is that of its CENTRE OF MASS: turning about it moves the palm joint by w x r. Asked
            // for the joint's velocity, the palm would miss its target on every wrist turn.
            m_Palm.linearVelocity = linear + Vector3.Cross(angular, m_Palm.worldCenterOfMass - origin);
            m_Palm.angularVelocity = angular;
        }

        void SetCollisions(bool on)
        {
            if (m_Colliders == null)
                return;
            foreach (var collider in m_Colliders)
            {
                if (collider != null)
                    collider.enabled = on;
            }
            foreach (var finger in m_Fingers)
            {
                finger.Phasing = false;
                finger.Far = 0f;
            }
            // Physics.IgnoreCollision is forgotten when a collider is disabled: set it again.
            if (on && m_Settings != null)
                m_Settings.IgnoreInteractionColliders(m_Colliders);
        }

        internal Collider[] Colliders => m_Colliders;

        /// <summary>No hand collider overlaps anything solid (other than the hands): collisions can come back.</summary>
        bool OutOfEverything() => !Overlaps(m_Colliders, 0f);

        /// <summary>A hand collider touches something solid (within a few mm).</summary>
        bool Touching() => m_Colliders != null && m_Colliders.Length > 0 && m_Colliders[0].enabled && Overlaps(m_Colliders, k_TouchMargin);

        const float k_TouchMargin = 0.003f;

        /// <summary>Palm further than this (m) from where it was sent last step: something held it back.</summary>
        const float k_HeldBack = 0.001f;

        Vector3 m_PalmTarget;
        bool m_HasPalmTarget;

        bool Overlaps(Collider[] colliders, float margin)
        {
            var mask = ~(1 << m_Settings.LayerIndex);
            foreach (var collider in colliders)
            {
                if (collider == null || !collider.gameObject.activeInHierarchy)
                    continue;
                if (collider is CapsuleCollider capsule)
                {
                    var t = capsule.transform;
                    var radius = capsule.radius * Mathf.Max(t.lossyScale.x, t.lossyScale.z) + capsule.contactOffset + margin;
                    var half = Mathf.Max(0f, capsule.height * t.lossyScale.y / 2f - radius);
                    var center = t.TransformPoint(capsule.center);
                    var up = t.up;
                    if (Physics.CheckCapsule(center - up * half, center + up * half, radius, mask, QueryTriggerInteraction.Ignore))
                        return true;
                }
                else if (collider is BoxCollider box)
                {
                    var t = box.transform;
                    var extents = Vector3.Scale(box.size, t.lossyScale) / 2f + Vector3.one * (box.contactOffset + margin);
                    if (Physics.CheckBox(t.TransformPoint(box.center), extents, t.rotation, mask, QueryTriggerInteraction.Ignore))
                        return true;
                }
            }
            return false;
        }

        HandSample m_LastSample;

        void LateUpdate()
        {
            if (m_Visual == null || m_Settings == null)
                return;
            switch (m_Settings.VisibleMode)
            {
                case VisibleHand.Tracking:
                    // Posed again just before rendering with the freshest tracking (PhysicsHands, BeforeRender); this
                    // pass covers replays and the frames without one.
                    PoseVisual(m_LastSample);
                    return;
                case VisibleHand.Physics:
                    var show = Visible;
                    if (m_Visual.activeSelf != show)
                        m_Visual.SetActive(show);
                    if (!show)
                        return;
                    foreach (var visual in m_VisualJoints)
                    {
                        if (visual.Bone != null && TryPhysicsPose(visual.Joint, out var pose))
                            visual.Bone.SetPositionAndRotation(pose.position, pose.rotation);
                    }
                    return;
                default:
                    if (m_Visual.activeSelf)
                        m_Visual.SetActive(false);
                    return;
            }
        }

        /// <summary>
        /// The hand model on the TRACKED joints, as given (no filter, no physics): purely visual. Hidden while the hand
        /// is not tracked or not yet calibrated.
        /// </summary>
        internal void PoseVisual(HandSample sample)
        {
            if (m_Visual == null || m_Settings == null || m_Settings.VisibleMode != VisibleHand.Tracking)
                return;
            var show = m_Active && sample != null && sample.HasRoot;
            if (m_Visual.activeSelf != show)
                m_Visual.SetActive(show);
            if (!show)
                return;
            foreach (var visual in m_VisualJoints)
            {
                var i = visual.Joint.ToIndex();
                if (visual.Bone != null && sample.Has[i])
                    visual.Bone.SetPositionAndRotation(sample.Poses[i].position, sample.Poses[i].rotation);
            }
        }

        // ------------------------------------------------------------ divergence guard (per finger)

        sealed class Finger
        {
            public readonly List<int> Bones = new();
            public Collider[] Colliders;
            public float Far;
            public bool Phasing;
        }

        readonly List<Finger> m_Fingers = new();

        /// <summary>Fingers = chains of bones from the palm (indices in <see cref="m_Bones"/>), with their colliders.</summary>
        void BuildFingers()
        {
            m_Fingers.Clear();
            for (var i = 0; i < m_Bones.Count; i++)
            {
                if (m_Parent[m_Bones[i]] != XRHandJointID.Palm)
                    continue;
                var finger = new Finger();
                var colliders = new List<Collider>();
                for (var bone = m_Bones[i]; bone != null; bone = m_ByJoint.TryGetValue(bone.Next, out var next) ? next : null)
                {
                    finger.Bones.Add(m_Bones.IndexOf(bone));
                    if (bone.Capsule != null)
                        colliders.Add(bone.Capsule);
                }
                finger.Colliders = colliders.ToArray();
                m_Fingers.Add(finger);
            }
        }

        /// <summary>Fingers put straight back onto tracking since the start (tests, logs).</summary>
        internal int FingerResets { get; private set; }

        /// <summary>
        /// Each finger is compared with the tracked one IN THE PALM'S FRAME (a palm pressed on the table is not a finger
        /// gone wrong). Free and off by more than <see cref="PhysicsHands.FingerResetDistance"/> for
        /// <see cref="PhysicsHands.FingerResetTime"/>, or touching something and off by more than
        /// <see cref="PhysicsHands.FingerStuckDistance"/> for <see cref="PhysicsHands.FingerStuckTime"/> (hooked under the
        /// table), or not finite: its joints are set onto the tracked bend, at rest, and its colliders stay off until it
        /// is out of everything. A finger merely closed on an object is left alone.
        /// </summary>
        void GuardFingers(float dt)
        {
            if (m_Palm == null || m_Phasing)
                return;
            var palm = m_Palm.transform;
            var tracked = Tracked(XRHandJointID.Palm);
            var inverse = Quaternion.Inverse(tracked.rotation);
            foreach (var finger in m_Fingers)
            {
                if (finger.Phasing && !Overlaps(finger.Colliders, 0f))
                {
                    finger.Phasing = false;
                    SetFingerCollisions(finger, true);
                }
                var gap = 0f;
                var broken = false;
                foreach (var i in finger.Bones)
                {
                    var bone = m_Bones[i];
                    if (bone.Body == null || !m_Has[bone.Joint.ToIndex()])
                        continue;
                    var body = bone.Body.transform.position;
                    if (!IsFinite(body))
                    {
                        broken = true;
                        break;
                    }
                    var wanted = palm.position + palm.rotation * (inverse * (Tracked(bone.Joint).position - tracked.position));
                    gap = Mathf.Max(gap, Vector3.Distance(body, wanted));
                }
                var touching = !finger.Phasing && gap > m_Settings.FingerResetDistance && Overlaps(finger.Colliders, k_TouchMargin);
                var limit = touching ? m_Settings.FingerStuckDistance : m_Settings.FingerResetDistance;
                var time = touching ? m_Settings.FingerStuckTime : m_Settings.FingerResetTime;
                finger.Far = gap > limit ? finger.Far + dt : 0f;
                if (broken || finger.Far >= time - 1e-5f)
                    ResetFinger(finger);
            }
        }

        /// <summary>Degrees a joint may go past its authored limit before it is put back on it.</summary>
        const float k_LimitSlack = 2f;

        /// <summary>Joints put back inside their limits since the start (tests, logs).</summary>
        internal int LimitProjections { get; private set; }

        /// <summary>
        /// PhysX limits are stiff, not hard: a contact pushing on a finger (table, the other hand's object) or a kick
        /// of the palm let a joint pass its limit by 10-60 deg (measured, HandsStressTests). Any joint more than
        /// <see cref="k_LimitSlack"/> past is set back ON its limit, its outward speed removed: the anatomical range
        /// holds whatever the contacts do.
        /// </summary>
        void KeepInsideLimits()
        {
            foreach (var bone in m_Bones)
            {
                var body = bone.Body;
                if (body == null || body.dofCount == 0)
                    continue;
                var position = body.jointPosition;
                var velocity = body.jointVelocity;
                if (position.dofCount != body.dofCount || velocity.dofCount != body.dofCount)
                    continue;
                var n = 0;
                var changed = false;
                Axis(body.twistLock, body.xDrive);
                Axis(body.swingYLock, body.yDrive);
                Axis(body.swingZLock, body.zDrive);
                if (!changed)
                    continue;
                body.jointPosition = position;
                body.jointVelocity = velocity;
                LimitProjections++;

                void Axis(ArticulationDofLock dofLock, ArticulationDrive drive)
                {
                    if (dofLock == ArticulationDofLock.LockedMotion)
                        return;
                    var i = n++;
                    if (dofLock != ArticulationDofLock.LimitedMotion || i >= position.dofCount)
                        return;
                    var value = position[i] * Mathf.Rad2Deg;
                    if (float.IsNaN(value))
                    {
                        position[i] = 0f;
                        velocity[i] = 0f;
                        changed = true;
                    }
                    else if (value < drive.lowerLimit - k_LimitSlack)
                    {
                        position[i] = drive.lowerLimit * Mathf.Deg2Rad;
                        velocity[i] = Mathf.Max(0f, velocity[i]);
                        changed = true;
                    }
                    else if (value > drive.upperLimit + k_LimitSlack)
                    {
                        position[i] = drive.upperLimit * Mathf.Deg2Rad;
                        velocity[i] = Mathf.Min(0f, velocity[i]);
                        changed = true;
                    }
                }
            }
        }

        void ResetFinger(Finger finger)
        {
            finger.Far = 0f;
            FingerResets++;
            foreach (var i in finger.Bones)
            {
                var bone = m_Bones[i];
                if (bone.Body == null || !m_Has[bone.Joint.ToIndex()] || !m_Has[m_Parent[bone].ToIndex()])
                    continue;
                var t = FingerJoint.Targets(Tracked(m_Parent[bone]).rotation, Tracked(bone.Joint).rotation) * Mathf.Deg2Rad;
                var position = Reduced(bone.Body, t, out var count);
                if (bone.Body.dofCount != count)
                    continue;
                bone.Body.jointPosition = position;
                bone.Body.jointVelocity = Reduced(bone.Body, Vector3.zero, out _);
            }
            // Put back possibly INTO something (the tracked finger is in the table): no collisions until it is out, else
            // PhysX would shoot it out.
            finger.Phasing = true;
            SetFingerCollisions(finger, false);
            if (m_Settings.LogSizes)
                UnityEngine.Debug.Log($"PhysicsHands {m_Handedness}: finger {m_Bones[finger.Bones[0]].Joint} put back onto tracking");
        }

        void SetFingerCollisions(Finger finger, bool on)
        {
            foreach (var collider in finger.Colliders)
            {
                if (collider != null)
                    collider.enabled = on;
            }
            if (on)
                m_Settings.IgnoreInteractionColliders(finger.Colliders);
        }

        static bool IsFinite(Vector3 v) => !float.IsNaN(v.x + v.y + v.z) && !float.IsInfinity(v.x + v.y + v.z);

        /// <summary>
        /// Where a joint is on the PHYSICS hand: its own body (palm, phalanges); else the body it hangs from (palm for
        /// the wrist and the finger metacarpals, last phalanx for a fingertip), offset as tracking places it.
        /// </summary>
        internal bool TryPhysicsPose(XRHandJointID joint, out Pose pose)
        {
            pose = default;
            if (joint == XRHandJointID.Palm && m_Palm != null)
            {
                pose = new Pose(m_Palm.transform.position, m_Palm.transform.rotation);
                return true;
            }
            if (m_ByJoint.TryGetValue(joint, out var own) && own.Body != null)
            {
                pose = new Pose(own.Body.transform.position, own.Body.transform.rotation);
                return true;
            }
            Transform anchor;
            XRHandJointID anchorJoint;
            if (m_ByNext.TryGetValue(joint, out var last) && last.Body != null)
            {
                anchor = last.Body.transform;
                anchorJoint = last.Joint;
            }
            else if (m_Palm != null)
            {
                anchor = m_Palm.transform;
                anchorJoint = XRHandJointID.Palm;
            }
            else
                return false;
            if (m_Has == null || !m_Has[joint.ToIndex()] || !m_Has[anchorJoint.ToIndex()])
                return false;
            // Offset from the SMOOTHED joints: a fingertip is a fixed length past its last phalanx.
            var a = Smoothed(anchorJoint);
            var j = Smoothed(joint);
            var inverse = Quaternion.Inverse(a.rotation);
            pose = new Pose(anchor.position + anchor.rotation * (inverse * (j.position - a.position)),
                anchor.rotation * (inverse * j.rotation));
            return true;
        }

        /// <summary>Largest gap (m) between a physics joint and where the drives send it: how hard the hand presses on something.</summary>
        internal float MaxLag()
        {
            var lag = 0f;
            if (m_Has == null || !Visible)
                return lag;
            foreach (var bone in m_Bones)
            {
                if (bone.Body != null && m_Has[bone.Joint.ToIndex()])
                    lag = Mathf.Max(lag, Vector3.Distance(bone.Body.transform.position, Tracked(bone.Joint).position));
            }
            return lag;
        }

        /// <summary>Palm box: from the wrist to the knuckles, as wide as the knuckles.</summary>
        void FitPalm()
        {
            if (m_PalmBox == null)
                return;
            var wrist = Smoothed(XRHandJointID.Wrist).position;
            var knuckles = Smoothed(XRHandJointID.MiddleProximal).position;
            var across = Smoothed(XRHandJointID.IndexProximal).position - Smoothed(XRHandJointID.LittleProximal).position;
            var along = knuckles - wrist;
            if (along.sqrMagnitude < 1e-6f || across.sqrMagnitude < 1e-6f)
                return;
            var palm = Smoothed(XRHandJointID.Palm);
            var inverse = Quaternion.Inverse(palm.rotation);
            var shape = m_PalmBox.transform;
            shape.localPosition = inverse * ((wrist + knuckles) / 2f - palm.position);
            shape.localRotation = inverse * Quaternion.LookRotation(along, Vector3.Cross(along, across));
            shape.localScale = Vector3.one;
            var size = new Vector3(across.magnitude + 2f * Radius(XRHandJointID.MiddleProximal), m_Settings.PalmThickness, along.magnitude);
            m_PalmBox.size = size;
            if (m_PalmDebug != null)
                m_PalmDebug.localScale = size;
        }

        float Radius(XRHandJointID id)
            => Mathf.Clamp(m_Radius[id.ToIndex()] * m_Settings.RadiusScale, m_Settings.MinRadius, m_Settings.MaxRadius);

        /// <summary>Capsule over the phalanx: from this joint to the next, as thick as this joint.</summary>
        void FitBone(Bone bone)
        {
            if (bone.Capsule == null)
                return;
            var from = Smoothed(bone.Joint);
            var along = Smoothed(bone.Next).position - from.position;
            var length = along.magnitude;
            if (length < 1e-4f)
                return;
            var radius = Radius(bone.Joint);
            var inverse = Quaternion.Inverse(from.rotation);
            var shape = bone.Capsule.transform;
            // Rounded ends centred on the joints (the next phalanx overlaps them)... except at the fingertip: there the
            // tracked "tip" joint IS the end of the finger, so the cap must stop on it, not a radius beyond it.
            var tip = IsTip(bone.Next);
            var height = tip ? length + radius : length + 2f * radius;
            shape.localPosition = inverse * (along / 2f - (tip ? along.normalized * (radius / 2f) : Vector3.zero));
            shape.localRotation = inverse * Quaternion.FromToRotation(Vector3.up, along);
            shape.localScale = Vector3.one;
            bone.Capsule.direction = 1;
            bone.Capsule.center = Vector3.zero;
            bone.Capsule.radius = radius;
            bone.Capsule.height = Mathf.Max(height, 2f * radius);
            if (bone.Debug != null)
                bone.Debug.localScale = new Vector3(2f * radius, bone.Capsule.height / 2f, 2f * radius);
        }

        internal static bool IsTip(XRHandJointID id) => id == XRHandJointID.ThumbTip || id == XRHandJointID.IndexTip
            || id == XRHandJointID.MiddleTip || id == XRHandJointID.RingTip || id == XRHandJointID.LittleTip;

        /// <summary>Phalanx lengths and radii in mm, for checking the colliders against a real hand (logcat).</summary>
        string Report()
        {
            // Lag: gap between each physics joint and where its drive sends it, in mm (free hand: should stay within 2-3 mm).
            var text = new StringBuilder($"PhysicsHands {m_Handedness} lag max {MaxLag() * 1000f:0} mm (mm, length x radius):");
            foreach (var bone in m_Bones)
            {
                var length = (Smoothed(bone.Next).position - Smoothed(bone.Joint).position).magnitude;
                text.Append($" {bone.Joint}={length * 1000f:0}x{Radius(bone.Joint) * 1000f:0.0}");
            }
            if (m_PalmBox != null)
                text.Append($" | palm {m_PalmBox.size.x * 1000f:0}x{m_PalmBox.size.z * 1000f:0}");
            // Tracked bends the authored joint limits cannot reach (degrees): which limit to widen, or flip, in the prefab.
            text.Append(" | limits:");
            var any = false;
            foreach (var bone in m_Bones)
            {
                if (bone.Body == null || !m_Has[bone.Joint.ToIndex()])
                    continue;
                var t = FingerJoint.Targets(Tracked(m_Parent[bone]).rotation, Tracked(bone.Joint).rotation);
                any |= Outside(text, bone.Joint, "X", bone.Body.twistLock, bone.Body.xDrive, t.x);
                any |= Outside(text, bone.Joint, "Y", bone.Body.swingYLock, bone.Body.yDrive, t.y);
                any |= Outside(text, bone.Joint, "Z", bone.Body.swingZLock, bone.Body.zDrive, t.z);
            }
            if (!any)
                text.Append(" all inside");
            return text.ToString();
        }

        static bool Outside(StringBuilder text, XRHandJointID joint, string axis, ArticulationDofLock dofLock, ArticulationDrive drive, float value)
        {
            var (low, high) = dofLock switch
            {
                ArticulationDofLock.LockedMotion => (0f, 0f),
                ArticulationDofLock.LimitedMotion => (drive.lowerLimit, drive.upperLimit),
                _ => (float.MinValue, float.MaxValue),
            };
            const float slack = 5f;
            if (value >= low - slack && value <= high + slack)
                return false;
            text.Append($" {joint}.{axis}={value:0}[{low:0},{high:0}]");
            return true;
        }

        void ShowDebug(bool show)
        {
            if (m_PalmDebug != null && m_PalmDebug.gameObject.activeSelf != show)
                m_PalmDebug.gameObject.SetActive(show);
            foreach (var bone in m_Bones)
            {
                if (bone.Debug != null && bone.Debug.gameObject.activeSelf != show)
                    bone.Debug.gameObject.SetActive(show);
            }
        }

        void SetActive(bool active)
        {
            if (m_Active == active)
                return;
            m_Active = active;
            if (!active)
            {
                m_Teleport = true;   // Back from a tracking loss: jump, do not sweep through the table.
                m_HadSample = false;
                m_HasPalmTarget = false;
                ResetAnchors();
            }
            for (var i = 0; i < transform.childCount; i++)
                transform.GetChild(i).gameObject.SetActive(active);
            if (active)
                m_Settings.IgnoreInteractionColliders(m_Colliders);
        }
    }
}
