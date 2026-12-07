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
    /// The project's languages = its Unity locales (one <c>Locale xx.asset</c> each, in the languages folder of the
    /// Studio settings, with a <see cref="KitLanguage"/> metadata). Adding or removing one keeps the locales, every table
    /// collection (Kit and XPs, strings and assets) and, at the next push, the Google Sheet columns in step. Each call
    /// answers « OK … » / « ERREUR … ».
    /// </summary>
    public static class LocLanguages
    {
        /// <summary>Languages a new project starts with (the Kit's own texts exist in en and fr).</summary>
        public static readonly string[] Seed = { "en", "fr" };

        /// <summary>Codes of the project's locales: the source first, then the others in the project's order.</summary>
        public static IReadOnlyList<string> Codes
        {
            get
            {
                var codes = LocalizationEditorSettings.GetLocales().Where(l => l != null).Select(l => l.Identifier.Code).ToList();
                var source = Source;
                if (codes.Remove(source))
                    codes.Insert(0, source);
                return codes;
            }
        }

        /// <summary>Source language: the project locale of the Localization settings, else <see cref="LocRules.DefaultSource"/>.</summary>
        public static string Source
        {
            get
            {
                var settings = LocalizationEditorSettings.ActiveLocalizationSettings;
                var code = settings != null ? LocalizationSettings.ProjectLocale?.Identifier.Code : null;
                return string.IsNullOrEmpty(code) ? LocRules.DefaultSource : code;
            }
        }

        public static Locale Find(string code) =>
            string.IsNullOrEmpty(code) ? null : LocalizationEditorSettings.GetLocales().FirstOrDefault(l => l != null && l.Identifier.Code == code);

        /// <summary>Folder of the project's locales (Studio settings, host project).</summary>
        public static string Folder => Evaveo.MRKit.Editor.StudioSettings.instance.LanguagesRoot;

        /// <summary>
        /// Adds a language to the project: locale (with its name and direction, from the culture when not given), a table
        /// in every collection, fallback on the source. Idempotent.
        /// </summary>
        public static string Add(string code, string nativeName = null, bool? rightToLeft = null)
        {
            code = (code ?? "").Trim();
            if (!LocRules.IsKey(code))
                return $"ERREUR code de langue invalide : « {code} ».";
            if (LocalizationEditorSettings.ActiveLocalizationSettings == null)
                return "ERREUR langues non installées : MRKit/Langues/Mettre en place.";
            var locale = Find(code);
            var created = locale == null;
            if (created)
            {
                Directory.CreateDirectory(Folder);
                locale = Locale.CreateLocale(new LocaleIdentifier(code));
                AssetDatabase.CreateAsset(locale, $"{Folder}/Locale {code}.asset");
                LocalizationEditorSettings.AddLocale(locale);
            }
            var meta = EnsureMetadata(locale);
            if (!string.IsNullOrEmpty(nativeName))
                meta.NativeName = nativeName.Trim();
            if (rightToLeft.HasValue)
                meta.RightToLeft = rightToLeft.Value;
            EnsureFallback(locale);
            EditorUtility.SetDirty(locale);

            var tables = 0;
            foreach (var c in LocalizationEditorSettings.GetStringTableCollections())
                if (c.GetTable(locale.Identifier) == null) { c.AddNewTable(locale.Identifier); tables++; }
            foreach (var c in LocalizationEditorSettings.GetAssetTableCollections())
                if (c.GetTable(locale.Identifier) == null) { c.AddNewTable(locale.Identifier); tables++; }
            AssetDatabase.SaveAssets();
            KitLoc.Reload();
            return $"OK langue « {code} » ({LocRules.NativeName(code)}){(created ? " ajoutée" : " déjà là")} : {tables} table(s) créée(s)" +
                   " ; la colonne du Google Sheet sera créée à la prochaine poussée.";
        }

        /// <summary>
        /// Removes a language from the project: its tables in every collection, then its locale. The source cannot be
        /// removed. Google Sheet columns are left as they are (ignored once the language is gone).
        /// </summary>
        public static string Remove(string code)
        {
            var locale = Find(code);
            if (locale == null)
                return $"ERREUR langue « {code} » absente du projet.";
            if (code == Source)
                return $"ERREUR « {code} » est la langue source du projet : impossible de la retirer.";
            var removed = 0;
            foreach (var c in LocalizationEditorSettings.GetStringTableCollections())
                removed += RemoveTable(c, c.GetTable(locale.Identifier));
            foreach (var c in LocalizationEditorSettings.GetAssetTableCollections())
                removed += RemoveTable(c, c.GetTable(locale.Identifier));
            LocalizationEditorSettings.RemoveLocale(locale);
            var path = AssetDatabase.GetAssetPath(locale);
            if (!string.IsNullOrEmpty(path))
                AssetDatabase.DeleteAsset(path);
            AssetDatabase.SaveAssets();
            KitLoc.Reload();
            return $"OK langue « {code} » retirée : {removed} table(s) supprimée(s) ; colonnes du Google Sheet laissées telles quelles.";
        }

        static int RemoveTable(LocalizationTableCollection collection, LocalizationTable table)
        {
            if (table == null)
                return 0;
            collection.RemoveTable(table);
            var path = AssetDatabase.GetAssetPath(table);
            if (!string.IsNullOrEmpty(path))
                AssetDatabase.DeleteAsset(path);
            return 1;
        }

        /// <summary>The locale's <see cref="KitLanguage"/>, added with the culture's name and direction if absent.</summary>
        public static KitLanguage EnsureMetadata(Locale locale)
        {
            var meta = locale.Metadata.GetMetadata<KitLanguage>();
            if (meta != null)
                return meta;
            var code = locale.Identifier.Code;
            var culture = locale.Identifier.CultureInfo;
            meta = new KitLanguage
            {
                NativeName = LocRules.CultureName(code) ?? code,
                RightToLeft = culture != null && culture.TextInfo.IsRightToLeft,
            };
            locale.Metadata.AddMetadata(meta);
            EditorUtility.SetDirty(locale);
            return meta;
        }

        /// <summary>Unity's own fallback (Localize String Event components) on the source language.</summary>
        static void EnsureFallback(Locale locale)
        {
            var source = Find(Source);
            if (source == null || source == locale || locale.Metadata.GetMetadata<FallbackLocale>() != null)
                return;
            locale.Metadata.AddMetadata(new FallbackLocale(source));
            EditorUtility.SetDirty(locale);
        }

        /// <summary>
        /// Moves the Localization settings and the locales that still live in the package into the project's languages
        /// folder (GUIDs kept: tables, Addressables and settings keep pointing at them). Idempotent.
        /// </summary>
        public static string MoveToProject()
        {
            var moved = new List<string>();
            var errors = new List<string>();
            Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
            var assets = new List<Object>();
            if (LocalizationEditorSettings.ActiveLocalizationSettings != null)
                assets.Add(LocalizationEditorSettings.ActiveLocalizationSettings);
            assets.AddRange(LocalizationEditorSettings.GetLocales());
            foreach (var asset in assets)
            {
                var path = AssetDatabase.GetAssetPath(asset);
                if (string.IsNullOrEmpty(path) || !path.StartsWith(MRKitPathsRoot + "/"))
                    continue;
                var target = $"{Folder}/{Path.GetFileName(path)}";
                var err = AssetDatabase.MoveAsset(path, target);
                if (string.IsNullOrEmpty(err)) moved.Add(Path.GetFileNameWithoutExtension(path));
                else errors.Add($"{Path.GetFileName(path)} : {err}");
            }
            AssetDatabase.SaveAssets();
            if (errors.Count > 0)
                return $"ERREUR déplacement vers {Folder} : {string.Join(" ; ", errors)}";
            return moved.Count == 0 ? $"OK langues déjà dans {Folder}." : $"OK {moved.Count} asset(s) déplacé(s) vers {Folder} : {string.Join(", ", moved)}.";
        }

        const string MRKitPathsRoot = Evaveo.MRKit.Core.MRKitPaths.Root;
    }
}
