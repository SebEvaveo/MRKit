using System;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;

namespace Evaveo.MRKit.Localization
{
    /// <summary><see cref="ITextSource"/> du module de langues : <see cref="KitLoc"/> et <see cref="ArabicShaper"/>.</summary>
    public sealed class KitTextSource : ITextSource, ILanguageSource, ILanguageChoice
    {
        public string Language => KitLoc.Current;

        public bool CanChoose => KitLoc.CanChoose;
        public System.Collections.Generic.IReadOnlyList<string> Languages => KitLoc.Available;
        public string NativeName(string code) => LocRules.NativeName(code);
        public void Choose(string code) => KitLoc.Set(code);

        public bool IsRtl => KitLoc.IsRtl;

        public string Get(string table, string key, string fallback)
        {
            var text = KitLoc.Get(table, key);
            return string.IsNullOrEmpty(text) || text == key ? fallback : text;
        }

        public string ForTmp(string text) => ArabicShaper.ForTmp(text);

        public bool IsReady(string table) => KitLoc.IsReady(table);

        public event Action Changed
        {
            add => KitLoc.Changed += value;
            remove => KitLoc.Changed -= value;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install() => TextSources.Current = new KitTextSource();

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        static void InstallInEditor() => TextSources.Current = new KitTextSource();
#endif
    }
}
