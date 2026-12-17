using System;
using System.Collections.Generic;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Où le scénario lit et écrit les clés d'état (<see cref="ContentKeys"/>). Vide et null veulent dire la même chose.
    /// </summary>
    public interface IContentState
    {
        string Get(string key);
        void Set(string key, string value);
        /// <summary>Horloge partagée en ms (celle de la session, sinon l'heure UTC du casque).</summary>
        long NowMs { get; }
        /// <summary>Une valeur a changé (clé, nouvelle valeur).</summary>
        event Action<string, string> Changed;
    }

    /// <summary>État en mémoire : solo, tests, couche locale du mode Libre.</summary>
    public sealed class MemoryContentState : IContentState
    {
        readonly Dictionary<string, string> m_Values = new Dictionary<string, string>();
        readonly Func<long> m_Clock;

        public MemoryContentState(Func<long> clock = null) =>
            m_Clock = clock ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

        public long NowMs => m_Clock();
        public event Action<string, string> Changed;
        public IEnumerable<KeyValuePair<string, string>> Entries => m_Values;

        public string Get(string key) => m_Values.TryGetValue(key, out var v) ? v : null;

        public void Set(string key, string value)
        {
            if (string.IsNullOrEmpty(value)) value = null;
            if (Get(key) == value) return;
            if (value == null) m_Values.Remove(key);
            else m_Values[key] = value;
            Changed?.Invoke(key, value);
        }

        internal void Clear() => m_Values.Clear();
    }

    /// <summary>
    /// Ce que voit un casque (spec §6) : en Présentation, l'état partagé ; en Libre, une vue locale partie de la vue
    /// partagée, jamais envoyée. La clé <see cref="ContentKeys.Mode"/> reste toujours partagée. Retour en Présentation :
    /// la vue locale est jetée. <see cref="Changed"/> ne signale que ce qui change pour ce casque.
    /// </summary>
    public sealed class ContentStateRouter : IContentState
    {
        readonly IContentState m_Shared;
        readonly MemoryContentState m_Local;
        bool m_Free;

        public ContentStateRouter(IContentState shared)
        {
            m_Shared = shared ?? throw new ArgumentNullException(nameof(shared));
            m_Local = new MemoryContentState(() => m_Shared.NowMs);
            m_Shared.Changed += OnShared;
            m_Free = m_Shared.Get(ContentKeys.Mode) == ContentKeys.ModeFree;
        }

        /// <summary>La vue partagée, quel que soit le mode (ce que montre le présentateur).</summary>
        public IContentState Shared => m_Shared;
        public bool IsFree => m_Free;
        public long NowMs => m_Shared.NowMs;
        public event Action<string, string> Changed;

        public string Get(string key) => m_Free && key != ContentKeys.Mode ? m_Local.Get(key) : m_Shared.Get(key);

        public void Set(string key, string value)
        {
            m_Seen.Add(key);
            if (m_Free && key != ContentKeys.Mode)
            {
                var before = m_Local.Get(key);
                m_Local.Set(key, value);
                var after = m_Local.Get(key);
                if (before != after) Changed?.Invoke(key, after);
                return;
            }
            m_Shared.Set(key, value);
        }

        void OnShared(string key, string value)
        {
            m_Seen.Add(key);
            if (key == ContentKeys.Mode)
            {
                var free = value == ContentKeys.ModeFree;
                if (free != m_Free) SwitchMode(free);
                Changed?.Invoke(key, value);
                return;
            }
            if (!m_Free) Changed?.Invoke(key, value);
        }

        /// <summary>Le partagé ne se lit qu'à travers ses clés connues : la couche locale part des clés déjà vues.</summary>
        readonly HashSet<string> m_Seen = new HashSet<string>();

        /// <summary>Clés à recopier en passant en Libre (celles du contenu : pas, zoom, états des entités…).</summary>
        public void Track(IEnumerable<string> keys)
        {
            foreach (var k in keys) m_Seen.Add(k);
        }

        void SwitchMode(bool free)
        {
            if (free)
            {
                m_Local.Clear();
                foreach (var k in m_Seen)
                    if (k != ContentKeys.Mode) m_Local.Set(k, m_Shared.Get(k));
                m_Free = true;
                return;
            }
            // Retour en Présentation : signaler ce qui diffère de la vue partagée, puis jeter la vue locale.
            var changed = new List<KeyValuePair<string, string>>();
            foreach (var k in m_Seen)
            {
                if (k == ContentKeys.Mode) continue;
                var shared = m_Shared.Get(k);
                if (m_Local.Get(k) != shared) changed.Add(new KeyValuePair<string, string>(k, shared));
            }
            m_Local.Clear();
            m_Free = false;
            foreach (var kv in changed) Changed?.Invoke(kv.Key, kv.Value);
        }
    }

    /// <summary>Lecture des conditions <c>if</c> (spec §4.6) sur l'état.</summary>
    public static class ContentConditions
    {
        public static bool IsKnown(string key) =>
            key == "step" || key == "focus" || key == "panel" || key == "mode" || key == "filter" || key == "quiz" || key == "card" ||
            key == "media" || key == "playing" || key == "line" || key == "zoom" || key == "role" || key == "lead" || (key != null && (key.StartsWith("state.") || key.StartsWith("global.")));

        /// <summary>Valeur courante d'une clé de condition ; <paramref name="role"/> pour « role ».</summary>
        public static string Read(IContentState state, string key, string role)
        {
            switch (key)
            {
                case "step": return state.Get(ContentKeys.Step);
                case "done": return state.Get(ContentKeys.Done);
                case "focus": return state.Get(ContentKeys.Focus);
                case "panel": return state.Get(ContentKeys.Panel);
                case "filter": return state.Get(ContentKeys.Filter);
                case "quiz": return state.Get(ContentKeys.Quiz);
                case "card": return state.Get(ContentKeys.Card);
                case "media": return state.Get(ContentKeys.Media);
                case "playing": return state.Get(ContentKeys.Playing);
                // Réplique en cours, vide quand plus personne ne parle (« line »: "" = attendre la fin de la voix).
                case "line": return state.Get(ContentKeys.Line);
                case "zoom": return state.Get(ContentKeys.Zoom);
                case "mode": return state.Get(ContentKeys.Mode) ?? ContentKeys.ModePresentation;
                case "role": return role;
                case "lead": return state.Get(ContentKeys.Lead) == "1" ? "1" : "0";
            }
            if (key.StartsWith("state.")) return state.Get(ContentKeys.State(key.Substring(6)));
            if (key.StartsWith("global.")) return state.Get(ContentKeys.Global(key.Substring(7)));
            return null;
        }

        public static bool Holds(ContentCondition c, IContentState state, string role)
        {
            if (c == null) return true;
            foreach (var kv in c.Checks)
            {
                var actual = Read(state, kv.Key, role) ?? "";
                var expected = kv.Value ?? "";
                // « !x » = différent de x ; « ! » seul = non vide.
                var negate = expected.StartsWith("!");
                if (negate) expected = expected.Substring(1);
                // « a|b » = l'une des valeurs (ex. plusieurs pas).
                var match = expected.IndexOf('|') < 0 ? actual == expected
                    : System.Array.IndexOf(expected.Split('|'), actual) >= 0;
                if (match == negate) return false;
            }
            return true;
        }
    }
}
