using System;
using UnityEngine;

namespace Evaveo.MRKit.Hands
{
    /// <summary>
    /// An object the hands catch physically. At rest it stays kinematic (in its slot, on its plate:
    /// nothing drifts). As soon as a hand collider reaches it, it becomes a normal physics object
    /// (gravity, friction) that the fingers push and wedge, and falls when the hand opens. No parenting, no
    /// freezing. Grasped from both sides by one hand (a finger, and the thumb or the palm), the grip assist
    /// adds a SOFT joint to that palm until the hand opens (<see cref="IsAssisted"/>): friction alone let
    /// the tracking noise shake it out of the fingers (option <c>GripAssist</c> of <see cref="PhysicsHands"/>).
    /// It counts as <see cref="Taken"/> once it has left its spot (<c>TakeDistance</c>); once it lies
    /// still and untouched, <see cref="Settled"/> fires so its owner decides where it belongs (and calls
    /// <see cref="Rest"/>), or, if it never really left its spot, it is simply put back. Set
    /// <see cref="Suspended"/> while the pinch / ray holds it. Tuning comes from the scene's
    /// <see cref="PhysicsHands"/>; without one (module off in this XP) it is a plain object.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class HandTouchBody : MonoBehaviour
    {
        static readonly Collider[] s_Hits = new Collider[4];

        readonly SettleTimer m_Settle = new();
        Rigidbody m_Body;
        Collider[] m_Colliders;
        bool m_Applied;
        float m_LastTouch = -100f;
        Transform m_RestParent;
        Vector3 m_RestPosition;
        Quaternion m_RestRotation;
        readonly System.Collections.Generic.HashSet<Collider> m_Contacts = new();
        Vector3 m_HandVelocity;
        int m_StepContacts;
        float m_NextGripLog;
        float m_SlipSum;
        int m_SlipSteps;
        int m_ContactSum;

        // Grip assist: contact kinds per hand this step (index = Handedness), that hand's palm, the joint while grasped.
        readonly int[] m_Kinds = new int[3];
        readonly Transform[] m_PalmOf = new Transform[3];
        readonly GraspLatch m_Grasp = new();
        ConfigurableJoint m_Joint;
        Transform m_JointPalm;
        int m_JointHand;
        Vector3 m_AttachLocal;
        int m_Candidate;

        /// <summary>Tied to a palm by the grip assist (grasped from both sides).</summary>
        public bool IsAssisted => m_Joint != null;

        /// <summary>Hand colliders touching it during the last physics step.</summary>
        public int HandContacts { get; private set; }

        /// <summary>Speed of the object relative to the hand bones touching it (m/s): the slip.</summary>
        public float Slip { get; private set; }

        /// <summary>Woken by a hand and not set down yet.</summary>
        public bool IsLoose { get; private set; }

        /// <summary>Loose and moved far enough from its spot to count as taken.</summary>
        public bool IsTaken { get; private set; }

        /// <summary>A hand touched it during the last physics steps.</summary>
        public bool IsTouched => Time.time - m_LastTouch < 0.1f;

        /// <summary>Held by something else (pinch, ray): the hands leave it alone.</summary>
        public bool Suspended { get; set; }

        public event Action<HandTouchBody> Taken;
        public event Action<HandTouchBody> Settled;

        void Awake()
        {
            m_Body = GetComponent<Rigidbody>();
            m_Colliders = GetComponentsInChildren<Collider>();
            m_Body.interpolation = RigidbodyInterpolation.Interpolate;
            m_Body.collisionDetectionMode = CollisionDetectionMode.Discrete;   // Speculative contacts pushed it before the finger touched: it jumped.
            m_Body.solverIterations = 20;
            ApplySettings();
        }

        /// <summary>Mass, friction and contact distance from the scene's module (it may appear after this object).</summary>
        void ApplySettings()
        {
            var settings = PhysicsHands.Instance;
            if (m_Applied || settings == null)
                return;
            m_Applied = true;
            m_Body.mass = settings.ObjectMass;
            m_Body.maxDepenetrationVelocity = settings.MaxDepenetration;
            foreach (var collider in m_Colliders)
            {
                if (collider.isTrigger)
                    continue;
                collider.contactOffset = settings.ContactOffset;   // Squeezed for real, not in thin air.
                if (settings.GripMaterial != null)
                    collider.sharedMaterial = settings.GripMaterial;
            }
        }

        void OnCollisionEnter(Collision collision) => Touched(collision.collider);
        void OnCollisionStay(Collision collision) => Touched(collision.collider);

        void Touched(Collider other)
        {
            var part = other.GetComponent<HandPart>();
            if (part == null)
                return;
            m_LastTouch = Time.time;
            var hand = (int)part.Hand;
            if (hand > 0 && hand < m_Kinds.Length)
            {
                m_Kinds[hand] |= 1 << (int)part.Kind;
                if (m_PalmOf[hand] == null)
                    m_PalmOf[hand] = part.Palm;
            }
            if (!m_Contacts.Add(other))
                return;
            if (other.attachedArticulationBody != null)
                m_HandVelocity += other.attachedArticulationBody.linearVelocity;
            else if (other.attachedRigidbody != null)
                m_HandVelocity += other.attachedRigidbody.linearVelocity;
        }

        void FixedUpdate()
        {
            if (PhysicsHands.Instance == null)
                return;   // Module off in this XP: a plain object.
            ApplySettings();
            MeasureGrip();
            Assist();
            // At rest the object is kinematic, like the hand: PhysX reports no contact between two
            // kinematic bodies, so look for a hand collider reaching it.
            if (IsLoose || Suspended || !HandReaches())
                return;
            m_LastTouch = Time.time;
            Loosen();
        }

        /// <summary>Contacts of the last step (collision callbacks run after FixedUpdate), and the grip log.</summary>
        void MeasureGrip()
        {
            HandContacts = m_Contacts.Count;
            Slip = HandContacts > 0 && !m_Body.isKinematic
                ? (m_Body.linearVelocity - m_HandVelocity / HandContacts).magnitude
                : 0f;
            m_Contacts.Clear();
            m_HandVelocity = Vector3.zero;

            var settings = PhysicsHands.Instance;
            if (!IsLoose || Suspended || !settings.LogGrip)
                return;
            if (HandContacts > 0)
            {
                m_SlipSum += Slip;
                m_SlipSteps++;
            }
            m_ContactSum += HandContacts;
            m_StepContacts++;
            if (Time.time < m_NextGripLog)
                return;
            m_NextGripLog = Time.time + 0.5f;
            Debug.Log($"[GRIP] {name}: contacts {(m_StepContacts > 0 ? m_ContactSum / (float)m_StepContacts : 0f):0.0}, " +
                      $"slip {(m_SlipSteps > 0 ? m_SlipSum / m_SlipSteps * 100f : 0f):0.0} cm/s, " +
                      $"speed {(m_Body.isKinematic ? 0f : m_Body.linearVelocity.magnitude * 100f):0.0} cm/s, " +
                      $"height {(transform.position.y - RestWorld.y) * 100f:0.0} cm, bones pushed back {settings.MaxLag * 1000f:0} mm" +
                      (IsTaken ? ", taken" : "") + (IsAssisted ? ", assisted" : ""));
            m_SlipSum = 0f;
            m_SlipSteps = 0;
            m_ContactSum = 0;
            m_StepContacts = 0;
        }

        /// <summary>
        /// Grip assist. Held from both sides by one hand for a moment: a soft joint (spring towards where it was
        /// grasped, relative to the palm, force capped) ties it to that palm; the fingers keep touching it for real.
        /// Let go when the hand stops holding it from both sides, when it is stuck behind something, or when
        /// something else takes it (Suspended, Rest).
        /// </summary>
        void Assist()
        {
            var settings = PhysicsHands.Instance;
            var allowed = settings.GripAssist && IsLoose && !Suspended && !m_Body.isKinematic;
            // The hand already holding it keeps priority; otherwise the first hand holding it from both sides.
            var hand = 0;
            if (allowed)
            {
                if (m_Joint != null)
                    hand = GraspLatch.Opposing(m_Kinds[m_JointHand]) ? m_JointHand : 0;
                else if (GraspLatch.Opposing(m_Kinds[m_Candidate]) && m_Candidate != 0)
                    hand = m_Candidate;
                else
                {
                    for (var h = 1; h < m_Kinds.Length && hand == 0; h++)
                        hand = GraspLatch.Opposing(m_Kinds[h]) ? h : 0;
                    if (hand != m_Candidate)
                        m_Grasp.Reset();   // Another hand: start counting again.
                }
            }
            if (m_Joint == null)
                m_Candidate = hand;
            var palm = hand != 0 ? m_PalmOf[hand] : null;
            System.Array.Clear(m_Kinds, 0, m_Kinds.Length);
            System.Array.Clear(m_PalmOf, 0, m_PalmOf.Length);

            m_Grasp.GraspTime = settings.AssistGraspTime;
            m_Grasp.ReleaseTime = settings.AssistReleaseTime;
            var held = m_Grasp.Step(hand != 0, Time.fixedDeltaTime) && allowed;
            if (m_Joint != null)
            {
                var stuck = m_JointPalm == null
                    || (m_JointPalm.TransformPoint(m_AttachLocal) - transform.position).sqrMagnitude
                    > settings.AssistBreakDistance * settings.AssistBreakDistance;
                if (!held || stuck)
                    Release();
            }
            else if (held && palm != null)
                Attach(palm, hand, settings);
        }

        void Attach(Transform palm, int hand, PhysicsHands settings)
        {
            var articulation = palm.GetComponent<ArticulationBody>();
            var rigidbody = articulation == null ? palm.GetComponent<Rigidbody>() : null;
            if (articulation == null && rigidbody == null)
                return;
            m_Joint = gameObject.AddComponent<ConfigurableJoint>();
            if (articulation != null)
                m_Joint.connectedArticulationBody = articulation;
            else
                m_Joint.connectedBody = rigidbody;
            m_Joint.anchor = Vector3.zero;
            m_Joint.autoConfigureConnectedAnchor = true;   // The grasped pose is the target: no jump on attach.
            m_Joint.enableCollision = true;                // The palm still touches it for real.
            m_Joint.xMotion = m_Joint.yMotion = m_Joint.zMotion = ConfigurableJointMotion.Free;
            m_Joint.angularXMotion = m_Joint.angularYMotion = m_Joint.angularZMotion = ConfigurableJointMotion.Free;
            // Spring and damper from the object's own mass and inertia: the same feel whatever it weighs.
            var w = 2f * Mathf.PI * settings.AssistFrequency;
            var m = m_Body.mass;
            var linear = new JointDrive { positionSpring = m * w * w, positionDamper = 2f * m * w, maximumForce = settings.AssistMaxForce };
            m_Joint.xDrive = m_Joint.yDrive = m_Joint.zDrive = linear;
            var inertia = Mathf.Max(m_Body.inertiaTensor.x, Mathf.Max(m_Body.inertiaTensor.y, m_Body.inertiaTensor.z));
            m_Joint.rotationDriveMode = RotationDriveMode.Slerp;
            m_Joint.slerpDrive = new JointDrive
            {
                positionSpring = inertia * w * w, positionDamper = 2f * inertia * w, maximumForce = settings.AssistMaxForce,
            };
            m_JointPalm = palm;
            m_JointHand = hand;
            m_AttachLocal = palm.InverseTransformPoint(transform.position);
        }

        void Release()
        {
            if (m_Joint != null)
            {
                // Destroy waits for the end of the frame: drives off now so the next physics steps already let go.
                m_Joint.xDrive = m_Joint.yDrive = m_Joint.zDrive = m_Joint.slerpDrive = default;
                Destroy(m_Joint);
            }
            m_Joint = null;
            m_JointPalm = null;
            m_JointHand = 0;
            m_Grasp.Reset();
        }

        void OnDisable() => Release();

        bool HandReaches()
        {
            var mask = 1 << PhysicsHands.Instance.LayerIndex;
            foreach (var collider in m_Colliders)
            {
                if (collider == null || collider.isTrigger || !collider.enabled)
                    continue;
                var bounds = collider.bounds;
                if (Physics.OverlapBoxNonAlloc(bounds.center, bounds.extents + Vector3.one * 0.003f, s_Hits,
                        Quaternion.identity, mask, QueryTriggerInteraction.Ignore) > 0)
                    return true;
            }
            return false;
        }

        void Loosen()
        {
            IsLoose = true;
            IsTaken = false;
            m_RestParent = transform.parent;
            m_RestPosition = transform.localPosition;
            m_RestRotation = transform.localRotation;
            m_Settle.Reset();
            m_Body.isKinematic = false;
            m_Body.useGravity = true;
            m_Body.WakeUp();
        }

        /// <summary>
        /// Let go by a pinch / ray: it falls and rolls for real, and once still <see cref="Settled"/> fires
        /// (it already counts as taken), like a hand that put it down.
        /// </summary>
        public void Drop()
        {
            Suspended = false;
            Loosen();
            IsTaken = true;
            m_LastTouch = Time.time;
        }

        /// <summary>Back to rest: kinematic, no gravity, where it is (its owner places it).</summary>
        public void Rest()
        {
            Release();
            IsLoose = false;
            IsTaken = false;
            if (!m_Body.isKinematic)
            {
                m_Body.linearVelocity = Vector3.zero;
                m_Body.angularVelocity = Vector3.zero;
            }
            m_Body.isKinematic = true;
            m_Body.useGravity = false;
        }

        Vector3 RestWorld => m_RestParent != null ? m_RestParent.TransformPoint(m_RestPosition) : m_RestPosition;

        void Update()
        {
            if (!IsLoose || Suspended)
                return;
            var settings = PhysicsHands.Instance;
            var takeDistance = settings != null ? settings.TakeDistance : 0.06f;
            if (!IsTaken && (transform.position - RestWorld).sqrMagnitude > takeDistance * takeDistance)
            {
                IsTaken = true;
                Taken?.Invoke(this);
            }

            if (settings != null)
            {
                m_Settle.SettleSpeed = settings.SettleSpeed;
                m_Settle.SettleTime = settings.SettleTime;
                m_Settle.UntouchedTime = settings.UntouchedTime;
            }
            var fell = transform.position.y < RestWorld.y - (settings != null ? settings.FallDepth : 0.4f);
            var maxLoose = settings != null ? settings.MaxLooseTime : 4f;
            var tooLong = !IsTouched && Time.time - m_LastTouch > maxLoose;
            var speed = m_Body.isKinematic ? 0f : m_Body.linearVelocity.magnitude;
            if (!fell && !tooLong && !m_Settle.Step(speed, Time.time - m_LastTouch, Time.deltaTime))
                return;

            if (IsTaken)
            {
                Settled?.Invoke(this);
                return;
            }
            // Only nudged: back to its spot, as if never touched.
            Rest();
            transform.SetParent(m_RestParent, false);
            transform.SetLocalPositionAndRotation(m_RestPosition, m_RestRotation);
        }
    }
}
