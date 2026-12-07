using UnityEngine;

namespace Evaveo.MRKit.Diorama
{
    /// <summary>
    /// personnage animé de la maquette (Kevin), piloté par l'Animator AC_EXP_Character (ou une de ses surcharges
    /// AOC_EXP_*, une par profil : idle, marche et action propres) : blend Idle → Walk sur le paramètre Speed (0 → 1),
    /// décalage de cycle par Offset, action ponctuelle (Interact, PickUp…) par le déclencheur Action.
    ///  - sans trajet : il reste à son poste, en idle, avec une action de temps en temps si actionInterval est renseigné ;
    ///  - avec un trajet (≥ 2 points, repère local du parent, mètres à l'échelle 1) : aller-retour (ou boucle) avec une
    ///    pause à chaque point. Il pivote sur place vers le point suivant, démarre, et freine en arrivant ; actionAtStops
    ///    joue l'action à chaque arrêt (prendre, poser).
    /// carried (un carton) n'est visible qu'en marche : posé à l'arrêt, repris au départ.
    /// Le déplacement se fait en repère local : l'échelle de la maquette (0,00472) s'applique d'elle-même.
    /// La vitesse de marche est celle du clip (posée par le constructeur), pour que les pieds ne glissent pas ;
    /// speedMultiplier accélère l'animation et le déplacement ensemble.
    /// Déterministe (pauses et actions tirées d'une graine) et réglé sur Time.deltaTime : le tournage à cadence fixe reste juste.
    /// Ne bouge qu'en Play ; en Editor, le constructeur fige une pose d'idle.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class DioramaCharacter : MonoBehaviour
    {
        [Tooltip("Points du trajet, repère local du parent (m, échelle 1). Vide = personnage à son poste.")]
        public Vector3[] path;
        [Tooltip("Boucle fermée (dernier point → premier). Sinon aller-retour.")] public bool loop;
        [Tooltip("Vitesse de marche (m/s, échelle 1), celle du clip de marche.")] public float walkSpeed = 1.3f;
        [Tooltip("Pause à chaque point (s), tirée entre x et y.")] public Vector2 pause = new Vector2(2f, 5f);
        [Tooltip("Pause avant le premier départ (s), pour désynchroniser les marcheurs.")] public float startDelay;
        [Tooltip("Vitesse de rotation sur place (°/s).")] public float turnSpeed = 200f;
        [Tooltip("Décalage dans le cycle d'animation (0 → 1).")] [Range(0f, 1f)] public float cycleOffset;
        [Tooltip("Multiplie la vitesse de l'animation et du déplacement.")] public float speedMultiplier = 1f;
        [Tooltip("À son poste : intervalle entre deux actions (s), tiré entre x et y. (0, 0) = jamais.")]
        public Vector2 actionInterval;
        [Tooltip("Marcheur : joue l'action à chaque arrêt.")] public bool actionAtStops;
        [Tooltip("Durée du clip d'action (s) : un arrêt avec action dure au moins ça.")] public float actionLength;
        [Tooltip("Objet porté, visible seulement en marche.")] public GameObject carried;
        [Tooltip("Graine des pauses et des actions.")] public int seed;

        const float Ease = 0.35f;   // durée du démarrage et du freinage (s)
        static readonly int SpeedId = Animator.StringToHash("Speed"), OffsetId = Animator.StringToHash("Offset"),
                            ActionId = Animator.StringToHash("Action");

        Animator anim;
        System.Random rnd;
        int target = 1, dir = 1;
        float wait, blend, nextAction;

        bool Walks => path != null && path.Length >= 2;
        bool Acts => actionInterval.y > 0f;

        void Start()
        {
            anim = GetComponent<Animator>();
            anim.applyRootMotion = false;
            anim.speed = speedMultiplier;
            anim.SetFloat(OffsetId, cycleOffset);
            anim.SetFloat(SpeedId, 0f);
            rnd = new System.Random(seed);
            if (carried) carried.SetActive(false);
            if (Acts) nextAction = Draw(actionInterval);
            if (!Walks) return;
            transform.localPosition = path[0];
            wait = startDelay;
        }

        float Draw(Vector2 range) => Mathf.Lerp(range.x, range.y, (float)rnd.NextDouble());

        void Update()
        {
            float dt = Time.deltaTime;
            if (!Walks)
            {
                if (Acts && (nextAction -= dt) <= 0f)
                {
                    anim.SetTrigger(ActionId);
                    nextAction = actionLength / speedMultiplier + Draw(actionInterval);
                }
                return;
            }
            if (wait > 0f) { wait -= dt; return; }

            float v = walkSpeed * speedMultiplier;
            var pos = transform.localPosition;
            var to = path[target];
            var d = to - pos; d.y = 0f;
            float dist = d.magnitude;

            bool aligned = true;
            if (dist > 1e-3f)
            {
                var want = Quaternion.Euler(0f, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 0f);
                transform.localRotation = Quaternion.RotateTowards(transform.localRotation, want, turnSpeed * dt);
                aligned = Quaternion.Angle(transform.localRotation, want) < 25f;
            }
            // freinage : la distance parcourue pendant une décélération linéaire de Ease secondes
            float goal = aligned && dist > v * Ease * 0.5f ? 1f : 0f;
            blend = Mathf.MoveTowards(blend, goal, dt / Ease);
            transform.localPosition = Vector3.MoveTowards(pos, to, v * blend * dt);
            anim.SetFloat(SpeedId, blend);
            if (carried) carried.SetActive(blend > 0.3f);

            if (blend == 0f && dist < v * Ease)
            {
                transform.localPosition = to;
                wait = Draw(pause);
                if (actionAtStops)
                {
                    anim.SetTrigger(ActionId);
                    wait = Mathf.Max(wait, actionLength / speedMultiplier + 0.3f);
                }
                Next();
            }
        }

        void Next()
        {
            if (loop) { target = (target + 1) % path.Length; return; }
            if (target + dir < 0 || target + dir >= path.Length) dir = -dir;
            target += dir;
        }
    }
}
