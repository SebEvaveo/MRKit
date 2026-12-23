using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Diorama
{
    /// <summary>Module Diorama : services et étapes de démarrage. <c>Install</c> ne pose que <see cref="OrbitShare"/>.</summary>
    public sealed class DioramaModule : IMRModule
    {
        public string Id => "Diorama";

        public void Install(MRContext ctx, ICollection<IStartupStep> steps)
        {
            // Astres au même endroit sur tous les casques d'une partie. Session lue au premier pas : le module Net peut être
            // installé après celui-ci.
            if (ctx != null && ctx.TryGet<MRHost>(out var host) && host.Root != null)
                host.Ensure<OrbitShare>().Bind(ctx);
        }
    }
}
