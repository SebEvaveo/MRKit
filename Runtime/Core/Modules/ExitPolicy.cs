using System;
using System.Collections.Generic;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>
    /// Sorties autorisées par l'XP pour chaque étape. Le premier id passé à <see cref="Allow"/> est proposé en
    /// premier ; une étape sans entrée garde toutes ses sorties déclarées, dans leur ordre.
    /// </summary>
    public sealed class ExitPolicy
    {
        readonly Dictionary<string, string[]> m_Allowed = new Dictionary<string, string[]>();

        public void Allow(string stepId, params string[] exitIds)
        {
            if (string.IsNullOrEmpty(stepId)) throw new ArgumentException("Id d'étape vide.", nameof(stepId));
            m_Allowed[stepId] = exitIds ?? Array.Empty<string>();
        }

        public IReadOnlyList<string> AllowedFor(string stepId) =>
            stepId != null && m_Allowed.TryGetValue(stepId, out var ids) ? ids : Array.Empty<string>();
    }
}
