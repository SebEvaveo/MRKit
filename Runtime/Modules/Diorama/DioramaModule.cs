using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Diorama
{
    /// <summary>Module Diorama : services et étapes de démarrage. <c>Install</c> ne touche ni scène ni ressource.</summary>
    public sealed class DioramaModule : IMRModule
    {
        public string Id => "Diorama";

        public void Install(MRContext ctx, ICollection<IStartupStep> steps)
        {
            // Enregistrer services et étapes ici.
        }
    }
}
