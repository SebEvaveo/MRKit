using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour
{
    /// <summary>
    /// Banc d'essai des animations d'un personnage (Kit, 2026-12-17) : joue l'une après l'autre les animations d'une
    /// liste, dans l'Editor comme en Play, avec une tête de lecture de 0 à 1, précédente / suivante, lecture et boucle
    /// (inspecteur <c>AnimationPreviewEditor</c>). Hors Play, la pose est échantillonnée directement (SampleAnimation) ; en Play,
    /// le controller du personnage est gardé sous un <see cref="AnimatorOverrideController"/> dont tous les clips sont
    /// remplacés par l'animation courante, figée à la tête de lecture : la passe IK tourne toujours (pointage d'un guide).
    /// Outil de test pour une scène de travail, pas pour une XP : les figurants y gardent leur <c>FigurantAnimator</c> éteint.
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(Animator))]
    [AddComponentMenu("MRKit/Behaviour/Aperçu des animations")]
    public sealed class AnimationPreview : MonoBehaviour
    {
        [Tooltip("Nom affiché au-dessus du personnage dans la vue Scène (vide = nom de l'objet).")]
        [SerializeField] string m_Label;
        [Tooltip("Animations à parcourir (bouton « Recharger » de l'inspecteur : bibliothèque du Kit + dossier du personnage).")]
        [SerializeField] List<AnimationClip> m_Clips = new();
        [SerializeField] int m_Index;
        [Tooltip("Tête de lecture, de 0 (début) à 1 (fin) de l'animation courante.")]
        [Range(0f, 1f)] [SerializeField] float m_Time;
        [SerializeField] bool m_Playing = true;
        [Tooltip("Rejoue l'animation courante en boucle ; sinon passe à la suivante à la fin.")]
        [SerializeField] bool m_Loop = true;
        [SerializeField, Min(0f)] float m_Speed = 1f;

        static readonly List<AnimationPreview> s_All = new();

        Animator m_Animator;
        RuntimeAnimatorController m_SavedController;
        AnimatorOverrideController m_Override;
        AnimationClip m_Overridden;
        float m_SavedSpeed = 1f;
        readonly List<KeyValuePair<AnimationClip, AnimationClip>> m_Pairs = new();

        /// <summary>Aperçus actifs (l'Editor les fait avancer hors Play).</summary>
        public static IReadOnlyList<AnimationPreview> All => s_All;

        public string Label => string.IsNullOrEmpty(m_Label) ? name : m_Label;
        public IReadOnlyList<AnimationClip> Clips => m_Clips;
        public int Index => m_Index;
        public AnimationClip Current => m_Clips.Count > 0 ? m_Clips[Mathf.Clamp(m_Index, 0, m_Clips.Count - 1)] : null;

        public float NormalizedTime
        {
            get => m_Time;
            set { m_Time = Mathf.Clamp01(value); Evaluate(); }
        }

        public bool Playing { get => m_Playing; set => m_Playing = value; }
        public bool Loop { get => m_Loop; set => m_Loop = value; }
        public float Speed { get => m_Speed; set => m_Speed = Mathf.Max(0f, value); }

        public void SetClips(IEnumerable<AnimationClip> clips)
        {
            var keep = Current;
            m_Clips.Clear();
            foreach (var c in clips) if (c != null && !m_Clips.Contains(c)) m_Clips.Add(c);
            m_Index = keep != null && m_Clips.Contains(keep) ? m_Clips.IndexOf(keep) : 0;
            Evaluate();
        }

        public void Select(int index)
        {
            if (m_Clips.Count == 0) return;
            m_Index = ((index % m_Clips.Count) + m_Clips.Count) % m_Clips.Count;
            m_Time = 0f;
            Evaluate();
        }

        /// <summary>Choisit l'animation de ce nom si la liste l'a (aligner plusieurs personnages).</summary>
        public bool Select(string clipName)
        {
            for (var i = 0; i < m_Clips.Count; i++)
                if (m_Clips[i] != null && m_Clips[i].name == clipName) { Select(i); return true; }
            return false;
        }

        public void Next() => Select(m_Index + 1);
        public void Previous() => Select(m_Index - 1);

        void OnEnable()
        {
            if (!s_All.Contains(this)) s_All.Add(this);
            m_Animator = GetComponent<Animator>();
            if (Application.isPlaying && m_Animator.runtimeAnimatorController != null)
            {
                // controller gardé (IK) : ses clips sont remplacés par l'animation courante le temps de l'aperçu
                m_SavedController = m_Animator.runtimeAnimatorController;
                m_SavedSpeed = m_Animator.speed;
                m_Override = new AnimatorOverrideController(m_SavedController) { name = "AnimationPreview" };
                m_Overridden = null;
                m_Animator.runtimeAnimatorController = m_Override;
                m_Animator.speed = 0f;   // le temps est donné par la tête de lecture
            }
            Evaluate();
        }

        void OnDisable()
        {
            s_All.Remove(this);
            if (m_Animator == null) return;
            if (m_SavedController != null)
            {
                m_Animator.runtimeAnimatorController = m_SavedController;
                m_Animator.speed = m_SavedSpeed;
                m_SavedController = null;
            }
            if (m_Override != null) { Destroy(m_Override); m_Override = null; }
            // pose d'origine dans l'Editor (pas quand l'objet se désactive ou que la scène se ferme)
            if (!Application.isPlaying && gameObject.activeInHierarchy) { m_Animator.Rebind(); m_Animator.Update(0f); }
        }

        void OnValidate()
        {
            // pas de graphe créé ici (OnValidate tourne aussi au chargement) : la pose suit au prochain Tick
            if (m_Clips.Count > 0) m_Index = Mathf.Clamp(m_Index, 0, m_Clips.Count - 1);
        }

        void Update()
        {
            if (Application.isPlaying) Tick(Time.deltaTime);
        }

        /// <summary>Avance la lecture de <paramref name="deltaTime"/> secondes puis pose le personnage.</summary>
        public void Tick(float deltaTime)
        {
            var clip = Current;
            if (m_Playing && clip != null && clip.length > 0f && deltaTime > 0f)
            {
                m_Time += deltaTime * m_Speed / clip.length;
                if (m_Time >= 1f)
                {
                    if (m_Loop) m_Time %= 1f;
                    else { Next(); return; }
                }
            }
            Evaluate();
        }

        /// <summary>
        /// Pose le personnage à la tête de lecture (<see cref="AnimationClip.SampleAnimation"/> : marche aussi hors Play,
        /// où un graphe de Playables évalué à la main ne pose rien). La racine reste à sa place : on marche sur place.
        /// </summary>
        public void Evaluate()
        {
            var clip = Current;
            if (clip == null || m_Animator == null || !isActiveAndEnabled || !gameObject.activeInHierarchy) return;
            if (m_Override != null)
            {
                if (m_Overridden != clip)
                {
                    m_Override.GetOverrides(m_Pairs);
                    for (var i = 0; i < m_Pairs.Count; i++) m_Pairs[i] = new KeyValuePair<AnimationClip, AnimationClip>(m_Pairs[i].Key, clip);
                    m_Override.ApplyOverrides(m_Pairs);
                    m_Overridden = clip;
                }
                // l'état courant (quel qu'il soit, tous jouent ce clip) posé à la tête de lecture
                m_Animator.Play(m_Animator.GetCurrentAnimatorStateInfo(0).fullPathHash, 0, m_Time);
                return;
            }
            var t = transform;
            var pos = t.localPosition;
            var rot = t.localRotation;
            clip.SampleAnimation(gameObject, m_Time * clip.length);
            t.localPosition = pos;
            t.localRotation = rot;
        }

#if UNITY_EDITOR
        void OnDrawGizmos()
        {
            var clip = Current;
            var text = Label + "\n" + (clip != null ? $"{m_Index + 1}/{m_Clips.Count}  {clip.name}" : "aucune animation");
            UnityEditor.Handles.Label(transform.position + Vector3.up * 2.1f * transform.lossyScale.y, text);
        }
#endif
    }
}
