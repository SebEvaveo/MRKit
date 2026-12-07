using System;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Metadata;
using UnityEngine.TextCore.Text;

namespace Evaveo.MRKit.Localization
{
    /// <summary>
    /// What the Kit needs to know about a language, carried by its Unity locale (Metadata of the Locale asset): name in
    /// itself, direction, fonts. The project's languages are its locales: adding one = adding a locale (onglet Langues,
    /// <c>XpLang.AddLanguage</c>), nothing to write in code. Empty fields fall back on the culture (name, direction) or on
    /// the panel's / TextMeshPro's default font.
    /// </summary>
    [Serializable]
    [Metadata(AllowedTypes = MetadataType.Locale, AllowMultiple = false, MenuItem = "MR Kit/Langue (Kit)")]
    public sealed class KitLanguage : IMetadata
    {
        [Tooltip("Nom de la langue dans elle-même (sélecteur de langue). Vide = nom de la culture.")]
        [SerializeField] string m_NativeName = "";

        [Tooltip("S'écrit de droite à gauche (arabe, hébreu…).")]
        [SerializeField] bool m_RightToLeft;

        [Tooltip("Police des panneaux UI Toolkit dans cette langue. Vide = police du thème.")]
        [SerializeField] FontAsset m_UiFont;

        [Tooltip("Police TextMeshPro (touches 3D, textes de la scène) dans cette langue. Vide = police du texte.")]
        [SerializeField] TMP_FontAsset m_TmpFont;

        public string NativeName { get => m_NativeName; set => m_NativeName = value; }
        public bool RightToLeft { get => m_RightToLeft; set => m_RightToLeft = value; }
        public FontAsset UiFont => m_UiFont;
        public TMP_FontAsset TmpFont => m_TmpFont;
    }

    /// <summary>A font override for one language, on an XP's sheet.</summary>
    [Serializable]
    public struct LanguageFont
    {
        [Tooltip("Code de la langue (ex. ar).")]
        public string Code;
        [Tooltip("Police des panneaux UI Toolkit. Vide = celle de la langue (projet).")]
        public FontAsset UiFont;
        [Tooltip("Police TextMeshPro. Vide = celle de la langue (projet).")]
        public TMP_FontAsset TmpFont;
    }
}
