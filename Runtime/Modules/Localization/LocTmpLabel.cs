using TMPro;
using UnityEngine;

namespace Evaveo.MRKit.Localization
{
    /// <summary>
    /// Étiquette TextMeshPro posée dans la scène (nom d'un objet de la maquette…) : affiche le texte de
    /// <see cref="m_Key"/> de la table <see cref="m_Table"/> dans la langue courante, par <see cref="LocTmp"/> (arabe lié
    /// et de droite à gauche, police de la langue), et suit un changement de langue. Réglé dans l'Inspector, sans code d'XP.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LocTmpLabel : MonoBehaviour
    {
        [Tooltip("Table de textes (ex. l'Id de l'XP).")]
        [SerializeField] string m_Table;
        [Tooltip("Clé du texte dans la table.")]
        [SerializeField] string m_Key;
        [Tooltip("Texte TMP affiché (vide : celui de cet objet ou d'un enfant).")]
        [SerializeField] TMP_Text m_Label;

        bool m_Pending;

        public string Table { get => m_Table; set { m_Table = value; Refresh(); } }
        public string Key { get => m_Key; set { m_Key = value; Refresh(); } }

        void OnEnable()
        {
            if (m_Label == null) m_Label = GetComponentInChildren<TMP_Text>(true);
            KitLoc.Changed += Refresh;
            Refresh();
        }

        void OnDisable() => KitLoc.Changed -= Refresh;

        // Table pas encore chargée : le texte est repris dès qu'elle l'est (une seule vérification par image).
        void Update()
        {
            if (m_Pending) Refresh();
        }

        /// <summary>Réaffiche le texte de la clé dans la langue courante.</summary>
        public void Refresh()
        {
            if (m_Label == null || string.IsNullOrEmpty(m_Table) || string.IsNullOrEmpty(m_Key))
            {
                m_Pending = false;
                return;
            }
            m_Pending = !KitLoc.IsReady(m_Table);
            if (m_Pending) return;
            LocTmp.Set(m_Label, m_Table, m_Key);
        }
    }
}
