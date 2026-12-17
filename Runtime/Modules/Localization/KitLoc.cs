using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.TextCore.Text;

namespace Evaveo.MRKit.Localization
{
    /// <summary>
    /// The kit's language service over Unity Localization. The project's languages are its locales (with their
    /// <see cref="KitLanguage"/> metadata); the XP narrows and orders them by its <see cref="LocProfile"/> (sheet, module
    /// Localization). A text is looked up along an explicit chain (<see cref="LocRules.Chain"/>: current language → the
    /// XP's fallbacks → the language it is written in → the project's source → the key), so it is never empty.
    /// Tables load asynchronously (WebGL cannot wait), so <see cref="Get"/> never blocks: until a table is loaded it
    /// answers the key, and <see cref="Changed"/> fires once it arrives. Holes are filled by <see cref="LocRules.Fill"/>.
    /// Missing texts are reported in the Editor (onglet Langues, <c>XpLang.MissingKeys</c>), not at run time.
    /// </summary>
    public static class KitLoc
    {
        public const string PrefKey = "kit.lang";
        public const string KitTable = "Kit";

        static readonly LocCatalog s_Catalog = new();
        static readonly HashSet<string> s_Tables = new() { KitTable };
        static readonly HashSet<(string, string)> s_Loading = new();
        static LocProfile s_Profile = LocProfile.Default;
        static bool s_Hooked;

        /// <summary>Language changed, profile changed, or a table finished loading: re-read texts.</summary>
        public static event Action Changed;

        // SelectedLocale avant la fin de l'initialisation attend de façon synchrone (WaitForCompletion) : exception
        // dans le navigateur (Hub web, 2026-12-09). Avant : la langue source.
        public static string Current => LocalizationSettings.HasSettings && LocalizationSettings.InitializationOperation.IsDone
                                        && LocalizationSettings.SelectedLocale != null
            ? LocalizationSettings.SelectedLocale.Identifier.Code
            : LocRules.Source;

        public static bool IsRtl => LocRules.IsRtl(Current);

        /// <summary>The current XP's language profile (default: every language, player's choice).</summary>
        public static LocProfile Profile => s_Profile;

        /// <summary>Codes of the project's locales, in project order.</summary>
        // Pas avant la fin de l'initialisation : AvailableLocales loguait « Locales PreloadOperation has not been
        // initialized » à chaque texte demandé au démarrage (messages des étapes table / colocalisation, 2026-12-16).
        public static IReadOnlyList<string> ProjectLanguages => LocalizationSettings.HasSettings
                                                                && LocalizationSettings.InitializationOperation.IsDone
            ? LocalizationSettings.AvailableLocales.Locales.Where(l => l != null).Select(l => l.Identifier.Code).ToList()
            : new List<string> { LocRules.Source };

        /// <summary>Languages the current XP offers (its sheet's list, else every project language), in project order.</summary>
        public static IReadOnlyList<string> Available => LocRules.Offered(ProjectLanguages, s_Profile.Languages.ToList());

        /// <summary>The language picker has something to offer: not forced, and more than one language.</summary>
        public static bool CanChoose => s_Profile.Mode != LanguageMode.Forced && Available.Count > 1;

        /// <summary>Une langue a déjà été choisie (par le joueur) sur cet appareil.</summary>
        public static bool HasSaved => PlayerPrefs.HasKey(PrefKey);

        /// <summary>Unity Localization is initialised (locales known): the start language can be chosen.</summary>
        public static bool IsInitialized => !LocalizationSettings.HasSettings || LocalizationSettings.InitializationOperation.IsDone;

        /// <summary>Applies an XP's language profile: offered languages, fallback chain, fonts. Tables reload along the new chain.</summary>
        public static void Configure(LocProfile profile)
        {
            Hook();
            s_Profile = profile ?? LocProfile.Default;
            LoadAll();
            Changed?.Invoke();
        }

