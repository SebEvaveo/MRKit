using UnityEngine;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Geste d'un guide humanoïde (à poser sur l'objet de son <see cref="Animator"/>, couche avec « IK Pass ») : désigner
    /// un élément du plateau — le corps pivote en partie vers lui, le bras du côté de la cible se tend dans sa direction
    /// (visée calculée par IK, pas un clip par élément), la tête le regarde. Sans cible, la tête suit le visiteur (la
    /// caméra de ce casque). Piloté par l'action <c>point</c> du contenu (<see cref="ContentGuideView"/>).
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public sealed class GuidePointer : MonoBehaviour
    {
        [Tooltip("Ce qui pivote vers la cible (le corps). Vide : cet objet.")]
        [SerializeField] Transform m_Body;
        [Tooltip("Part de l'angle vers la cible que prend le corps (0 = immobile, 1 = face à la cible).")]
        [SerializeField, Range(0f, 1f)] float m_BodyTurn = 0.6f;
        [Tooltip("Pivot au plus (degrés) : au-delà, seul le bras va chercher la cible.")]
        [SerializeField, Range(0f, 180f)] float m_MaxBodyTurn = 70f;
        [Tooltip("Vitesse d'entrée / sortie du geste (par seconde).")]
        [SerializeField, Min(0.1f)] float m_Blend = 2.5f;
        [Tooltip("Bras tendu : poids de l'IK de la main (0..1).")]
        [SerializeField, Range(0f, 1f)] float m_ArmWeight = 0.85f;
        [Tooltip("Longueur du bras tendu, en fraction de la longueur épaule → main mesurée au repos.")]
        [SerializeField, Range(0.5f, 1.1f)] float m_Reach = 0.95f;
        [Tooltip("Hauteur visée au-dessus de la cible (m, monde) : le haut d'un monument plutôt que son pied.")]
        [SerializeField] float m_AimLift = 0.02f;
        [Tooltip("Regard : poids global et part du corps / de la tête (IK de regard d'Unity).")]
        [SerializeField, Range(0f, 1f)] float m_LookWeight = 0.8f;
        [SerializeField, Range(0f, 1f)] float m_LookBody = 0.2f;
        [SerializeField, Range(0f, 1f)] float m_LookHead = 0.8f;
        [Tooltip("Sans cible, regarder le visiteur (caméra de ce casque).")]
        [SerializeField] bool m_LookAtViewer = true;

        Animator m_Animator;
        Transform m_Target;
        float m_Weight;
        Quaternion m_RestRotation;
        bool m_HasRest;
        float m_ArmLength = -1f;

        Transform Body => m_Body != null ? m_Body : transform;

        /// <summary>Ce que le guide désigne ; null = rien.</summary>
        public Transform Target => m_Target;

        /// <summary>Désigne <paramref name="target"/> (null : baisse le bras et revient face à sa place).</summary>
        public void Aim(Transform target)
        {
            if (target != null)
            {
                m_Target = target;
                m_Goal = 1f;
            }
            else m_Goal = 0f;   // le bras redescend, la cible est lâchée à la fin du fondu
        }

        float m_Goal;

        void Awake()
        {
            m_Animator = GetComponent<Animator>();
            m_RestRotation = Body.localRotation;
            m_HasRest = true;
        }

        void OnDisable()
        {
            m_Weight = m_Goal = 0f;
            m_Target = null;
            if (m_HasRest) Body.localRotation = m_RestRotation;
        }

        void LateUpdate()
        {
            m_Weight = Mathf.MoveTowards(m_Weight, m_Goal, Time.deltaTime * m_Blend);
            if (m_Weight <= 0f && m_Goal <= 0f) m_Target = null;
            // Corps : rotation de repos, puis une part de l'angle vers la cible (dans le plan horizontal).
            var rest = Body.parent != null ? Body.parent.rotation * m_RestRotation : m_RestRotation;
            var yaw = 0f;
            if (m_Target != null)
            {
                var to = Vector3.ProjectOnPlane(m_Target.position - Body.position, Vector3.up);
                var fwd = Vector3.ProjectOnPlane(rest * Vector3.forward, Vector3.up);
                if (to.sqrMagnitude > 1e-6f && fwd.sqrMagnitude > 1e-6f)
                    yaw = Mathf.Clamp(Vector3.SignedAngle(fwd, to, Vector3.up) * m_BodyTurn, -m_MaxBodyTurn, m_MaxBodyTurn);
            }
            Body.rotation = Quaternion.Euler(0f, yaw * Smooth(m_Weight), 0f) * rest;
        }

        static float Smooth(float t) => t * t * (3f - 2f * t);

        void OnAnimatorIK(int layer)
        {
            if (m_Animator == null || !m_Animator.isHuman) return;
            var w = Smooth(m_Weight);
            var cam = Camera.main;
            if (m_Target != null && w > 0f)
            {
                var aim = m_Target.position + Vector3.up * m_AimLift;
                // Main du côté de la cible.
                var right = Vector3.Dot(aim - transform.position, transform.right) >= 0f;
                var goal = right ? AvatarIKGoal.RightHand : AvatarIKGoal.LeftHand;
                var shoulder = m_Animator.GetBoneTransform(right ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm);
                var hand = m_Animator.GetBoneTransform(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
                if (shoulder != null && hand != null)
                {
                    if (m_ArmLength < 0f)
                    {
                        var lower = m_Animator.GetBoneTransform(right ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm);
                        m_ArmLength = lower != null
                            ? Vector3.Distance(shoulder.position, lower.position) + Vector3.Distance(lower.position, hand.position)
                            : Vector3.Distance(shoulder.position, hand.position);
                    }
                    var dir = (aim - shoulder.position).normalized;
                    m_Animator.SetIKPositionWeight(goal, w * m_ArmWeight);
                    m_Animator.SetIKPosition(goal, shoulder.position + dir * m_ArmLength * m_Reach);
                    m_Animator.SetIKRotationWeight(goal, w * m_ArmWeight * 0.5f);
                    m_Animator.SetIKRotation(goal, Quaternion.LookRotation(dir, Vector3.up));
                }
                m_Animator.SetLookAtWeight(m_LookWeight * w, m_LookBody, m_LookHead);
                m_Animator.SetLookAtPosition(aim);
                return;
            }
            if (m_LookAtViewer && cam != null)
            {
                m_Animator.SetLookAtWeight(m_LookWeight, m_LookBody * 0.5f, m_LookHead);
                m_Animator.SetLookAtPosition(cam.transform.position);
            }
        }
    }
}
