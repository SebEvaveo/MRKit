using System.Collections.Generic;
using Evabox;
using UnityEngine;

namespace Evaveo.MRKit.Presenter
{
    /// <summary>
    /// Corps vivant sans clip d'animation : respiration, balancement, hochements et gestes des bras qui montent quand le
    /// personnage parle (<see cref="EvaboxFace.Talking"/>). Repris de GauloisParle (Temp_Perso, 2026-12). Personnage
    /// humanoïde ; désactiver quand l'Animator joue un vrai clip de parole.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Animator))]
    [AddComponentMenu("MRKit/Personnage/Gestes procéduraux")]
    public sealed class PresenterGestures : MonoBehaviour
    {
        [SerializeField, Range(0f, 2f), Tooltip("Ampleur des gestes et du balancement.")]
        float m_Amount = 1f;
        [SerializeField, Tooltip("Bras descendus depuis la pose en A du rig (degrés). 0 si le rig est en pose de repos.")]
        float m_ArmsDown = 22f;
        [SerializeField, Tooltip("Visage qui dit quand il parle ; vide : cherché sur le personnage.")]
        EvaboxFace m_Face;

        Animator m_Animator;
        Transform m_Hips, m_Spine, m_Chest, m_Neck, m_Head, m_LArm, m_RArm, m_LFore, m_RFore, m_LHand, m_RHand;
        readonly Dictionary<Transform, Quaternion> m_Rest = new Dictionary<Transform, Quaternion>();
        Vector3 m_HipsRest;
        float m_Seed;

        public float Amount { get => m_Amount; set => m_Amount = value; }

        void Awake()
        {
            m_Animator = GetComponent<Animator>();
            if (m_Face == null) m_Face = GetComponentInChildren<EvaboxFace>();
            m_Seed = Random.Range(0f, 100f);
            m_Hips = Bone(HumanBodyBones.Hips); m_Spine = Bone(HumanBodyBones.Spine); m_Chest = Bone(HumanBodyBones.Chest);
            m_Neck = Bone(HumanBodyBones.Neck); m_Head = Bone(HumanBodyBones.Head);
            m_LArm = Bone(HumanBodyBones.LeftUpperArm); m_RArm = Bone(HumanBodyBones.RightUpperArm);
            m_LFore = Bone(HumanBodyBones.LeftLowerArm); m_RFore = Bone(HumanBodyBones.RightLowerArm);
            m_LHand = Bone(HumanBodyBones.LeftHand); m_RHand = Bone(HumanBodyBones.RightHand);
            if (m_Hips != null) m_HipsRest = m_Hips.localPosition;
        }

        Transform Bone(HumanBodyBones b)
        {
            var t = m_Animator.isHuman ? m_Animator.GetBoneTransform(b) : null;
            if (t != null) m_Rest[t] = t.localRotation;
            return t;
        }

        void Rot(Transform b, Vector3 axis, float deg)
        {
            if (b != null) b.rotation = Quaternion.AngleAxis(deg, transform.TransformDirection(axis)) * b.rotation;
        }

        void LateUpdate()
        {
            if (m_Rest.Count == 0) return;
            // Sans clip, on repart de la pose de repos ; avec un clip, il a déjà posé les os cette image.
            if (m_Animator.runtimeAnimatorController == null)
                foreach (var kv in m_Rest) kv.Key.localRotation = kv.Value;

            float talk = m_Face != null ? m_Face.Talking : 0f;
            float t = Time.time + m_Seed, g = m_Amount;
            float n1 = Mathf.PerlinNoise(t * 0.35f, 0.3f) - 0.5f, n2 = Mathf.PerlinNoise(1.7f, t * 0.45f) - 0.5f, n3 = Mathf.PerlinNoise(t * 0.8f, 7.7f) - 0.5f;

            if (m_Hips != null && m_Hips.parent != null)
                m_Hips.localPosition = m_HipsRest + m_Hips.parent.InverseTransformVector(transform.TransformVector(new Vector3(n1 * 0.012f, Mathf.Sin(t * 1.6f) * 0.003f, 0f))) * g;
            Rot(m_Hips, Vector3.up, n1 * 10f * g);
            Rot(m_Spine, Vector3.forward, n2 * 5f * g);
            Rot(m_Spine, Vector3.right, Mathf.Sin(t * 1.6f) * 1.2f + talk * 3f * g);
            Rot(m_Chest, Vector3.up, n2 * 8f * g);

            Rot(m_Neck, Vector3.up, n3 * 14f * g);
            Rot(m_Head, Vector3.right, (Mathf.Sin(t * 3.1f) * 4f * talk + n1 * 6f) * g);
            Rot(m_Head, Vector3.forward, n2 * 7f * g);

            float gl = Mathf.Clamp01(Mathf.PerlinNoise(t * 0.7f, 11f) * 1.6f - 0.3f) * talk;
            float gr = Mathf.Clamp01(Mathf.PerlinNoise(5f, t * 0.6f) * 1.6f - 0.3f) * talk;
            Rot(m_LArm, Vector3.forward, -m_ArmsDown + gl * 14f * g);
            Rot(m_RArm, Vector3.forward, m_ArmsDown - gr * 14f * g);
            Rot(m_LArm, Vector3.right, (6f + gl * 28f + Mathf.Sin(t * 2.3f) * 3f) * g);
            Rot(m_RArm, Vector3.right, (6f + gr * 28f + Mathf.Sin(t * 2.0f + 1f) * 3f) * g);
            Rot(m_LFore, Vector3.right, (12f + gl * 62f + Mathf.Sin(t * 4.1f) * 6f * gl) * g);
            Rot(m_RFore, Vector3.right, (12f + gr * 62f + Mathf.Sin(t * 3.7f + 2f) * 6f * gr) * g);
            Rot(m_LFore, Vector3.up, gl * 25f * g);
            Rot(m_RFore, Vector3.up, -gr * 25f * g);
            Rot(m_LHand, Vector3.forward, gl * Mathf.Sin(t * 4.1f) * 12f * g);
            Rot(m_RHand, Vector3.forward, gr * Mathf.Sin(t * 3.7f) * 12f * g);
        }
    }
}
