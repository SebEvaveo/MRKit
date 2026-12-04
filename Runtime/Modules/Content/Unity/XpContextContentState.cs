using System;
using System.Collections.Generic;
using Evaveo.MRKit.Flow;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// L'état partagé de la session (<see cref="XpContext"/>) vu comme un <see cref="IContentState"/> : lecture dans un
    /// miroir tenu par <see cref="XpContext.StateChanged"/>, écriture par <see cref="XpContext.Request"/> (l'hôte applique,
    /// seul s'applique ici). Le miroir prend l'écriture tout de suite : le scénario relit ce qu'il vient d'écrire.
    /// </summary>
    public sealed class XpContextContentState : IContentState, IDisposable
    {
        readonly XpContext m_Ctx;
        readonly Dictionary<string, string> m_Mirror = new Dictionary<string, string>();

        public XpContextContentState(XpContext ctx)
        {
            m_Ctx = ctx ?? throw new ArgumentNullException(nameof(ctx));
            if (ctx.SharedState != null)
                foreach (var kv in ctx.SharedState.Entries)
                    if (ContentKeys.IsContentKey(kv.Key)) Store(kv.Key, kv.Value);
            ctx.StateChanged += OnChanged;
        }

        public long NowMs => m_Ctx.SharedNowMs;
        public event Action<string, string> Changed;
        /// <summary>Clés du contenu connues (pour la vue locale du mode Libre).</summary>
        public IEnumerable<string> Keys => m_Mirror.Keys;

        public string Get(string key) => m_Mirror.TryGetValue(key, out var v) ? v : null;

        public void Set(string key, string value)
        {
            if (string.IsNullOrEmpty(value)) value = null;
            var changed = Get(key) != value;
            Store(key, value);
            if (changed) Changed?.Invoke(key, value);
            m_Ctx.Request(key, value ?? "");
        }

        void OnChanged(string key, string value)
        {
            if (!ContentKeys.IsContentKey(key)) return;
            if (string.IsNullOrEmpty(value)) value = null;
            if (Get(key) == value) return;
            Store(key, value);
            Changed?.Invoke(key, value);
        }

        void Store(string key, string value)
        {
            if (string.IsNullOrEmpty(value)) m_Mirror.Remove(key);
            else m_Mirror[key] = value;
        }

        public void Dispose() => m_Ctx.StateChanged -= OnChanged;
    }
}
