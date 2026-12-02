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
    }
}
