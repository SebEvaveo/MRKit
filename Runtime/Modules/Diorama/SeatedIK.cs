using UnityEngine;

namespace Evaveo.MRKit.Diorama
{
    /// <summary>
    /// personnage assis à un poste (clip Mixamo SitTyping) : en Play, après l'Animator, pose les pieds à plat au
    /// sol et les poignets sur le clavier (ou un point du plan de travail) par une IK à deux os. Le clip est fait pour un
    /// mannequin aux jambes et aux bras plus longs que Kevin : sans ça les pieds flottent et les mains n'atteignent pas le
    /// clavier. Le bassin ne bouge pas (il reste sur l'assise). Rien n'est modifié hors Play (pas d'override de scène).
    /// Cotes en mètres à l'échelle 1 du personnage : elles suivent son échelle (maquette agrandie ×1,7).
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class SeatedIK : MonoBehaviour
    {
        [Header("Pieds")]
        [Tooltip("Hauteur du sol dans le repère du parent du personnage.")] public float floorY;
        [Tooltip("Hauteur de la cheville au-dessus du sol (m, échelle 1).")] public float ankleHeight = 0.09f;

        [Header("Mains")]
        [Tooltip("Clavier (ou plan de travail) visé. Vide = mains laissées au clip.")] public Renderer keyboard;
        [Tooltip("Demi-écart des poignets le long du clavier (m, échelle 1).")] public float handSpread = 0.16f;
        [Tooltip("Poignets au-dessus du dessus du clavier (m, échelle 1).")] public float wristLift = 0.04f;
        [Tooltip("Recul des poignets vers le personnage depuis le centre du clavier (m, échelle 1) : les doigts dépassent du poignet.")]
        public float handBack = 0.07f;
        [Tooltip("Mains posées à plat sur le clavier (doigts vers l'avant, paume vers le bas) au lieu de l'orientation du clip.")]
        public bool flatHands = true;
        [Tooltip("Inclinaison des doigts vers le bas (0 = horizontaux, 1 = verticaux).")] [Range(0f, 1f)] public float fingerTilt = 0.15f;

        Animator anim;
        readonly Transform[] leg = new Transform[6], arm = new Transform[6], hand = new Transform[6];
        bool found;

        void Awake() { anim = GetComponent<Animator>(); }

        void LateUpdate()
        {
            if (!Application.isPlaying || !anim || !anim.isHuman) return;
            if (!found) Find();
            float k = transform.lossyScale.y;
            var up = transform.up;
            // pieds : la cheville descend au sol à sa verticale, le genou plie vers l'avant, le pied garde son orientation
            float floor = (transform.parent ? transform.parent.TransformPoint(0f, floorY, 0f) : new Vector3(0f, floorY, 0f)).y + ankleHeight * k;
            for (int i = 0; i < 6; i += 3)
            {
                var foot = leg[i + 2]; if (!foot) continue;
                var rot = foot.rotation;
                var target = foot.position; target.y = floor;
                Solve(leg, i, target, transform.forward + up * 0.2f);
                foot.rotation = rot;
            }
            if (!keyboard) return;
            // mains : centre du dessus du clavier, écartées le long de l'axe gauche-droite du personnage
            var b = keyboard.bounds;
            var side = Vector3.ProjectOnPlane(transform.right, up).normalized;
            var fwd = Vector3.ProjectOnPlane(transform.forward, up).normalized;
            var c = new Vector3(b.center.x, b.max.y, b.center.z) + up * (wristLift * k) - fwd * (handBack * k);
            Solve(arm, 0, c - side * (handSpread * k), -up - side * 0.6f);
            Solve(arm, 3, c + side * (handSpread * k), -up + side * 0.6f);
            if (!flatHands) return;
            // mains à plat : doigts vers l'avant (un peu vers le bas), paume vers le clavier (index côté intérieur)
            var finger = Vector3.Slerp(fwd, -up, fingerTilt).normalized;
            Flatten(arm[2], hand[0], hand[1], hand[2], finger, side);    // main gauche : index à sa droite
            Flatten(arm[5], hand[3], hand[4], hand[5], finger, -side);   // main droite : index à sa gauche
        }

        /// Tourne la main (poignet = hand) pour que majeur → finger et auriculaire → index → inward.
        static void Flatten(Transform hand, Transform index, Transform middle, Transform little, Vector3 finger, Vector3 inward)
        {
            if (!hand || !index || !middle || !little) return;
            hand.rotation = Quaternion.FromToRotation(middle.position - hand.position, finger) * hand.rotation;
            var across = Vector3.ProjectOnPlane(index.position - little.position, finger);
            var want = Vector3.ProjectOnPlane(inward, finger);
            if (across.sqrMagnitude < 1e-12f || want.sqrMagnitude < 1e-12f) return;
            hand.rotation = Quaternion.FromToRotation(across, want) * hand.rotation;
        }

        void Find()
        {
            found = true;
            var l = new[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
                            HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot };
            var a = new[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
                            HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand };
            var f = new[] { HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftLittleProximal,
                            HumanBodyBones.RightIndexProximal, HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightLittleProximal };
            for (int i = 0; i < 6; i++) { leg[i] = anim.GetBoneTransform(l[i]); arm[i] = anim.GetBoneTransform(a[i]); hand[i] = anim.GetBoneTransform(f[i]); }
        }

        /// IK à deux os : bout de chaîne (b[i + 2]) sur target, articulation du milieu du côté de bend.
        static void Solve(Transform[] b, int i, Vector3 target, Vector3 bend)
        {
            Transform upper = b[i], lower = b[i + 1], end = b[i + 2];
            if (!upper || !lower || !end) return;
            Vector3 a = upper.position, m = lower.position, e = end.position;
            float l1 = (m - a).magnitude, l2 = (e - m).magnitude;
            if (l1 < 1e-6f || l2 < 1e-6f) return;
            var to = target - a;
            float d = Mathf.Clamp(to.magnitude, Mathf.Abs(l1 - l2) + 1e-6f, (l1 + l2) * 0.999f);
            var dir = to.normalized;
            var pole = Vector3.ProjectOnPlane(bend, dir).normalized;
            float cos = Mathf.Clamp((l1 * l1 + d * d - l2 * l2) / (2f * l1 * d), -1f, 1f);
            var joint = a + dir * (l1 * cos) + pole * (l1 * Mathf.Sqrt(1f - cos * cos));
            upper.rotation = Quaternion.FromToRotation(m - a, joint - a) * upper.rotation;
            m = lower.position; e = end.position;
            lower.rotation = Quaternion.FromToRotation(e - m, a + dir * d - m) * lower.rotation;
        }
    }
}
