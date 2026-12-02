using System;
using System.Collections.Generic;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>
    /// Registre des services d'une expérience : chaque module y enregistre ce qu'il fournit, le contenu y demande ce
    /// dont il a besoin. Clé = type exact demandé (pas de recherche par interface parente).
    /// </summary>
    public sealed class MRContext
    {
        readonly Dictionary<Type, object> m_Services = new Dictionary<Type, object>();

        public void Register<T>(T service) where T : class
        {
            if (service == null) throw new ArgumentNullException(nameof(service));
            if (m_Services.ContainsKey(typeof(T)))
                throw new InvalidOperationException($"Service {typeof(T).Name} déjà enregistré : un seul module peut le fournir.");
            m_Services.Add(typeof(T), service);
        }

        public bool TryGet<T>(out T service) where T : class
        {
            service = m_Services.TryGetValue(typeof(T), out var found) ? (T)found : null;
            return service != null;
        }

        public T Get<T>() where T : class
        {
            if (TryGet<T>(out var service)) return service;
            throw new InvalidOperationException($"Service {typeof(T).Name} introuvable : aucun module ne l'a enregistré.");
        }
    }
}
