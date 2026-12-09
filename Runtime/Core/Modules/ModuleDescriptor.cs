using System;
using UnityEngine;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>Famille d'un module, pour ranger le catalogue.</summary>
    public enum ModuleCategory { Platform, Space, Multiplayer, Interaction, Content, Media, Rendering, Tools }

    /// <summary>Paquet Unity requis par un module, avec sa version minimale.</summary>
    [Serializable]
    public struct PackageRequirement
    {
        public string Name;
        public string MinVersion;
    }

    /// <summary>Carte d'identité d'un module : ce que le catalogue et l'Inspector de la fiche en montrent.</summary>
    [CreateAssetMenu(menuName = "MRKit/Module Descriptor")]
    public sealed class ModuleDescriptor : ScriptableObject
    {
        [Tooltip("Id du module (spec 5.4), égal à ModuleConfig.ModuleId.")]
        [SerializeField] string m_Id;
        [SerializeField] string m_DisplayName;
        [SerializeField] ModuleCategory m_Category;
        [SerializeField] Texture2D m_Icon;
        [SerializeField, TextArea] string m_Description;
        [SerializeField] string[] m_Keywords = Array.Empty<string>();
        [SerializeField] string m_Version = "1.0.0";
        [Tooltip("Ids des modules qui doivent être activés avec celui-ci.")]
        [SerializeField] string[] m_RequiredModules = Array.Empty<string>();
        [SerializeField] PackageRequirement[] m_RequiredPackages = Array.Empty<PackageRequirement>();
        [SerializeField] string m_MinCoreVersion;
        [Tooltip("Chemin de la documentation du module, depuis la racine du projet.")]
        [SerializeField] string m_DocPath;
        [SerializeField] bool m_Obsolete;
        [Tooltip("Nom complet (namespace compris) de la classe ModuleConfig du module.")]
        [SerializeField] string m_ConfigType;
        [Header("Supports (docs/kit/multi-support.md)")]
        [Tooltip("Capacités sans lesquelles le module ne marche pas : un support qui ne les fournit pas rend l'XP injouable.")]
        [SerializeField] Capability m_Requires;
        [Tooltip("Capacités que le module sait remplacer (repli) : absentes, il tourne en mode dégradé.")]
        [SerializeField] Capability m_Degrades;
        [Tooltip("Ce que fait le repli, en une phrase (ex. « solo, sans réseau »).")]
        [SerializeField] string m_FallbackNote;

        public string Id => m_Id;
        public string DisplayName => m_DisplayName;
        public ModuleCategory Category => m_Category;
        public Texture2D Icon => m_Icon;
        public string Description => m_Description;
        public string[] Keywords => m_Keywords;
        public string Version => m_Version;
        public string[] RequiredModules => m_RequiredModules;
        public PackageRequirement[] RequiredPackages => m_RequiredPackages;
        public string MinCoreVersion => m_MinCoreVersion;
        public string DocPath => m_DocPath;
        public bool Obsolete => m_Obsolete;
        public string ConfigType => m_ConfigType;
        public Capability Requires => m_Requires;
        public Capability Degrades => m_Degrades;
        public string FallbackNote => m_FallbackNote;

        internal void SetSupportForTest(Capability requires, Capability degrades, string note = null)
        {
            m_Requires = requires;
            m_Degrades = degrades;
            m_FallbackNote = note;
        }

        internal void SetForTest(string id, string displayName, ModuleCategory category, string configType)
        {
            m_Id = id;
            m_DisplayName = displayName;
            m_Category = category;
            m_ConfigType = configType;
        }

        internal void SetRequirementsForTest(string[] modules, PackageRequirement[] packages, bool obsolete = false,
            string description = null, string[] keywords = null)
        {
            m_RequiredModules = modules ?? Array.Empty<string>();
            m_RequiredPackages = packages ?? Array.Empty<PackageRequirement>();
            m_Obsolete = obsolete;
            m_Description = description;
            m_Keywords = keywords ?? Array.Empty<string>();
        }
    }
}
