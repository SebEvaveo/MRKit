using System.Collections.Generic;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>
    /// Un module du Kit : il enregistre ses services dans le contexte et ajoute ses étapes de démarrage.
    /// <c>Install</c> ne touche ni scène ni ressource (règle de contrat, plan 4).
    /// </summary>
    public interface IMRModule
    {
        string Id { get; }

        void Install(MRContext ctx, ICollection<IStartupStep> steps);
    }
}
