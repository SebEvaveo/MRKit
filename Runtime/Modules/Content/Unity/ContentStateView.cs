using System;
using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Système States (spec §5) : chaque <c>s.&lt;entité&gt;</c> et <c>g.&lt;nom&gt;</c> de l'état est appliqué aux
    /// <see cref="StateTarget"/> de la maquette (sur l'ancrage de l'entité, ou désignés par leur nom d'état global).
    /// </summary>
    public sealed class ContentStateView : IDisposable
    {
        readonly ContentRuntime m_Runtime;
        readonly Dictionary<string, List<StateTarget>> m_ByKey = new Dictionary<string, List<StateTarget>>();

        public ContentStateView(ContentRuntime runtime, Transform board, List<string> problems)
        {
            m_Runtime = runtime;
            foreach (var e in runtime.Document.AllEntities)
            {
                if (e.StateValues.Count == 0) continue;
                var anchor = runtime.Anchor(e.Id);
                var target = anchor != null ? anchor.GetComponent<StateTarget>() : null;
                if (target == null)
                {
                    problems.Add($"{e.Id} : états sans StateTarget sur l'ancrage (rien ne changera à l'écran).");
                    continue;
                }
                Add(ContentKeys.State(e.Id), target);
            }
            if (board != null)
                foreach (var t in board.GetComponentsInChildren<StateTarget>(true))
                    if (!string.IsNullOrEmpty(t.Global)) Add(ContentKeys.Global(t.Global), t);
            foreach (var key in new List<string>(m_ByKey.Keys)) Apply(key);
            m_Runtime.Changed += OnChanged;
        }

        void Add(string key, StateTarget target)
        {
            if (!m_ByKey.TryGetValue(key, out var list)) m_ByKey[key] = list = new List<StateTarget>();
            if (!list.Contains(target)) list.Add(target);
        }

        void OnChanged(string key, string value)
        {
            if (m_ByKey.ContainsKey(key)) Apply(key);
        }

        void Apply(string key)
        {
            var value = m_Runtime.State.Get(key);
            foreach (var t in m_ByKey[key])
                if (t != null) t.Apply(value);
        }

        public void Dispose() => m_Runtime.Changed -= OnChanged;
    }
}
