using UnityEngine;

namespace Evaveo.MRKit.Behaviour
{
    /// <summary>
    /// Figurant animé (Kit, 2026-12-08) : choisit l'état de l'Animator d'un personnage rigué (paramètres booléens du
    /// controller, ex. <c>Walk</c>, <c>Talk</c> d'<c>AC_Figurant</c>) et désynchronise les figurants entre eux — instant de
    /// départ dans le cycle et vitesse légèrement différents —, sinon toute une foule respire au même rythme.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Animator))]
    [AddComponentMenu("MRKit/Figurant animé")]
    public sealed class FigurantAnimator : MonoBehaviour
    {
        [SerializeField, Tooltip("Paramètres booléens du controller mis à vrai au démarrage (ex. Walk, Talk). Vide = état par défaut.")]
        string[] m_On = System.Array.Empty<string>();

        [SerializeField, Tooltip("Écart de vitesse d'un figurant à l'autre (± part).")]
        [Range(0f, 0.3f)] float m_SpeedSpread = 0.1f;

        [SerializeField, Tooltip("Graine (0 = tirée de la position).")]
        int m_Seed;

        void Start()
        {
            var animator = GetComponent<Animator>();
            if (animator.runtimeAnimatorController == null) return;
            var p = transform.position;
            var random = new System.Random(m_Seed != 0 ? m_Seed : Mathf.RoundToInt(p.x * 7919f + p.z * 104729f + p.y * 31f));
            foreach (var name in m_On)
                if (!string.IsNullOrEmpty(name)) animator.SetBool(name, true);
            animator.speed = 1f + ((float)random.NextDouble() * 2f - 1f) * m_SpeedSpread;
            animator.Update(0f);                                             // passe dans l'état demandé tout de suite
            var state = animator.GetNextAnimatorStateInfo(0).fullPathHash;
            if (state == 0) state = animator.GetCurrentAnimatorStateInfo(0).fullPathHash;
            animator.Play(state, 0, (float)random.NextDouble());             // départ au hasard dans le cycle
        }
    }
}
