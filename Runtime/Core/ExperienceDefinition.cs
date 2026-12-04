using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Core
{
    /// <summary>Fiche d'une XP : identité, thème, plateau, scène, panneau admin, et ses modules avec leurs réglages (rôles : module Net, version et paquet : module Studio…).</summary>
    [CreateAssetMenu(menuName = "MRKit/XP Definition")]
    public sealed class ExperienceDefinition : ScriptableObject
    {
        static readonly Regex s_IdPattern = new("^[A-Za-z][A-Za-z0-9]*$");

        [Header("Identité")]
        [SerializeField] string m_Id;
        [SerializeField] string m_DisplayName;
        [Tooltip("Quelques phrases sur l'expérience, montrées par la bibliothèque de l'APK unique.")]
        [SerializeField, TextArea(2, 6)] string m_Description;
        [Tooltip("Vignette de l'expérience (bibliothèque de l'APK unique), idéalement 16:9.")]
        [SerializeField] Texture2D m_Thumbnail;

        [Header("Thème")]
        [SerializeField] Color m_Primary = Color.white;
        [SerializeField] Color m_Accent = Color.white;
        [SerializeField] Color m_Background = Color.black;
        [SerializeField] ThemeStyleSheet m_Theme;

        [Header("Contenu")]
        [SerializeField] GameObject m_Board;
#if UNITY_EDITOR
        [SerializeField] UnityEditor.SceneAsset m_Scene;
#endif
        // Runtime-safe copy of the scene path, filled in OnValidate (SceneAsset is editor-only).
        [SerializeField] string m_ScenePath;
        [SerializeField] VisualTreeAsset m_AdminPanel;

        [Header("Modules")]
        [Tooltip("Modules activés pour cette XP, avec leurs réglages.")]
        [SerializeReference] List<ModuleConfig> m_Modules = new();
        [Tooltip("Sorties autorisées par étape de démarrage, la première proposée en premier.")]
        [SerializeField] List<ExitRule> m_ExitRules = new();
        // 0 = ancienne fiche (champs à plat), 1 = fiche par modules.
        [SerializeField, HideInInspector] int m_SheetVersion;

        public string Id => m_Id;
        public string DisplayName => m_DisplayName;
        public string Description => m_Description;
        public Texture2D Thumbnail => m_Thumbnail;
        public Color Primary => m_Primary;
        public Color Accent => m_Accent;
        public Color Background => m_Background;
        public ThemeStyleSheet Theme => m_Theme;
        public GameObject Board => m_Board;
#if UNITY_EDITOR
        public UnityEditor.SceneAsset Scene => m_Scene;
#endif
        public string ScenePath => m_ScenePath;
        public VisualTreeAsset AdminPanel => m_AdminPanel;


        /// <summary>Modules de la fiche (activés ou non), dans l'ordre.</summary>
        public IReadOnlyList<ModuleConfig> Modules => m_Modules;
        public IReadOnlyList<ExitRule> ExitRules => m_ExitRules;
        /// <summary>0 = ancienne fiche (champs à plat), 1 = fiche par modules.</summary>
        public int SheetVersion => m_SheetVersion;

        /// <summary>Première config activée de type <typeparamref name="T"/>, sinon null.</summary>
        public T GetModule<T>() where T : ModuleConfig
        {
            foreach (var m in m_Modules)
                if (m is T t && t.Enabled) return t;
            return null;
        }

        /// <summary>Met à niveau les configs enregistrées par une version plus ancienne ; rend leur nombre.</summary>
        public int UpgradeModules()
        {
            var n = 0;
            foreach (var m in m_Modules)
                if (m != null && m.UpgradeToCurrent()) n++;
            return n;
        }

        internal void ReplaceModules(IEnumerable<ModuleConfig> modules, IEnumerable<ExitRule> rules, int sheetVersion)
        {
            m_Modules = new List<ModuleConfig>(modules ?? Enumerable.Empty<ModuleConfig>());
            m_ExitRules = new List<ExitRule>(rules ?? Enumerable.Empty<ExitRule>());
            m_SheetVersion = sheetVersion;
        }


        public bool Validate(out string error)
        {
            if (string.IsNullOrEmpty(m_Id) || !s_IdPattern.IsMatch(m_Id))
            {
                error = "Id: required, letters and digits only, starting with a letter.";
                return false;
            }
            // L'APK unique n'est qu'un lanceur : pas de plateau.
            if (m_Board == null && GetModule<BuildConfig>()?.Delivery != XpDelivery.Host)
            {
                error = "Board: a board prefab is required.";
                return false;
            }
            var seen = new HashSet<string>();
            foreach (var m in m_Modules)
            {
                if (m == null) continue;
                if (!seen.Add(m.ModuleId))
                {
                    error = $"Modules: {m.ModuleId} appears twice.";
                    return false;
                }
            }
            foreach (var m in m_Modules)
            {
                if (m == null || !m.Enabled) continue;
                var moduleError = m.Validate();
                if (!string.IsNullOrEmpty(moduleError))
                {
                    error = $"{m.ModuleId}: {moduleError}";
                    return false;
                }
            }
            error = null;
            return true;
        }

#if UNITY_EDITOR
        void OnValidate() => m_ScenePath = m_Scene != null ? UnityEditor.AssetDatabase.GetAssetPath(m_Scene) : null;
#endif

        internal void SetForTest(string id, GameObject board)
        {
            m_Id = id;
            m_Board = board;
        }
    }

    /// <summary>Compression of the board's lightmaps on Android; the values are Unity's <c>TextureImporterFormat</c>.</summary>
    public enum XpLightmapCompression
    {
        Astc4x4 = 48,
        Astc6x6 = 50,
        Astc8x8 = 51,
    }
}