        /// <summary>Fallback chain used for <paramref name="table"/>: the Kit's own texts only fall back on the source.</summary>
        public static IReadOnlyList<string> ChainFor(string table) => ChainFor(table, Current);

        static List<string> ChainFor(string table, string current)
        {
            var chain = table == KitTable
                ? LocRules.Chain(current, null, null, LocRules.Source)
                : LocRules.Chain(current, s_Profile.Fallback, s_Profile.Authored, LocRules.Source);
            if (!LocalizationSettings.HasSettings)
                return chain;
            var project = ProjectLanguages;
            return chain.Where(project.Contains).ToList();
        }

        /// <summary>Declares a table the XP uses, so it is loaded now and on every language change.</summary>
        public static void Require(string table)
        {
            Hook();
            s_Tables.Add(table);
            Load(table);
        }

        /// <summary>Selects <paramref name="code"/> if the project has it; <paramref name="remember"/> keeps it as the player's choice.</summary>
        public static void Set(string code) => Set(code, true);

        public static void Set(string code, bool remember)
        {
            Hook();
            if (!LocalizationSettings.HasSettings)
                return;
            // Même raison que Current : pas de lecture des langues avant la fin de l'initialisation, on la reprend après.
            if (!LocalizationSettings.InitializationOperation.IsDone)
            {
                LocalizationSettings.InitializationOperation.Completed += _ => Set(code, remember);
                return;
            }
            var locale = LocalizationSettings.AvailableLocales.Locales.FirstOrDefault(l => l != null && l.Identifier.Code == code);
            if (locale == null)
                return;
            if (remember)
                PlayerPrefs.SetString(PrefKey, code);
            if (LocalizationSettings.SelectedLocale != locale)
                LocalizationSettings.SelectedLocale = locale;
        }

        /// <summary>Selects the start language of the current profile (<see cref="LocRules.StartLanguage"/>); returns it.</summary>
        public static string ApplyStartLanguage()
        {
            Hook();
            if (!LocalizationSettings.HasSettings || !LocalizationSettings.InitializationOperation.IsDone)
                return Current;
            var code = LocRules.StartLanguage(s_Profile.Mode, PlayerPrefs.GetString(PrefKey, null), s_Profile.DefaultLanguage,
                SystemLanguage(), s_Profile.Authored, Available);
            if (code != Current)
                Set(code, false);
            return code;
        }

        static string SystemLanguage()
        {
            try { return new SystemLocaleSelector().GetStartupLocale(LocalizationSettings.AvailableLocales)?.Identifier.Code; }
            catch (Exception) { return null; }
        }

        /// <summary>The table is loaded for every language of its chain (a missing key is really missing, not still loading).</summary>
        public static bool IsLoaded(string table) => s_Catalog.Ready(ChainFor(table), table);

        /// <summary>
        /// The table is loaded for every language of its chain (asked for if not yet): its texts are final. True without
        /// Localization settings (nothing will ever load).
        /// </summary>
        public static bool IsReady(string table)
        {
            if (!LocalizationSettings.HasSettings)
                return true;
            Hook();
            if (!LocalizationSettings.InitializationOperation.IsDone)
                return false;
            if (s_Catalog.Ready(ChainFor(table), table))
                return true;
            Require(table);
            return false;
        }

        /// <summary>Text of <paramref name="key"/> along the fallback chain, holes filled; never null or empty.</summary>
        public static string Get(string table, string key, params (string name, object value)[] args)
        {
            Hook();
            var chain = ChainFor(table);
            if (!s_Catalog.Ready(chain, table))
                Require(table);
            var text = s_Catalog.Lookup(chain, table, key);
            if (args == null || args.Length == 0)
                return text;
            var dict = new Dictionary<string, object>(args.Length);
            foreach (var (n, v) in args)
                dict[n] = v;
            return LocRules.Fill(text, dict);
        }

        /// <summary>Font of the UI Toolkit panels in the current language: the XP's, else the language's, else null (theme).</summary>
        public static FontAsset UiFont => s_Profile.FontFor(Current)?.UiFont ?? Language(Current)?.UiFont;

