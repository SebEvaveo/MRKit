using Evaveo.MRKit.Table;
using UnityEngine;

namespace Evaveo.MRKit.Showcase
{
    /// <summary>
    /// Balayage holographique déclenché (2026-11-24) : au lieu de tourner en boucle, le plan de scan
    /// (<c>PF_HoloScan_01</c>, shader <c>GodMode/Egypte/HoloScan</c> en mode « Déclenché ») passe une fois de bas en
    /// haut à chaque action : démarrage, début d'un changement de vue de la carte (zoom, déplacement, pincer), et ce que
    /// d'autres demandent par <see cref="Play"/> (ouverture d'une fiche, filtre, étape de visite). Le balayage montre
    /// que la maquette « se met à jour ».
    /// </summary>
    public sealed class ScanSweep : MonoBehaviour
    {
        [SerializeField, Tooltip("Global shader : instant de départ du balayage (horloge _Time.y).")]
        string m_StartProperty = "_ScanSweepStart";
        int k_Start => Shader.PropertyToID(m_StartProperty);

        [SerializeField, Tooltip("Zoom de la carte : un balayage au début de chaque changement de vue. Vide = ignoré " +
                                 "(réglage de Giza_Cinematic : vide, le balayage gênait la vue pendant le zoom et le déplacement).")]
        BoardZoomPan m_Zoom;

        [SerializeField, Tooltip("Une vue immobile depuis au moins ce temps (s) : le prochain mouvement est une nouvelle action.")]
        float m_Idle = 0.35f;

        [SerializeField, Tooltip("Deux balayages ne partent pas à moins de ce temps (s) d'intervalle.")]
        float m_MinInterval = 0.6f;

        [SerializeField] bool m_PlayOnStart = true;

        double m_LastZoom, m_LastX, m_LastZ;
        float m_LastMove = -10f, m_LastPlay = -10f;

        void Awake() => Shader.SetGlobalFloat(k_Start, -1000f);

        void Start()
        {
            if (m_PlayOnStart) Play();
        }

        /// <summary>Lance un balayage (sauf si un autre vient de partir).</summary>
        public void Play()
        {
            float now = Time.timeSinceLevelLoad;   // même horloge que _Time.y des shaders
            if (now - m_LastPlay < m_MinInterval) return;
            m_LastPlay = now;
            Shader.SetGlobalFloat(k_Start, now);
        }

        void LateUpdate()
        {
            if (m_Zoom == null || m_Zoom.Model == null) return;
            var m = m_Zoom.Model;
            bool moved = m.Zoom != m_LastZoom || m.FocusX != m_LastX || m.FocusZ != m_LastZ;
            if (!moved) return;
            float now = Time.timeSinceLevelLoad;
            if (now - m_LastMove > m_Idle) Play();
            m_LastMove = now;
            m_LastZoom = m.Zoom; m_LastX = m.FocusX; m_LastZ = m.FocusZ;
        }

        void OnDisable() => Shader.SetGlobalFloat(k_Start, -1000f);
    }
}
