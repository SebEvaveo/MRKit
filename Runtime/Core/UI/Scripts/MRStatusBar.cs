using System.Linq;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Barre d'état du casque : affiche un <see cref="StatusModel"/> (étape en cours, erreur, sorties cliquables) dans
    /// un <see cref="MRButtonPanel"/> du Kit. Posée devant l'utilisateur quand le niveau ou les sorties changent,
    /// jamais attachée au regard. Prefab : <c>PF_MRStatusBar</c> (variante de <c>PF_MRButtonPanel</c>).
    /// </summary>
    public sealed class MRStatusBar : MonoBehaviour
    {
        [SerializeField, Tooltip("Panneau du Kit qui porte le texte et les touches de sortie.")]
        MRButtonPanel m_Panel;

        [SerializeField, Tooltip("Objet montré / caché avec la barre. Vide = ce GameObject.")]
        GameObject m_Root;

        [SerializeField, Tooltip("Reposer la barre devant l'utilisateur quand le niveau ou les sorties changent.")]
        bool m_RecentreOnChange = true;

        StatusModel m_Model;
        string m_LastSignature;

        bool m_Muted;

        GameObject Root => m_Root != null ? m_Root : gameObject;

        /// <summary>
        /// Hidden while another panel shows the same thing (the welcome panel of <c>XpBootstrap</c> carries the step
        /// and its exits during start-up); shown again with the current message when unmuted.
        /// </summary>
        public bool Muted
        {
            get => m_Muted;
            set
            {
                if (m_Muted == value) return;
                m_Muted = value;
                m_LastSignature = null;
                Render();
            }
        }

        public void Attach(StatusModel model)
        {
            if (m_Model != null) m_Model.Changed -= Render;
            m_Model = model;
            if (m_Model != null) m_Model.Changed += Render;
            Render();
        }

        void OnEnable() => TextSources.Changed += Render;

        void OnDisable() => TextSources.Changed -= Render;

        void Start()
        {
            // Posée dans la scène, la barre reste cachée tant que le démarrage ne lui a rien donné à afficher.
            if (m_Model == null) Root.SetActive(false);
        }

        void OnDestroy()
        {
            if (m_Model != null) m_Model.Changed -= Render;
        }

        void Render()
        {
            if (this == null) return;
            // Rien à dire (ni texte ni sortie, ex. téléphone : son guide porte le message) = pas de pastille vide.
            if (m_Muted || m_Model == null || !m_Model.Visible || m_Panel == null
                || (string.IsNullOrEmpty(m_Model.Text) && m_Model.Exits.Count == 0))
            {
                Root.SetActive(false);
                m_LastSignature = null;
                return;
            }

            Root.SetActive(true);
            m_Panel.ClearContent();
            m_Panel.SetStatus(m_Model.Text);
            foreach (var exit in m_Model.Exits)
            {
                var id = exit.Id;
                m_Panel.AddButton(exit.Label, () => m_Model?.Choose(id), hot: true);
            }
            m_Panel.Refresh();

            var signature = m_Model.Level + "|" + string.Join(",", m_Model.Exits.Select(e => e.Id));
            if (m_RecentreOnChange && signature != m_LastSignature)
                m_Panel.Recentre();
            m_LastSignature = signature;
        }
    }
}
