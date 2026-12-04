using System;
using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.Flow
{
    /// <summary>
    /// XP livrées en données pour l'APK unique : manifeste publié (<c>&lt;DataUrl&gt;/&lt;plateforme&gt;/xps.json</c>),
    /// empreintes du code compilé dans l'APK, et adresse de base lue par les chemins de chargement Addressables
    /// (<c>{Evaveo.MRKit.Flow.XpData.BaseUrl}</c>, évalué au runtime).
    /// </summary>
    public static class XpData
    {
        /// <summary>Nom du manifeste publié à côté du catalogue.</summary>
        public const string ManifestFile = "xps.json";

        /// <summary>Ressource texte écrite dans l'APK unique à son build : une ligne « id=empreinte » par XP en données.</summary>
        public const string StampsResource = "MRKitCodeStamps";

        /// <summary>Adresse des données (sans « / » final), posée par le lanceur avant tout chargement.</summary>
        public static string BaseUrl = "";

        /// <summary>Dossier de la plateforme dans les données publiées (nom du BuildTarget de l'Editor).</summary>
        public static string Platform => Application.platform switch
        {
            RuntimePlatform.Android => "Android",
            RuntimePlatform.WebGLPlayer => "WebGL",
            _ => Application.isEditor ? "Android" : "StandaloneWindows64",
        };

        /// <summary>Empreintes du code de l'APK (id → empreinte), vides hors APK unique.</summary>
        public static Dictionary<string, string> LoadStamps()
        {
            var text = Resources.Load<TextAsset>(StampsResource);
            return ParseStamps(text != null ? text.text : null);
        }

        /// <summary>Lignes « id=empreinte » → dictionnaire.</summary>
        public static Dictionary<string, string> ParseStamps(string text)
        {
            var stamps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(text)) return stamps;
            foreach (var line in text.Split('\n'))
            {
                var eq = line.IndexOf('=');
                if (eq > 0) stamps[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
            return stamps;
        }

        /// <summary>Vrai si les données de <paramref name="entry"/> ont été publiées pour le code de cet APK.</summary>
        public static bool IsCompatible(XpDataEntry entry, IReadOnlyDictionary<string, string> stamps) =>
            entry != null && !string.IsNullOrEmpty(entry.id) && stamps.TryGetValue(entry.id, out var stamp) && stamp == entry.stamp;
    }

    /// <summary>Manifeste des XP publiées (JsonUtility : champs publics).</summary>
    [Serializable]
    public sealed class XpDataManifest
    {
        /// <summary>Fichier du catalogue Addressables, dans le même dossier.</summary>
        public string catalog;
        public string published;
        public List<XpDataEntry> xps = new();
    }

    [Serializable]
    public sealed class XpDataEntry
    {
        public string id;
        public string name;
        /// <summary>Adresse Addressables de la scène de l'XP.</summary>
        public string scene;
        public int version;
        /// <summary>Empreinte du code pour lequel les données ont été construites.</summary>
        public string stamp;
        /// <summary>Catalogue Addressables propre à cette XP, relatif au dossier de la plateforme (« Glade/catalog_Glade.bin »).</summary>
        public string catalog;
        /// <summary>Texte de la fiche (description).</summary>
        public string description;
        /// <summary>Vignette publiée à côté du manifeste (png), vide si la fiche n'en a pas.</summary>
        public string thumbnail;
        /// <summary>Taille des bundles de l'XP, en octets.</summary>
        public long size;
        /// <summary>Date de cette publication (« yyyy-MM-dd HH:mm »).</summary>
        public string published;
        /// <summary>Version d'application de la fiche (module Studio).</summary>
        public string appVersion;
        /// <summary>Modules activés de la fiche (ex. « Placement.Table », « Net »).</summary>
        public List<string> modules = new();
    }
}
