using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Showcase
{
    /// <summary>Module Showcase : services et étapes de démarrage. <c>Install</c> ne touche ni scène ni ressource.</summary>
    public sealed class ShowcaseModule : IMRModule
    {
        public string Id => "Showcase";

        public void Install(MRContext ctx, ICollection<IStartupStep> steps)
        {
            // Enregistrer services et étapes ici.
        }
    }
}
