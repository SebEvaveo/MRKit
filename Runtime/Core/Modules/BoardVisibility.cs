using System;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>
    /// Plateau retenu caché pendant le démarrage (ex. tant que le visiteur n'a pas choisi son rôle) : posé par
    /// l'amorce de l'XP, respecté par le module qui fait apparaître le plateau (Placement.Table).
    /// </summary>
    public static class BoardVisibility
    {
        /// <summary>Vrai : le plateau reste caché, même posé.</summary>
        public static bool Held { get; private set; }

        public static event Action Changed;

        public static void Hold(bool held)
        {
            if (Held == held) return;
            Held = held;
            Changed?.Invoke();
        }
    }
}
