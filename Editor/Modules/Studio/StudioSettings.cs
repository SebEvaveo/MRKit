using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.Editor
{
    /// <summary>Réglages du Studio pour ce projet (<c>ProjectSettings/MRKitStudio.asset</c>).</summary>
    [FilePath("ProjectSettings/MRKitStudio.asset", FilePathAttribute.Location.ProjectFolder)]
    public sealed class StudioSettings : ScriptableSingleton<StudioSettings>
    {
        [Tooltip("Dossier des XP du projet (une XP = un sous-dossier avec sa fiche).")]
        [SerializeField] string m_XpRoot = "Assets/XPs";

        [Tooltip("Dossier des langues du projet : réglages Unity Localization et une locale par langue (module Localization).")]
        [SerializeField] string m_LanguagesRoot = "Assets/Localization";

        public string XpRoot => string.IsNullOrEmpty(m_XpRoot) ? "Assets/XPs" : m_XpRoot;
        public string LanguagesRoot => string.IsNullOrEmpty(m_LanguagesRoot) ? "Assets/Localization" : m_LanguagesRoot;
    }
}
