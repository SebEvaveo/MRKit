using System;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;

namespace Evaveo.MRKit.Localization
{
    /// <summary>
    /// Réglages du module « Localization » (Langues) sur la fiche d'une XP : langue de départ et tables de textes de
    /// l'XP à charger avant le contenu. Les feuilles Google et la grille de traduction sont dans l'onglet Langues.
    /// </summary>
    [Serializable]
    public sealed class LocalizationConfig : ModuleConfig
    {
        public const string Id = "Localization";

        [Tooltip("Code de la langue au premier lancement (ex. en, fr, el, mt, ar). Vide = langue du système, sinon la " +
                 "première langue du projet. Le choix du joueur est gardé ensuite.")]
        [SerializeField] string m_DefaultLanguage = "";

        [Tooltip("Tables de textes de l'XP (Unity Localization) chargées avant le contenu. La table du Kit l'est toujours.")]
        [SerializeField] string[] m_Tables = Array.Empty<string>();

        [Tooltip("Attente maximale des tables au démarrage, en secondes ; au-delà, l'étape propose de continuer.")]
        [SerializeField, Min(1f)] float m_LoadSeconds = 10f;

        public override string ModuleId => Id;
        public override int CurrentVersion => 1;
        public string DefaultLanguage => m_DefaultLanguage;
        public string[] Tables => m_Tables ?? Array.Empty<string>();
        public float LoadSeconds => m_LoadSeconds;

        public override IMRModule CreateModule() => new LocalizationModule(this);
    }
}
