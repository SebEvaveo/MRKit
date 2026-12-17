using System;
using System.Collections;
using Evabox;
using UnityEngine;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Haut-parleur d'un guide du contenu avec Evabox : voix + synchro labiale par l'<see cref="EvaboxSpeaker"/> du
    /// personnage. Une réplique du contenu = le nom d'une piste (<see cref="EvaboxVisemeTrack"/>) de
    /// <see cref="m_Lines"/>, ou des <c>lines</c> du speaker si la liste est vide (nom de la piste sans « _Visemes »).
    /// </summary>
    [RequireComponent(typeof(EvaboxSpeaker))]
    public sealed class EvaboxContentSpeaker : MonoBehaviour, IContentSpeaker, IContentSpeakerClock
    {
        [Tooltip("Pistes du guide. Vide : celles de l'EvaboxSpeaker.")]
        [SerializeField] EvaboxVisemeTrack[] m_Lines = new EvaboxVisemeTrack[0];
        [Tooltip("Silence après chaque réplique avant de passer à la suite (s).")]
        [SerializeField, Range(0f, 3f)] float m_Pause = 0.6f;

        EvaboxSpeaker m_Speaker;
        Action m_Ended;
        int m_Token;

        EvaboxSpeaker Speaker
        {
            get
            {
                if (m_Speaker == null)
                {
                    m_Speaker = GetComponent<EvaboxSpeaker>();
                    m_Speaker.playOnStart = false;   // le scénario décide quand il parle
                    m_Speaker.Finished += OnFinished;
                }
                return m_Speaker;
            }
        }

        void Awake()
        {
            _ = Speaker;
            // Une voix ne doit jamais changer de hauteur : avec l'effet Doppler, un mouvement de tête ou un guide qui
            // apparaît à sa place accélère ou ralentit la réplique (GalloRomaine au casque, 2026-12-15).
            foreach (var source in GetComponentsInChildren<AudioSource>(true))
                source.dopplerLevel = 0f;
        }

        void OnDestroy()
        {
            if (m_Speaker != null) m_Speaker.Finished -= OnFinished;
        }

        public bool HasLine(string line) => Find(line) != null;

        public bool IsSpeaking => m_Speaker != null && m_Speaker.IsSpeaking;
        public float LineTime => IsSpeaking && m_Speaker.Audio != null ? m_Speaker.Audio.time : 0f;
        public float LineLength => IsSpeaking && m_Speaker.Audio != null && m_Speaker.Audio.clip != null ? m_Speaker.Audio.clip.length : 0f;

        public void Play(string line, float offset, Action ended)
        {
            var track = Find(line);
            Stop();
            if (track == null || track.clip == null)
            {
                ended?.Invoke();
                return;
            }
            if (offset >= track.clip.length)   // arrivé après la fin : rien à dire
            {
                ended?.Invoke();
                return;
            }
            m_Ended = ended;
            Speaker.Say(track);
            if (offset > 0f) Speaker.Audio.time = offset;
        }

        public void Stop()
        {
            m_Token++;
            m_Ended = null;
            if (m_Speaker != null && m_Speaker.IsSpeaking) m_Speaker.Stop();
        }

        void OnFinished(EvaboxSpeaker _)
        {
            var ended = m_Ended;
            m_Ended = null;
            if (ended == null) return;   // arrêt voulu
            if (m_Pause <= 0f || !isActiveAndEnabled) ended();
            else StartCoroutine(After(m_Pause, ++m_Token, ended));
        }

        IEnumerator After(float seconds, int token, Action ended)
        {
            yield return new WaitForSeconds(seconds);
            if (token == m_Token) ended();
        }

        // Piste de la langue courante d'abord (<réplique>_<code>, ex. GR_S01_ARC_01_en), sinon celle de la réplique.
        EvaboxVisemeTrack Find(string line)
        {
            if (string.IsNullOrEmpty(line)) return null;
            var lang = Evaveo.MRKit.Core.Modules.TextSources.Language;
            if (!string.IsNullOrEmpty(lang) && FindExact(line + "_" + lang) is { } localized) return localized;
            return FindExact(line);
        }

        EvaboxVisemeTrack FindExact(string line)
        {
            var list = m_Lines != null && m_Lines.Length > 0 ? m_Lines : Speaker.lines;
            foreach (var t in list)
                if (t != null && (t.name == line || t.name == line + "_Visemes")) return t;
            return null;
        }
    }
}
