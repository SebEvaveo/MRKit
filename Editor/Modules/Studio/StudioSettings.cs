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

        public string XpRoot => string.IsNullOrEmpty(m_XpRoot) ? "Assets/XPs" : m_XpRoot;
    }
}
