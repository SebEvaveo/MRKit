using System.Collections;
using UnityEngine;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Montre une liste d'objets de la maquette au rythme réglé ici, sans code d'XP : à brancher sur l'<c>Entered</c>
    /// d'une valeur de <see cref="StateTarget"/> (<see cref="Play"/>, <see cref="ShowAll"/>, <see cref="HideAll"/>).
    /// <list type="bullet">
    /// <item><b>Cumulatif</b> : tout est caché, puis chaque objet apparaît à son tour et reste (ex. les planètes qui
    /// s'installent une à une).</item>
    /// <item><b>Un à la fois</b> : chaque objet est montré <see cref="m_Interval"/> secondes puis caché, au suivant ;
    /// tout est caché à la fin (ex. une lueur qui passe d'une planète à l'autre).</item>
    /// </list>
    /// </summary>
    public sealed class RevealSequence : MonoBehaviour
    {
        public enum Mode { Cumulative, OneAtATime }

        [SerializeField] Mode m_Mode = Mode.Cumulative;
        [Tooltip("Objets dans l'ordre d'apparition.")]
        [SerializeField] GameObject[] m_Objects = new GameObject[0];
        [Tooltip("Attente avant le premier objet (secondes).")]
        [Min(0f)] [SerializeField] float m_StartDelay = 0.5f;
        [Tooltip("Écart entre deux objets (secondes) ; en « un à la fois », durée de chacun.")]
        [Min(0.05f)] [SerializeField] float m_Interval = 0.8f;

        Coroutine m_Running;

        /// <summary>Joue la séquence depuis le début.</summary>
        public void Play()
        {
            Stop();
            SetAll(false);
            if (isActiveAndEnabled) m_Running = StartCoroutine(Run());
            else if (m_Mode == Mode.Cumulative) SetAll(true);
        }

        /// <summary>Arrête la séquence et montre tout (état final du mode cumulatif).</summary>
        public void ShowAll()
        {
            Stop();
            SetAll(true);
        }

        /// <summary>Arrête la séquence et cache tout.</summary>
        public void HideAll()
        {
            Stop();
            SetAll(false);
        }

        void Stop()
        {
            if (m_Running != null) StopCoroutine(m_Running);
            m_Running = null;
        }

        IEnumerator Run()
        {
            if (m_StartDelay > 0f) yield return new WaitForSeconds(m_StartDelay);
            for (var i = 0; i < m_Objects.Length; i++)
            {
                if (m_Mode == Mode.OneAtATime && i > 0) Set(m_Objects[i - 1], false);
                Set(m_Objects[i], true);
                yield return new WaitForSeconds(m_Interval);
            }
            if (m_Mode == Mode.OneAtATime && m_Objects.Length > 0) Set(m_Objects[m_Objects.Length - 1], false);
            m_Running = null;
        }

        void SetAll(bool active)
        {
            foreach (var go in m_Objects) Set(go, active);
        }

        static void Set(GameObject go, bool active)
        {
            if (go != null && go.activeSelf != active) go.SetActive(active);
        }

        void OnDisable() => m_Running = null;
    }
}
