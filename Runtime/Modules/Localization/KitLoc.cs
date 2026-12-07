using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;

namespace Evaveo.MRKit.Localization
{
    /// <summary>
    /// The kit's language service over Unity Localization. Tables load asynchronously (WebGL cannot wait), so
    /// <see cref="Get"/> never blocks: until a table is loaded it answers the key, and <see cref="Changed"/> fires
    /// once it arrives — bound labels (<see cref="LocUi"/>) refresh then. Holes are filled by <see cref="LocRules.Fill"/>
    /// (named {food}), not by Smart Strings.
    /// </summary>
    public static class KitLoc
    {
        public const string PrefKey = "kit.lang";
        public const string KitTable = "Kit";

        static readonly LocCatalog s_Catalog = new();
        static readonly HashSet<string> s_Tables = new() { KitTable };
        static readonly HashSet<string> s_Warned = new();
        static readonly HashSet<(string, string)> s_Loading = new();
        static bool s_Hooked;

        /// <summary>Language changed, or a table finished loading: re-read texts.</summary>
        public static event Action Changed;

        public static string Current => LocalizationSettings.HasSettings && LocalizationSettings.SelectedLocale != null
            ? LocalizationSettings.SelectedLocale.Identifier.Code
            : LocRules.Source;

        public static bool IsRtl => LocRules.IsRtl(Current);

        /// <summary>Codes of the project's locales, in project order.</summary>
        public static IReadOnlyList<string> Available => LocalizationSettings.HasSettings
            ? LocalizationSettings.AvailableLocales.Locales.Select(l => l.Identifier.Code).ToList()
            : new List<string> { LocRules.Source };

        /// <summary>Declares a table the XP uses, so it is loaded now and on every language change.</summary>
        public static void Require(string table)
        {
            Hook();
            s_Tables.Add(table);
            Load(table);
        }

        /// <summary>Une langue a déjà été choisie (par le joueur ou une fiche) sur cet appareil.</summary>
        public static bool HasSaved => PlayerPrefs.HasKey(PrefKey);

        public static void Set(string code)
        {
            Hook();
            if (!LocalizationSettings.HasSettings)
                return;
            var locale = LocalizationSettings.AvailableLocales.Locales.FirstOrDefault(l => l.Identifier.Code == code);
            if (locale == null)
                return;
            PlayerPrefs.SetString(PrefKey, code);
            LocalizationSettings.SelectedLocale = locale;
        }

        /// <summary>The table is loaded for the source language (so a missing key is really missing, not still loading).</summary>
        public static bool IsLoaded(string table) => s_Catalog.Has(LocRules.Source, table);

        /// <summary>
        /// The table is loaded for the source and the current language (asked for if not yet): its texts are final. True
        /// without Localization settings (nothing will ever load).
        /// </summary>
        public static bool IsReady(string table)
        {
            if (!LocalizationSettings.HasSettings)
                return true;
            Hook();
            if (!LocalizationSettings.InitializationOperation.IsDone)
                return false;
            if (s_Catalog.Ready(Current, table))
                return true;
            Require(table);
            return false;
        }

        /// <summary>Text of <paramref name="key"/> in the current language, holes filled; never null or empty.</summary>
        public static string Get(string table, string key, params (string name, object value)[] args)
        {
            Hook();
            var lang = Current;
            if (!s_Catalog.Has(lang, table) || !s_Catalog.Has(LocRules.Source, table))
                Require(table);
            else if (!s_Catalog.Contains(table, key) && s_Warned.Add(table + "/" + key))
                Debug.LogWarning($"KitLoc: clé « {key} » absente de la table « {table} ».");
            var text = s_Catalog.Lookup(lang, table, key);
            if (args == null || args.Length == 0)
                return text;
            var dict = new Dictionary<string, object>(args.Length);
            foreach (var (n, v) in args)
                dict[n] = v;
            return LocRules.Fill(text, dict);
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
            var code = LocRules.Resolve(PlayerPrefs.GetString(PrefKey, null), Available);
            if (code != Current)
                Set(code);
            LoadAll();
        }

        static void LoadAll()
        {
            foreach (var t in s_Tables.ToList())
                Load(t);
        }

        static void Load(string table) => Load(table, new[] { LocRules.Source, Current }.Distinct());

        static void Load(string table, IEnumerable<string> codes)
        {
            if (!LocalizationSettings.HasSettings || !LocalizationSettings.InitializationOperation.IsDone)
                return;
            foreach (var code in codes)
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
                    // Nothing in the source language (an XP written in one language): its other languages are loaded
                    // too, so a text missing here falls back on the one that has it (LocCatalog.Lookup), never empty.
                    if (c == LocRules.Source && s_Catalog.IsEmpty(c, table))
                        Load(table, Available);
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
            s_Warned.Clear();
            s_Hooked = false;
            Changed = null;
        }

        /// <summary>The Editor edited a table: forget loaded texts and reload.</summary>
        public static void Reload()
        {
            s_Catalog.Clear();
            s_Loading.Clear();
            LoadAll();
            Changed?.Invoke();
        }
    }
}
