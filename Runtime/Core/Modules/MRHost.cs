using System;
using UnityEngine;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>
    /// Service posé par le point d'entrée de l'XP : l'objet qui porte les composants des modules, et la fonction qui
    /// traduit une clé de texte du Kit.
    /// </summary>
    public sealed class MRHost
    {
        public GameObject Root;
        public Func<string, string> Text;

        /// <summary>
        /// Composant <typeparamref name="T"/> de <see cref="Root"/> : celui qui y est déjà, sinon un nouveau. Seul moyen
        /// pour un module de poser un composant : un <c>Install</c> rejoué ne duplique rien.
        /// </summary>
        public T Ensure<T>() where T : Component
        {
            if (Root == null) throw new InvalidOperationException("MRHost.Root manquant : le point d'entrée doit le poser.");
            return Root.TryGetComponent<T>(out var found) ? found : Root.AddComponent<T>();
        }
    }
}
