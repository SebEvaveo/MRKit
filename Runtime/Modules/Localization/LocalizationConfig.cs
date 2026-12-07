using System;
using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;

namespace Evaveo.MRKit.Localization
{
    /// <summary>
    /// Réglages du module « Localization » (Langues) sur la fiche d'une XP : langues proposées, langue d'écriture, langue de
    /// départ et façon de la choisir, chaîne de repli, polices par langue, tables à charger avant le contenu. Les langues
    /// du projet sont ses locales Unity (onglet Langues) ; les feuilles Google et la grille sont dans l'onglet Langues.
    /// </summary>
    [Serializable]
    public sealed class LocalizationConfig : ModuleConfig
    {
        public const string Id = "Localization";

        [Tooltip("Langues proposées par l'XP, dans l'ordre du projet (ex. « fr, en, ar »). Vide = toutes les langues du projet.")]
        [SerializeField] string m_Languages = "";

        [Tooltip("Langue dans laquelle l'XP est écrite (ex. fr) : repli de toute langue où un texte manque. Vide = langue " +
                 "source du projet.")]
        [SerializeField] string m_AuthoredLanguage = "";

        [Tooltip("Langue au premier lancement (ex. en). Vide = langue du système si proposée, sinon la langue d'écriture.")]
        [SerializeField] string m_DefaultLanguage = "";

        [Tooltip("Choix : le joueur choisit (gardé sur l'appareil). Imposée : toujours la langue par défaut, pas de " +
                 "sélecteur. Système : la langue de l'appareil si l'XP la propose.")]
        [SerializeField] LanguageMode m_Mode = LanguageMode.Choice;

        [Tooltip("Langues essayées, dans l'ordre, quand un texte manque dans la langue courante, avant la langue d'écriture " +
                 "puis la source (ex. « en »). Vide = langue d'écriture puis source. Jamais de texte vide : la clé en dernier.")]
        [SerializeField] string m_Fallback = "";

        [Tooltip("Polices propres à l'XP, par langue (remplacent celles de la langue du projet).")]
        [SerializeField] LanguageFont[] m_Fonts = Array.Empty<LanguageFont>();

        [Tooltip("Tables de textes de l'XP (Unity Localization) chargées avant le contenu. La table du Kit l'est toujours.")]
        [SerializeField] string[] m_Tables = Array.Empty<string>();

        [Tooltip("Attente maximale des tables au démarrage, en secondes ; au-delà, l'étape propose de continuer.")]
        [SerializeField, Min(1f)] float m_LoadSeconds = 10f;

        public override string ModuleId => Id;

        /// <summary>v2 (2026-12-07) : langues proposées, langue d'écriture, mode, repli, polices.</summary>
        public override int CurrentVersion => 2;

        public IReadOnlyList<string> Languages => LocRules.ParseCodes(m_Languages);
        public string AuthoredLanguage => (m_AuthoredLanguage ?? "").Trim();
        public string DefaultLanguage => (m_DefaultLanguage ?? "").Trim();
        public LanguageMode Mode => m_Mode;
        public IReadOnlyList<string> Fallback => LocRules.ParseCodes(m_Fallback);
        public IReadOnlyList<LanguageFont> Fonts => m_Fonts ?? Array.Empty<LanguageFont>();
        public string[] Tables => m_Tables ?? Array.Empty<string>();
        public float LoadSeconds => m_LoadSeconds;

        /// <summary>Profil de langues de l'XP, tel que <see cref="KitLoc.Configure"/> l'applique.</summary>
        public LocProfile Profile => new(Languages, AuthoredLanguage, DefaultLanguage, Mode, Fallback, Fonts);

        // v1 → v2 : les nouveaux champs ont des valeurs neutres (toutes les langues, mode Choix, pas de repli propre) : le
        // comportement de la v1 est gardé.
        public override void Upgrade(int fromVersion)
        {
            m_Languages ??= "";
            m_AuthoredLanguage ??= "";
            m_Fallback ??= "";
            m_Fonts ??= Array.Empty<LanguageFont>();
        }

        public override string Validate()
        {
            if (m_Mode == LanguageMode.Forced && string.IsNullOrEmpty(DefaultLanguage) && string.IsNullOrEmpty(AuthoredLanguage))
                return "langue imposée : renseigner la langue par défaut (ou la langue d'écriture)";
            var offered = Languages;
            if (offered.Count > 0)
            {
                if (!string.IsNullOrEmpty(DefaultLanguage) && !offered.Contains(DefaultLanguage))
                    return $"langue par défaut « {DefaultLanguage} » absente des langues proposées ({string.Join(", ", offered)})";
                if (m_Mode == LanguageMode.Forced && string.IsNullOrEmpty(DefaultLanguage) && !offered.Contains(AuthoredLanguage))
                    return $"langue imposée : « {AuthoredLanguage} » absente des langues proposées";
            }
            return null;
        }

        public override IMRModule CreateModule() => new LocalizationModule(this);
    }

    /// <summary>Ce qu'une XP dit de ses langues (fiche, module Localization).</summary>
    public sealed class LocProfile
    {
        public static readonly LocProfile Default = new(null, null, null, LanguageMode.Choice, null, null);

        public readonly IReadOnlyList<string> Languages;
        public readonly string Authored;
        public readonly string DefaultLanguage;
        public readonly LanguageMode Mode;
        public readonly IReadOnlyList<string> Fallback;
        public readonly IReadOnlyList<LanguageFont> Fonts;

        public LocProfile(IReadOnlyList<string> languages, string authored, string defaultLanguage, LanguageMode mode,
            IReadOnlyList<string> fallback, IReadOnlyList<LanguageFont> fonts)
        {
            Languages = languages ?? Array.Empty<string>();
            Authored = authored ?? "";
            DefaultLanguage = defaultLanguage ?? "";
            Mode = mode;
            Fallback = fallback ?? Array.Empty<string>();
            Fonts = fonts ?? Array.Empty<LanguageFont>();
        }

        /// <summary>Police propre à l'XP pour <paramref name="code"/>, si la fiche en donne une.</summary>
        public LanguageFont? FontFor(string code)
        {
            foreach (var f in Fonts)
                if (f.Code == code)
                    return f;
            return null;
        }
    }
}
