using System;
using UnityEngine;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>
    /// Réglages d'un module sur la fiche d'une XP (<c>[SerializeReference]</c>). Versionnés : une config enregistrée
    /// par une version plus ancienne du module est mise à niveau par <see cref="Upgrade"/> ; une config plus récente
    /// que le module n'est jamais rétrogradée.
    /// </summary>
    [Serializable]
    public abstract class ModuleConfig
    {
        [SerializeField, HideInInspector] int m_ConfigVersion;
        [Tooltip("Décoché : le module reste sur la fiche avec ses réglages, mais n'est pas installé.")]
        [SerializeField] bool m_Enabled = true;

        protected ModuleConfig() => m_ConfigVersion = CurrentVersion;

        /// <summary>Id du module (spec 5.4), égal à <c>IMRModule.Id</c> et au descripteur.</summary>
        public abstract string ModuleId { get; }

        /// <summary>Version des réglages enregistrés.</summary>
        public int Version => m_ConfigVersion;

        /// <summary>Version des réglages que ce code sait lire.</summary>
        public abstract int CurrentVersion { get; }

        public bool Enabled
        {
            get => m_Enabled;
            set => m_Enabled = value;
        }

        /// <summary>Met à niveau des réglages enregistrés en <paramref name="fromVersion"/>.</summary>
        public virtual void Upgrade(int fromVersion) { }

        public abstract IMRModule CreateModule();

        /// <summary>Message d'erreur si les réglages sont inutilisables, sinon null.</summary>
        public virtual string Validate() => null;

        /// <summary>Upgrade si plus ancienne ; vrai si la version a changé.</summary>
        internal bool UpgradeToCurrent()
        {
            if (m_ConfigVersion >= CurrentVersion) return false;
            Upgrade(m_ConfigVersion);
            m_ConfigVersion = CurrentVersion;
            return true;
        }

        internal void SetVersionForTest(int version) => m_ConfigVersion = version;
    }
}
