using UnityEngine;

namespace Evaveo.MRKit.Behaviour
{
    /// <summary>
    /// Figurant qui marche (Kit, 2026-12-08) : il choisit un point — au hasard dans un rayon autour de sa place, ou le
    /// suivant d'un trajet <see cref="m_Path"/> parcouru en aller-retour —, se tourne, y marche, attend, recommence.
    /// Pas de navigation : rien n'évite les bâtiments, le rayon ou le trajet doivent rester dans un espace libre.
    /// <para>
    /// <b>Avec un Animator</b> (personnage rigué, controller à booléen <see cref="m_WalkParameter"/>, ex. <c>AC_Figurant</c>) :
    /// le booléen est levé pendant la marche et l'avance suit le mouvement des pieds du clip (déplacement racine lu dans
    /// <c>OnAnimatorMove</c>, seule sa longueur sert : la direction reste celle du trajet) — pas de glisse ni de sur-place.
    /// <b>Sans Animator</b> (modèle rigide) : rebond et roulis procéduraux (<see cref="FigurantGait"/>), respiration à l'arrêt.
    /// </para>
    /// <para>
    /// Tout est dans l'espace local du parent : le figurant suit le plateau, et vitesse et rayon sont en hauteurs de
    /// figurant (mesurée sur ses renderers au démarrage), donc indépendants de l'échelle. Un figurant qui bouge ne doit
    /// pas être cuit (pas de Contribute GI / Batching Static).
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("MRKit/Figurant (sans squelette)")]
    public sealed class FigurantWalker : MonoBehaviour
    {
        [SerializeField, Tooltip("Rayon de flânerie autour de la place de départ, en hauteurs de figurant.")]
        float m_Radius = 3f;

        [SerializeField, Tooltip("Vitesse de marche, en hauteurs par seconde (≈ 0,8 = 1,4 m/s pour 1,7 m).")]
        float m_Speed = 0.6f;

        [SerializeField, Tooltip("Attente entre deux trajets (s), min et max.")]
        Vector2 m_Pause = new(1.5f, 5f);

        [SerializeField, Tooltip("Vitesse de rotation (degrés par seconde).")]
        float m_TurnSpeed = 220f;

        [SerializeField, Tooltip("Décalage de cap du modèle (degrés) si sa face n'est pas vers +Z.")]
        float m_ForwardYaw;

        [SerializeField, Tooltip("Rebond (part de la hauteur), roulis et inclinaison (degrés).")]
        float m_Bob = 0.025f, m_Sway = 4f, m_Lean = 3f;

        [SerializeField, Tooltip("Longueur d'un pas, en part de la hauteur.")]
        float m_Stride = 0.4f;

        [SerializeField, Tooltip("Graine (0 = tirée de la position).")]
        int m_Seed;

        [SerializeField, Tooltip("Trajet, en décalages depuis la place de départ (espace du parent), parcouru en aller-retour. Vide = flânerie au hasard dans le rayon.")]
        Vector3[] m_Path = System.Array.Empty<Vector3>();

        [SerializeField, Tooltip("Booléen de marche du controller (personnage rigué).")]
        string m_WalkParameter = "Walk";

        Vector3 m_Home, m_Position, m_Target;
        float m_Yaw, m_Height = 1f, m_StepPhase, m_Walk, m_Wait, m_Time;
        bool m_Moving, m_Stepping;
        int m_Leg, m_Dir = 1;
        System.Random m_Random;
        Animator m_Animator;
        int m_WalkHash;

        public Vector3[] Path { get => m_Path; set => m_Path = value ?? System.Array.Empty<Vector3>(); }

        void Start()
        {
            m_Home = m_Position = transform.localPosition;
            m_Yaw = transform.localEulerAngles.y;
            m_Height = MeasureHeight();
            var seed = m_Seed != 0 ? m_Seed : Mathf.RoundToInt(m_Home.x * 7919f + m_Home.z * 104729f);
            m_Random = new System.Random(seed);
            m_Time = (float)m_Random.NextDouble() * 10f;
            m_Wait = Range(0f, m_Pause.y);                       // tout le monde ne part pas en même temps
            m_Animator = GetComponent<Animator>();
            if (m_Animator != null && m_Animator.runtimeAnimatorController == null) m_Animator = null;
            m_WalkHash = Animator.StringToHash(m_WalkParameter);
        }

        float MeasureHeight()
        {
            var bounds = new Bounds();
            var any = false;
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (!any) { bounds = r.bounds; any = true; }
                else bounds.Encapsulate(r.bounds);
            }
            var parentScale = transform.parent != null ? transform.parent.lossyScale.y : 1f;
            return any && parentScale > 0f && bounds.size.y > 0f ? bounds.size.y / parentScale : 1f;
        }

        float Range(float a, float b) => a + (float)m_Random.NextDouble() * (b - a);

        void Update()
        {
            var dt = Time.deltaTime;
            m_Time += dt;
            var gait = new FigurantGait
            {
                Stride = m_Stride, Bob = m_Bob, Sway = m_Sway, Lean = m_Lean,
                Breath = FigurantGait.Default.Breath, BreathPeriod = FigurantGait.Default.BreathPeriod,
            };

            var speed = 0f;
            m_Stepping = false;
            if (!m_Moving)
            {
                m_Wait -= dt;
                if (m_Wait <= 0f) PickTarget();
            }
            else
            {
                var to = m_Target - m_Position;
                to.y = 0f;
                var distance = to.magnitude;
                if (distance < 0.05f * m_Height)
                {
                    m_Moving = false;
                    m_Wait = Range(m_Pause.x, m_Pause.y);
                }
                else
                {
                    var wanted = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                    m_Yaw = Mathf.MoveTowardsAngle(m_Yaw, wanted, m_TurnSpeed * dt);
                    var facing = Mathf.Abs(Mathf.DeltaAngle(m_Yaw, wanted)) < 35f;
                    if (facing)
                    {
                        speed = m_Speed;
                        m_Stepping = true;
                        if (m_Animator == null)
                        {
                            var forward = Quaternion.Euler(0f, m_Yaw, 0f) * Vector3.forward;
                            m_Position += forward * Mathf.Min(distance, speed * m_Height * dt);
                        }
                    }
                }
            }

            if (m_Animator != null)
            {
                m_Animator.SetBool(m_WalkHash, m_Stepping);
                transform.localPosition = m_Position;
                transform.localRotation = Quaternion.Euler(0f, m_Yaw + m_ForwardYaw, 0f);
                return;
            }

            // Mélange marche / arrêt, et la phase de pas avance avec la vitesse réelle.
            m_Walk = Mathf.MoveTowards(m_Walk, speed > 0f ? 1f : 0f, dt * 4f);
            m_StepPhase += gait.StepRate(m_Speed) * m_Walk * dt;
            if (m_Walk <= 0f) m_StepPhase = 0f;

            var (lift, roll, pitch) = gait.Pose(m_StepPhase, m_Walk, m_Time);
            transform.localPosition = m_Position + Vector3.up * (lift * m_Height);
            transform.localRotation = Quaternion.Euler(0f, m_Yaw + m_ForwardYaw, 0f) * Quaternion.Euler(pitch, 0f, roll);
        }

        /// <summary>Avance du personnage rigué : la longueur du pas du clip, dans la direction du trajet.</summary>
        void OnAnimatorMove()
        {
            if (m_Animator == null || !m_Moving) return;
            var delta = m_Animator.deltaPosition;
            delta.y = 0f;
            var parent = transform.parent;
            var step = delta.magnitude / (parent != null ? Mathf.Max(1e-6f, parent.lossyScale.x) : 1f);
            var to = m_Target - m_Position;
            to.y = 0f;
            if (step <= 0f || to.sqrMagnitude <= 0f) return;
            var forward = Quaternion.Euler(0f, m_Yaw, 0f) * Vector3.forward;
            m_Position += forward * Mathf.Min(step, to.magnitude);
            transform.localPosition = m_Position;
        }

        void PickTarget()
        {
            if (m_Path != null && m_Path.Length > 0)
            {
                // aller-retour : 0 = la place de départ, 1..n = les points du trajet
                var next = m_Leg + m_Dir;
                if (next > m_Path.Length || next < 0) { m_Dir = -m_Dir; next = m_Leg + m_Dir; }
                m_Leg = next;
                m_Target = m_Leg == 0 ? m_Home : m_Home + m_Path[m_Leg - 1];
                m_Moving = true;
                return;
            }
            var angle = Range(0f, 2f * Mathf.PI);
            var r = m_Radius * m_Height * Mathf.Sqrt((float)m_Random.NextDouble());
            m_Target = m_Home + new Vector3(Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r);
            m_Moving = true;
        }

#if UNITY_EDITOR
        void OnDrawGizmosSelected()
        {
            var parent = transform.parent;
            var home = Application.isPlaying ? m_Home : transform.localPosition;
            var height = Application.isPlaying ? m_Height : MeasureHeight();
            Gizmos.matrix = parent != null ? parent.localToWorldMatrix : Matrix4x4.identity;
            Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.8f);
            if (m_Path != null && m_Path.Length > 0)
            {
                var a = home;
                foreach (var p in m_Path) { Gizmos.DrawLine(a, home + p); a = home + p; }
                return;
            }
            const int n = 32;
            for (var i = 0; i < n; i++)
            {
                float a0 = i * 2f * Mathf.PI / n, a1 = (i + 1) * 2f * Mathf.PI / n, r = m_Radius * height;
                Gizmos.DrawLine(home + new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * r,
                    home + new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * r);
            }
        }
#endif
    }
}
