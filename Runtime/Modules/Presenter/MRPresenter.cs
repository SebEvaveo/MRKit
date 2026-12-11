using System;
using System.Collections;
using Evabox;
using UnityEngine;

namespace Evaveo.MRKit.Presenter
{
    /// <summary>
    /// Personnage présentateur (racine du prefab) : va d'un point à l'autre autour de la table, se tourne vers
    /// l'utilisateur quand il lui parle, dit ses répliques Evabox (audio + visèmes) et revient face à la table.
    /// Le prefab porte : modèle humanoïde + Animator (paramètres facultatifs <c>Walk</c> / <c>Talk</c>, ex.
    /// <c>AC_Figurant</c>), <see cref="EvaboxFace"/> sur le visage, <see cref="EvaboxSpeaker"/> (+ AudioSource) et,
    /// sans clip de parole, <see cref="PresenterGestures"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("MRKit/Personnage/Présentateur")]
    public sealed class MRPresenter : MonoBehaviour
    {
        [SerializeField, Tooltip("Vitesse de marche (m/s, à l'échelle 1).")]
        float m_WalkSpeed = 0.9f;
        [SerializeField, Tooltip("Vitesse de rotation (degrés/s).")]
        float m_TurnSpeed = 240f;
        [SerializeField, Tooltip("Se tourne vers l'utilisateur (caméra) pendant qu'il parle ; décoché : reste face à la table.")]
        bool m_FaceUserWhileTalking = true;
        [SerializeField, Range(0f, 1f), Tooltip("Part du corps tournée vers l'utilisateur (1 = de face, 0.5 = trois quarts vers la table).")]
        float m_FaceUserAmount = 0.75f;
        [SerializeField, Tooltip("Son 3D (spatialisé à la bouche) ; décoché : voix plate, toujours audible.")]
        bool m_SpatialVoice = true;
        [SerializeField, Tooltip("Paramètres booléens de l'Animator (laisser vide si absents).")]
        string m_WalkParam = "Walk", m_TalkParam = "Talk";

        EvaboxSpeaker m_Speaker;
        EvaboxFace m_Face;
        Animator m_Animator;
        float m_RestYaw;
        bool m_Walking;

        public event Action<PresenterBeat> BeatStarted, BeatFinished;

        public EvaboxSpeaker Speaker => m_Speaker;
        public bool IsSpeaking => m_Speaker != null && m_Speaker.IsSpeaking;
        public bool IsWalking => m_Walking;

        /// <summary>Caméra de l'utilisateur ; null = <c>Camera.main</c>.</summary>
        public Transform User { get; set; }

        void Awake()
        {
            m_Speaker = GetComponentInChildren<EvaboxSpeaker>(true);
            m_Face = GetComponentInChildren<EvaboxFace>(true);
            m_Animator = GetComponentInChildren<Animator>();
            if (m_Speaker != null)
            {
                m_Speaker.playOnStart = false;
                if (m_Speaker.Audio != null) m_Speaker.Audio.spatialBlend = m_SpatialVoice ? 1f : 0f;
            }
            m_RestYaw = transform.eulerAngles.y;
        }

        /// <summary>Pose sans marcher (apparition).</summary>
        public void Snap(Vector3 position, float yaw)
        {
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            m_RestYaw = yaw;
        }

        /// <summary>Marche jusqu'à <paramref name="position"/> (monde), puis se tourne vers <paramref name="yaw"/>.</summary>
        public IEnumerator WalkTo(Vector3 position, float yaw)
        {
            m_RestYaw = yaw;
            var flat = position - transform.position;
            flat.y = 0f;
            float scale = Mathf.Max(0.01f, transform.lossyScale.y);
            if (flat.magnitude > 0.05f * scale)
            {
                m_Walking = true;
                SetParam(m_WalkParam, true);
                float heading = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
                while (true)
                {
                    var to = position - transform.position;
                    to.y = 0f;
                    float step = m_WalkSpeed * scale * Time.deltaTime;
                    TurnTowards(heading);
                    if (to.magnitude <= step) break;
                    transform.position += to.normalized * step;
                    yield return null;
                }
                transform.position = new Vector3(position.x, position.y, position.z);
                m_Walking = false;
                SetParam(m_WalkParam, false);
            }
            else transform.position = position;
            while (Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y, yaw)) > 1f)
            {
                TurnTowards(yaw);
                yield return null;
            }
        }

        /// <summary>Dit la réplique (piste Evabox) et attend la fin.</summary>
        public IEnumerator Say(EvaboxVisemeTrack line, float smile = 0.3f)
        {
            if (m_Speaker == null || line == null || line.clip == null) yield break;
            if (m_Face != null) m_Face.SetExpression(smile, 0f, 0f);
            SetParam(m_TalkParam, true);
            yield return m_Speaker.SayAndWait(line);
            SetParam(m_TalkParam, false);
            if (m_Face != null) m_Face.SetExpression(0.2f, 0f, 0f);
        }

        /// <summary>Une étape complète : aller au point, parler, silence. Le point est déjà résolu en monde.</summary>
        public IEnumerator Play(PresenterBeat beat, Vector3 position, float yaw, string language)
        {
            BeatStarted?.Invoke(beat);
            yield return WalkTo(position, yaw);
            yield return Say(beat.LineFor(language), beat.smile);
            if (beat.pauseAfter > 0f) yield return new WaitForSeconds(beat.pauseAfter);
            BeatFinished?.Invoke(beat);
        }

        public void Stop()
        {
            StopAllCoroutines();
            if (m_Speaker != null) m_Speaker.Stop();
            m_Walking = false;
            SetParam(m_WalkParam, false);
            SetParam(m_TalkParam, false);
        }

        void Update()
        {
            if (m_Walking) return;
            float goal = m_RestYaw;
            if (m_FaceUserWhileTalking && IsSpeaking)
            {
                var user = User != null ? User : Camera.main != null ? Camera.main.transform : null;
                if (user != null)
                {
                    var d = user.position - transform.position;
                    if (new Vector2(d.x, d.z).sqrMagnitude > 1e-4f)
                    {
                        float toUser = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                        goal = m_RestYaw + Mathf.DeltaAngle(m_RestYaw, toUser) * m_FaceUserAmount;
                    }
                }
            }
            TurnTowards(goal);
        }

        void TurnTowards(float yaw)
        {
            float y = Mathf.MoveTowardsAngle(transform.eulerAngles.y, yaw, m_TurnSpeed * Time.deltaTime);
            transform.rotation = Quaternion.Euler(0f, y, 0f);
        }

        void SetParam(string name, bool value)
        {
            if (m_Animator == null || string.IsNullOrEmpty(name) || m_Animator.runtimeAnimatorController == null) return;
            foreach (var p in m_Animator.parameters)
                if (p.name == name && p.type == AnimatorControllerParameterType.Bool) { m_Animator.SetBool(name, value); return; }
        }
    }
}
