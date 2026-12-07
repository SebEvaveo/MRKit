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

        /// <summary>
        /// Ressource texte écrite dans l'APK unique à son build : le contrat de son code, une ligne par type sérialisable
        /// (<see cref="ParseLayouts"/>). Une XP publiée ne demande que les types et champs dont ses données ont besoin.
        /// </summary>
        public const string LayoutsResource = "MRKitTypeLayouts";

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

        /// <summary>Contrat du code de l'APK (type → champ → type du champ), vide hors APK unique.</summary>
        public static Dictionary<string, Dictionary<string, string>> LoadLayouts()
        {
            var text = Resources.Load<TextAsset>(LayoutsResource);
            return ParseLayouts(text != null ? text.text.Split('\n') : null);
        }

        /// <summary>
        /// Lignes « Type, Assembly|champ:type;champ:type » → type → champ → type du champ. Un type sans champ sérialisé
        /// a une ligne quand même (« Type, Assembly| ») : il doit exister.
        /// </summary>
        public static Dictionary<string, Dictionary<string, string>> ParseLayouts(IEnumerable<string> lines)
        {
            var layouts = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
            if (lines == null) return layouts;
            foreach (var raw in lines)
            {
                var line = raw?.Trim();
                if (string.IsNullOrEmpty(line)) continue;
                var bar = line.IndexOf('|');
                var type = (bar >= 0 ? line.Substring(0, bar) : line).Trim();
                if (type.Length == 0) continue;
                var fields = new Dictionary<string, string>(StringComparer.Ordinal);
                if (bar >= 0)
                    foreach (var f in line.Substring(bar + 1).Split(';'))
                    {
                        var colon = f.IndexOf(':');
                        if (colon > 0) fields[f.Substring(0, colon).Trim()] = f.Substring(colon + 1).Trim();
                    }
                layouts[type] = fields;
            }
            return layouts;
        }

        /// <summary>
        /// Ce qui manque au code de l'APK pour les données de <paramref name="entry"/> : types absents, champs absents ou
        /// d'un autre type. Vide = compatible. Un APK plus récent (code changé, types ou champs ajoutés) reste compatible.
        /// </summary>
        public static List<string> Missing(XpDataEntry entry, IReadOnlyDictionary<string, Dictionary<string, string>> apk)
        {
            var missing = new List<string>();
            if (entry?.layout == null) return missing;
            foreach (var pair in ParseLayouts(entry.layout))
            {
                if (apk == null || !apk.TryGetValue(pair.Key, out var have))
                {
                    missing.Add($"type {ShortName(pair.Key)}");
                    continue;
                }
                foreach (var field in pair.Value)
                    if (!have.TryGetValue(field.Key, out var type))
                        missing.Add($"{ShortName(pair.Key)}.{field.Key}");
                    else if (type != field.Value)
                        missing.Add($"{ShortName(pair.Key)}.{field.Key} ({type} au lieu de {field.Value})");
            }
            return missing;
        }

        static string ShortName(string type)
        {
            var comma = type.IndexOf(',');
            var name = comma > 0 ? type.Substring(0, comma) : type;
            var dot = name.LastIndexOf('.');
            return dot >= 0 ? name.Substring(dot + 1) : name;
        }

        /// <summary>
        /// Vrai si les données de <paramref name="entry"/> tournent avec le code de cet APK. Publication avec contrat
        /// (<see cref="XpDataEntry.layout"/>) : chaque type et champ qu'elle demande existe, à l'identique, dans l'APK
        /// (<see cref="Missing"/>). Ancienne publication sans contrat : même empreinte de code exigée.
        /// </summary>
        public static bool IsCompatible(XpDataEntry entry, IReadOnlyDictionary<string, string> stamps,
            IReadOnlyDictionary<string, Dictionary<string, string>> layouts = null)
        {
            if (entry == null || string.IsNullOrEmpty(entry.id)) return false;
            if (entry.layout is { Count: > 0 } && layouts is { Count: > 0 })
                return Missing(entry, layouts).Count == 0;
            return stamps != null && stamps.TryGetValue(entry.id, out var stamp) && stamp == entry.stamp;
        }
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
        /// <summary>
        /// Contrat demandé à l'APK : une ligne « Type, Assembly|champ:type;… » par type sérialisé dans les données.
        /// Vide (publication ancienne) = compatibilité par <see cref="stamp"/>.
        /// </summary>
        public List<string> layout = new();
    }
}