        /// <summary>TextMeshPro font in the current language: the XP's, else the language's, else null (the text's own).</summary>
        public static TMP_FontAsset TmpFont => s_Profile.FontFor(Current)?.TmpFont ?? Language(Current)?.TmpFont;

        static KitLanguage Language(string code)
        {
            if (!LocalizationSettings.HasSettings)
                return null;
            var locale = LocalizationSettings.AvailableLocales.Locales.FirstOrDefault(l => l != null && l.Identifier.Code == code);
            return locale != null ? locale.Metadata.GetMetadata<KitLanguage>() : null;
        }

        /// <summary>Registers the project's languages (locales + metadata) and its source in <see cref="LocRules"/>.</summary>
        public static void RegisterLanguages()
        {
            if (!LocalizationSettings.HasSettings)
                return;
            var infos = new List<LanguageInfo>();
            foreach (var l in LocalizationSettings.AvailableLocales.Locales)
            {
                if (l == null)
                    continue;
                var code = l.Identifier.Code;
                var meta = l.Metadata.GetMetadata<KitLanguage>();
                infos.Add(meta != null
                    ? new LanguageInfo(code, meta.NativeName, meta.RightToLeft)
                    : new LanguageInfo(code, null, LocRules.IsRtl(code)));
            }
            var source = LocalizationSettings.ProjectLocale != null ? LocalizationSettings.ProjectLocale.Identifier.Code : null;
            LocRules.Register(infos, source);
        }

        static void Hook()
        {
            if (s_Hooked || !LocalizationSettings.HasSettings)
                return;
            s_Hooked = true;
            LocalizationSettings.SelectedLocaleChanged += _ => { LoadAll(); Changed?.Invoke(); };
            var init = LocalizationSettings.InitializationOperation;
            if (init.IsDone)
                Begin();
            else
                init.Completed += _ => Begin();
        }

        static void Begin()
        {
            RegisterLanguages();
            ApplyStartLanguage();
            LoadAll();
        }

        static void LoadAll()
        {
            foreach (var t in s_Tables.ToList())
                Load(t);
        }

        static void Load(string table)
        {
            if (!LocalizationSettings.HasSettings || !LocalizationSettings.InitializationOperation.IsDone)
                return;
            foreach (var code in ChainFor(table))
            {
                if (s_Catalog.Has(code, table) || !s_Loading.Add((code, table)))
                    continue;
                var locale = LocalizationSettings.AvailableLocales.GetLocale(code);
                if (locale == null)
                {
                    s_Loading.Remove((code, table));
                    continue;
                }
                var c = code;
                var op = LocalizationSettings.StringDatabase.GetTableAsync(table, locale);
                op.Completed += h =>
                {
                    s_Loading.Remove((c, table));
                    if (h.Status != UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationStatus.Succeeded || h.Result == null)
                    {
                        // Not cached: the next Get / language change tries again.
                        Debug.LogError($"KitLoc: table « {table} » ({c}) non chargée : {h.OperationException?.Message ?? "introuvable"}.");
                        return;
                    }
                    s_Catalog.Set(c, table, Read(h.Result));
                    Changed?.Invoke();
                };
            }
        }

        static Dictionary<string, string> Read(StringTable t)
        {
            var d = new Dictionary<string, string>();
            if (t == null)
                return d;
            foreach (var e in t.Values)
                if (e.SharedEntry != null)
                    d[e.SharedEntry.Key] = e.Value;
            return d;
        }

        /// <summary>Play mode without domain reload: start clean.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Catalog.Clear();
            s_Loading.Clear();
            s_Profile = LocProfile.Default;
            s_Hooked = false;
            Changed = null;
        }

        /// <summary>The Editor edited a table or a locale: forget loaded texts and reload.</summary>
        public static void Reload()
        {
            s_Catalog.Clear();
            s_Loading.Clear();
            RegisterLanguages();
            LoadAll();
            Changed?.Invoke();
        }
    }
}
