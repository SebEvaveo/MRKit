using System;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>Réglages du module « Studio » : packaging de l'APK et budgets Quest (dans Core jusqu'au plan 5).</summary>
    [UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "GodMode.Kit.Core.Modules", sourceAssembly: "GodMode.Kit.Core")]
    [Serializable]
    public sealed class BuildConfig : ModuleConfig
    {
        public const string Id = "Studio";
        static readonly Regex s_VersionPattern = new(@"^\d+(\.\d+){0,3}$");

        [Header("Packaging")]
        [SerializeField] string m_ProductName;
        [SerializeField] string m_PackageId;
        [SerializeField] Texture2D m_Icon;
        [Tooltip("Version affichée (bundleVersion), ex. 1.2.0.")]
        [SerializeField] string m_AppVersion = "0.1.0";
        [Tooltip("Code de version Android : doit augmenter à chaque APK installé par-dessus un autre.")]
        [SerializeField] int m_VersionCode = 1;
        [Tooltip("Chaque build réussi incrémente le code et le dernier nombre de la version.")]
        [SerializeField] bool m_AutoIncrement = true;

        [Header("Budgets Quest (onglet Optimisation : orange au-delà de 80 %, rouge au-delà)")]
        [Tooltip("Renderers actifs du plateau (≈ draw calls).")]
        [SerializeField, Min(1)] int m_BudgetRenderers = 700;
        [Tooltip("Triangles du plateau (LOD 0).")]
        [SerializeField, Min(1)] int m_BudgetTriangles = 1000000;
        [Tooltip("Mémoire des textures du plateau sur Android, en Mo (estimée).")]
        [SerializeField, Min(1)] int m_BudgetTextureMB = 256;
        [Tooltip("Images par seconde visées sur le casque.")]
        [SerializeField, Min(1)] int m_TargetFps = 72;

        public override string ModuleId => Id;
        public override int CurrentVersion => 1;

        public string ProductName => m_ProductName;
        public string PackageId => m_PackageId;
        public Texture2D Icon => m_Icon;
        public string AppVersion => m_AppVersion;
        public int VersionCode => m_VersionCode;
        public bool AutoIncrement => m_AutoIncrement;
        public int BudgetRenderers => m_BudgetRenderers;
        public int BudgetTriangles => m_BudgetTriangles;
        public int BudgetTextureMB => m_BudgetTextureMB;
        public int TargetFps => m_TargetFps;

        public override IMRModule CreateModule() => new PassiveModule(Id);

        /// <summary>Pose la version (outil d'édition : build, gestionnaire).</summary>
        public void SetVersion(string version, int code)
        {
            m_AppVersion = version;
            m_VersionCode = code;
        }

        /// <summary>Version suivante : dernier nombre + 1 (« 1.2.9 » → « 1.2.10 »).</summary>
        public static string NextVersion(string version)
        {
            if (string.IsNullOrEmpty(version) || !s_VersionPattern.IsMatch(version)) return version;
            var parts = version.Split('.');
            parts[^1] = (int.Parse(parts[^1]) + 1).ToString();
            return string.Join(".", parts);
        }

        public override string Validate()
        {
            if (string.IsNullOrEmpty(m_AppVersion) || !s_VersionPattern.IsMatch(m_AppVersion))
                return "Version: digits separated by dots, e.g. 1.0.0.";
            if (m_VersionCode < 1)
                return "VersionCode: must be 1 or more.";
            return null;
        }
    }
}
