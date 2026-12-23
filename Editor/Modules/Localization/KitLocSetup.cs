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
    /// Idempotent set-up of the kit's languages: settings, locales (a new project starts with <see cref="LocLanguages.Seed"/>;
    /// after that the languages are the project's data, added or removed by <see cref="LocLanguages"/>), their
    /// <see cref="KitLanguage"/> metadata, the Kit table, and an XP's table on demand. Each call answers « OK … » / « ERREUR … ».
    /// </summary>
    public static class KitLocSetup
    {
        public const string Root = "Packages/com.evaveo.mrkit/Runtime/Modules/Localization";
        public const string TablesDir = Root + "/Tables";

        static readonly Dictionary<string, (string en, string fr)> k_KitTexts = new()
        {
            ["kit.ok"] = ("OK", "OK"),
            ["kit.back"] = ("Back", "Retour"),
            ["kit.language"] = ("Language", "Langue"),
            ["kit.start"] = ("Start", "Commencer"),
            ["kit.welcome.permission"] = ("Allow access to the scanned room.", "Autorise l'accès à la pièce scannée."),
            ["kit.welcome.role"] = ("Choose your role.", "Choisis ton rôle."),
            ["kit.welcome.language"] = ("Choose your language.", "Choisis ta langue."),
            ["kit.role.presenter"] = ("Presenter", "Présentateur"),
            ["kit.role.participant"] = ("Participant", "Participant"),
            ["anchor.look"] = ("Look at the table in front of you", "Regarde la table devant toi"),
            ["anchor.place"] = ("Point at the table and pinch to place your plate", "Vise la table et pince les doigts pour poser ton assiette"),
            ["anchor.notfound"] = ("No table found. Use a virtual table?", "Aucune table trouvée. Utiliser une table virtuelle ?"),
            ["anchor.retry"] = ("Try again", "Réessayer"),
            ["anchor.virtual"] = ("Use a virtual table", "Table virtuelle"),
            ["kit.join.unaligned"] = ("Join anyway", "Rejoindre quand même"),
            ["kit.height.hand"] = ("Lay one hand flat on the table, fingers together, and keep it still for a second. The model will settle at the right height.",
                "Pose une main bien à plat sur la table et ne bouge plus pendant une seconde. La maquette se calera à la bonne hauteur."),
            ["kit.height.hold"] = ("Keep still…", "Ne bouge plus…"),
            ["kit.height.skip"] = ("Skip", "Passer"),
            ["kit.corners.restart"] = ("Pick the corners again", "Recommencer les coins"),
            ["kit.corners.first.host"] = ("Orient the table: four « Corner » targets sit on its corners. Pinch with the ray (or touch) the two corners of the edge where you stand (the presenter's side).",
                "Oriente la table : quatre cibles « Coin » sont posées sur ses coins. Pince au laser (ou touche du doigt) les deux coins du bord où tu te tiens (le côté présentateur)."),
            ["kit.corners.first.participant"] = ("Orient the table: four « Corner » targets sit on its corners. Pinch with the ray (or touch) the two corners of the edge where the presenter stands.",
                "Oriente la table : quatre cibles « Coin » sont posées sur ses coins. Pince au laser (ou touche du doigt) les deux coins du bord où se tient le présentateur."),
            ["kit.corners.second"] = ("First corner marked « 1 ». Now pinch the next corner, on the same edge of the table.",
                "Premier coin marqué « 1 ». Pince maintenant le coin voisin, sur le même bord de la table."),
            // Téléphone : accompagnement de la pose sur la table (PhoneTableGuide). Grec, maltais, arabe : dans la table.
            ["phone.cam.denied"] = ("The camera is needed to see the table. Allow it in the settings.", "L'appareil photo est nécessaire pour voir la table. Autorise-le dans les réglages."),
            ["phone.cam.settings"] = ("Open settings", "Ouvrir les réglages"),
            ["phone.scan"] = ("Point the phone at the table and move it slowly", "Pointe le téléphone vers la table et bouge-le doucement"),
            ["phone.found"] = ("Table found! Tap it to place the model", "Table trouvée ! Touche-la pour poser la maquette"),
            ["phone.adjust"] = ("Pinch to resize, turn with two fingers, then confirm", "Pince pour agrandir, tourne à deux doigts, puis valide"),
            ["phone.validate"] = ("Confirm", "Valider"),
            ["phone.restart"] = ("Start again", "Recommencer"),
            ["phone.lost"] = ("Tracking lost: point at the table again", "Suivi perdu : vise à nouveau la table"),
            ["phone.hint.init"] = ("Starting the camera…", "Démarrage de la caméra…"),
            ["phone.hint.dark"] = ("Too dark: turn on a light", "Trop sombre : allume la lumière"),
            ["phone.hint.fast"] = ("Move more slowly", "Bouge plus lentement"),
            ["phone.hint.features"] = ("Surface too plain: aim at an object on the table", "Surface trop unie : vise un objet posé sur la table"),
            ["phone.hint.close"] = ("Too close: step back a little", "Trop près : recule un peu"),
            ["phone.hint.far"] = ("Too far: come closer to the table", "Trop loin : approche-toi de la table"),
            ["phone.hint.slow"] = ("Still nothing? Step back and sweep the whole table", "Toujours rien ? Recule et balaye toute la table"),
        };

        [MenuItem("MRKit/Langues/Mettre en place")]
        static void Menu() => Debug.Log(Ensure());

        public static string Ensure()
        {
            Directory.CreateDirectory(TablesDir);
            var folder = LocLanguages.Folder;

            var settings = LocalizationEditorSettings.ActiveLocalizationSettings;
            if (settings == null)
            {
                Directory.CreateDirectory(folder);
                settings = ScriptableObject.CreateInstance<LocalizationSettings>();
                settings.name = "Localization Settings";
                AssetDatabase.CreateAsset(settings, folder + "/Localization Settings.asset");
                LocalizationEditorSettings.ActiveLocalizationSettings = settings;
            }

            if (LocalizationEditorSettings.GetLocales().Count == 0)
                foreach (var code in LocLanguages.Seed)
                    LocLanguages.Add(code);
            foreach (var locale in LocalizationEditorSettings.GetLocales())
                if (locale != null)
                    LocLanguages.EnsureMetadata(locale);

            var source = LocLanguages.Find(LocLanguages.Source);
            foreach (var locale in LocalizationEditorSettings.GetLocales())
            {
                if (locale == null || locale == source || source == null || locale.Metadata.GetMetadata<FallbackLocale>() != null)
                    continue;
                locale.Metadata.AddMetadata(new FallbackLocale(source));
                EditorUtility.SetDirty(locale);
            }

            var selectors = settings.GetStartupLocaleSelectors();
            if (!selectors.OfType<PlayerPrefLocaleSelector>().Any())
                selectors.Insert(0, new PlayerPrefLocaleSelector { PlayerPreferenceKey = KitLoc.PrefKey });
            if (source != null && !selectors.OfType<SpecificLocaleSelector>().Any())
                selectors.Add(new SpecificLocaleSelector { LocaleId = source.Identifier });
            settings.GetStringDatabase().UseFallback = true;
            EditorUtility.SetDirty(settings);

            var kit = EnsureTable(KitLoc.KitTable, TablesDir);
            foreach (var (key, (enText, frText)) in k_KitTexts)
                SetIfEmpty(kit, key, enText, frText);
            foreach (var pair in Evaveo.MRKit.Core.Modules.PartyTexts.All)
                SetIfEmpty(kit, pair.Key, pair.Value.en, pair.Value.fr);

            AssetDatabase.SaveAssets();
            KitLoc.Reload();
            return $"OK langues : {LocLanguages.Codes.Count} locales ({string.Join(", ", LocLanguages.Codes)}), " +
                   $"table « {KitLoc.KitTable} » ({kit.SharedData.Entries.Count} clés).";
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
