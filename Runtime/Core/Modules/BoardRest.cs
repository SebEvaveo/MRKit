using System;
using UnityEngine;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>
    /// Une maquette que plusieurs modules bougent : celui qui va la prendre (la plongée, <c>BoardDive</c>) demande aux
    /// autres (le zoom de la visite Plateau 3D) de la reposer tout de suite à sa place et de ne plus y toucher. Sans cela,
    /// un zoom qui se termine pendant la plongée ramenait la ville à sa taille de table : le joueur se retrouvait dans le vide.
    /// </summary>
    public static class BoardRest
    {
        /// <summary>La maquette donnée doit être au repos maintenant (pose exacte, sans animation).</summary>
        public static event Action<Transform> Requested;

        public static void Request(Transform content)
        {
            if (content != null) Requested?.Invoke(content);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => Requested = null;
    }
}
