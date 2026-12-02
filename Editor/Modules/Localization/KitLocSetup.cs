using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Metadata;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;

namespace Evaveo.MRKit.Localization.Editor
{
    /// <summary>
    /// Idempotent set-up of the kit's languages: settings, the five locales (English source and fallback), the Kit
    /// table, and an XP's table on demand. Each call answers « OK … » / « ERREUR … ».
    /// </summary>
    public static class KitLocSetup
    {
        public const string Root = "Packages/com.evaveo.mrkit/Runtime/Modules/Localization";
        public const string SettingsDir = Root + "/Settings";
        public const string TablesDir = Root + "/Tables";

        /// <summary>Project languages, in display order: code and native name.</summary>
        public static readonly (string code, string native)[] Languages =
        {
            ("en", "English"), ("fr", "Français"), ("el", "Ελληνικά"), ("mt", "Malti"), ("ar", "العربية"),
        };

        static readonly Dictionary<string, (string en, string fr)> k_KitTexts = new()
        {
            ["kit.ok"] = ("OK", "OK"),
            ["kit.back"] = ("Back", "Retour"),
            ["kit.language"] = ("Language", "Langue"),
            ["kit.start"] = ("Start", "Commencer"),
            ["kit.welcome.permission"] = ("Allow access to the scanned room.", "Autorise l'accès à la pièce scannée."),
            ["kit.welcome.role"] = ("Choose your role.", "Choisis ton rôle."),
            ["anchor.look"] = ("Look at the table in front of you", "Regarde la table devant toi"),
            ["anchor.place"] = ("Point at the table and pinch to place your plate", "Vise la table et pince les doigts pour poser ton assiette"),
            ["anchor.notfound"] = ("No table found. Use a virtual table?", "Aucune table trouvée. Utiliser une table virtuelle ?"),
            ["anchor.retry"] = ("Try again", "Réessayer"),
            ["anchor.virtual"] = ("Use a virtual table", "Table virtuelle"),
            ["kit.join.unaligned"] = ("Join anyway", "Rejoindre quand même"),
            ["kit.corners.restart"] = ("Pick the corners again", "Recommencer les coins"),
            ["kit.corners.first.host"] = ("Orient the table: four « Corner » targets sit on its corners. Pinch with the ray (or touch) the two corners of the edge where you stand (the presenter's side).",
                "Oriente la table : quatre cibles « Coin » sont posées sur ses coins. Pince au laser (ou touche du doigt) les deux coins du bord où tu te tiens (le côté présentateur)."),
            ["kit.corners.first.participant"] = ("Orient the table: four « Corner » targets sit on its corners. Pinch with the ray (or touch) the two corners of the edge where the presenter stands.",
                "Oriente la table : quatre cibles « Coin » sont posées sur ses coins. Pince au laser (ou touche du doigt) les deux coins du bord où se tient le présentateur."),
            ["kit.corners.second"] = ("First corner marked « 1 ». Now pinch the next corner, on the same edge of the table.",
                "Premier coin marqué « 1 ». Pince maintenant le coin voisin, sur le même bord de la table."),
        };

        [MenuItem("MRKit/Langues/Mettre en place")]
        static void Menu() => Debug.Log(Ensure());

        public static string Ensure()
        {
            Directory.CreateDirectory(SettingsDir);
            Directory.CreateDirectory(TablesDir);

            var settings = LocalizationEditorSettings.ActiveLocalizationSettings;
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<LocalizationSettings>();
                settings.name = "Localization Settings";
                AssetDatabase.CreateAsset(settings, SettingsDir + "/Localization Settings.asset");
                LocalizationEditorSettings.ActiveLocalizationSettings = settings;
            }

            var locales = new Dictionary<string, Locale>();
            foreach (var (code, _) in Languages)
            {
                var locale = LocalizationEditorSettings.GetLocale(new LocaleIdentifier(code));
                if (locale == null)
                {
                    locale = Locale.CreateLocale(new LocaleIdentifier(code));
                    AssetDatabase.CreateAsset(locale, $"{SettingsDir}/Locale {code}.asset");
                    LocalizationEditorSettings.AddLocale(locale);
                }
                locales[code] = locale;
            }

            var en = locales[LocRules.Source];
            foreach (var (code, locale) in locales)
            {
                if (code == LocRules.Source || locale.Metadata.GetMetadata<FallbackLocale>() != null)
                    continue;
                locale.Metadata.AddMetadata(new FallbackLocale(en));
                EditorUtility.SetDirty(locale);
            }

            var selectors = settings.GetStartupLocaleSelectors();
            if (!selectors.OfType<PlayerPrefLocaleSelector>().Any())
                selectors.Insert(0, new PlayerPrefLocaleSelector { PlayerPreferenceKey = KitLoc.PrefKey });
            if (!selectors.OfType<SpecificLocaleSelector>().Any())
                selectors.Add(new SpecificLocaleSelector { LocaleId = en.Identifier });
            settings.GetStringDatabase().UseFallback = true;
            EditorUtility.SetDirty(settings);

            var kit = EnsureTable(KitLoc.KitTable, TablesDir);
            foreach (var (key, (enText, frText)) in k_KitTexts)
                SetIfEmpty(kit, key, enText, frText);

            AssetDatabase.SaveAssets();
            return $"OK langues : {locales.Count} locales, table « {KitLoc.KitTable} » ({kit.SharedData.Entries.Count} clés).";
        }

        /// <summary>The string table collection <paramref name="name"/>, created in <paramref name="dir"/> if absent.</summary>
        public static StringTableCollection EnsureTable(string name, string dir)
        {
            var collection = LocalizationEditorSettings.GetStringTableCollection(name);
            if (collection != null)
                return collection;
            Directory.CreateDirectory(dir);
            return LocalizationEditorSettings.CreateStringTableCollection(name, dir);
        }

        /// <summary>The asset table collection <paramref name="name"/> (voice-over), created in <paramref name="dir"/> if absent.</summary>
        public static AssetTableCollection EnsureAssetTable(string name, string dir)
        {
            var collection = LocalizationEditorSettings.GetAssetTableCollection(name);
            if (collection != null)
                return collection;
            Directory.CreateDirectory(dir);
            return LocalizationEditorSettings.CreateAssetTableCollection(name, dir);
        }

        /// <summary>Adds the key and fills English / French where still empty (never overwrites a translation).</summary>
        public static void SetIfEmpty(StringTableCollection collection, string key, string en, string fr)
        {
            if (!collection.SharedData.Contains(key))
                collection.SharedData.AddKey(key);
            Fill(collection, key, "en", en);
            Fill(collection, key, "fr", fr);
            EditorUtility.SetDirty(collection.SharedData);
        }

        static void Fill(StringTableCollection collection, string key, string code, string text)
        {
            if (string.IsNullOrEmpty(text) || collection.GetTable(new LocaleIdentifier(code)) is not StringTable table)
                return;
            var entry = table.GetEntry(key);
            if (entry != null && !string.IsNullOrEmpty(entry.Value))
                return;
            table.AddEntry(key, text);
            EditorUtility.SetDirty(table);
        }
    }
}
