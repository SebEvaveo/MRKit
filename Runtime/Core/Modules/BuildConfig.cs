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

        [Header("Casque")]
        [Tooltip("Casque visé par l'APK : un APK par casque (chacun son chargeur OpenXR). Le build coche les features OpenXR " +
                 "Android de ce casque le temps du build, puis remet les réglages. PICO : paquet com.unity.xr.openxr.picoxr et module Platform.Pico.")]
        [SerializeField] XrHeadset m_Headset = XrHeadset.Quest;

        [Header("Livraison")]
        [Tooltip("Standalone : un APK propre à l'XP. Données : scène et assets publiés pour l'APK unique (XpBuild.PublishData), son code compilé dans l'APK unique. APK unique : cette fiche est le lanceur qui télécharge les XP en données.")]
        [SerializeField] XpDelivery m_Delivery = XpDelivery.Standalone;
        [Tooltip("APK unique : adresse où sont publiées les données des XP (dossier qui contient Android/xps.json), ex. http://serveur:8090/xpdata.")]
        [SerializeField] string m_DataUrl;
        [Tooltip("Données : numéro de la dernière publication réussie (incrémenté par XpBuild.PublishData).")]
        [SerializeField] int m_DataVersion;
        [Tooltip("Supports visés : casque (Android), PC (Windows), web (WebGL). Le Doctor signale les modules injouables sur un " +
                 "support coché ; la publication en données produit une version par support (docs/kit/multi-support.md).")]
        [SerializeField] XpPlatform m_Platforms = XpPlatform.Headset;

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
        /// <summary>v2 (2026-12-09) : supports visés (<see cref="Platforms"/>).</summary>
        public override int CurrentVersion => 2;

        // v1 → v2 : une fiche d'avant les supports ne visait que le casque.
        public override void Upgrade(int fromVersion)
        {
            if (fromVersion < 2 && m_Platforms == XpPlatform.None) m_Platforms = XpPlatform.Headset;
        }

        public string ProductName => m_ProductName;
        public string PackageId => m_PackageId;
        public Texture2D Icon => m_Icon;
        public string AppVersion => m_AppVersion;
        public int VersionCode => m_VersionCode;
        public bool AutoIncrement => m_AutoIncrement;
        public XrHeadset Headset => m_Headset;
        public XpDelivery Delivery => m_Delivery;
        public string DataUrl => m_DataUrl;
        public int DataVersion => m_DataVersion;
        public XpPlatform Platforms => m_Platforms;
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

        /// <summary>Pose le casque visé (outil d'édition).</summary>
        public void SetHeadset(XrHeadset headset) => m_Headset = headset;

        /// <summary>Pose le mode de livraison (outil d'édition).</summary>
        public void SetDelivery(XpDelivery delivery, string dataUrl = null)
        {
            m_Delivery = delivery;
            if (dataUrl != null) m_DataUrl = dataUrl;
        }

        /// <summary>Pose les supports visés (outil d'édition).</summary>
        public void SetPlatforms(XpPlatform platforms) => m_Platforms = platforms & XpPlatform.All;

        /// <summary>Pose le numéro de publication des données (outil d'édition : publication).</summary>
        public void SetDataVersion(int version) => m_DataVersion = version;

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
            if ((m_Platforms & XpPlatform.All) == XpPlatform.None)
                return "Platforms: at least one target (headset, desktop or web).";
            if (m_Delivery == XpDelivery.Host && string.IsNullOrWhiteSpace(m_DataUrl))
                return "DataUrl: required for the single APK (where the XP data is published).";
            return null;
        }
    }

    /// <summary>Casque visé par un APK (un chargeur OpenXR par APK : un APK par casque).</summary>
    public enum XrHeadset
    {
        /// <summary>Meta Quest (Meta OpenXR + AR Foundation).</summary>
        Quest = 0,
        /// <summary>PICO 4 / 4 Ultra (SDK PICO OpenXR, module Platform.Pico).</summary>
        Pico = 1,
    }

    /// <summary>Comment une XP arrive sur le casque.</summary>
    public enum XpDelivery
    {
        /// <summary>APK propre à l'XP (code + scène + assets).</summary>
        Standalone = 0,
        /// <summary>Scène et assets publiés à part, chargés par l'APK unique ; le code est dans l'APK unique.</summary>
        Data = 1,
        /// <summary>Cette fiche est l'APK unique : lanceur, code de toutes les XP en données.</summary>
        Host = 2,
    }
}
