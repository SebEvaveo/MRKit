using System.Collections.Generic;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>Module sans étape ni service : ses réglages sont lus ailleurs (build, éclairage, VR).</summary>
    public sealed class PassiveModule : IMRModule
    {
        public PassiveModule(string id) => Id = id;

        public string Id { get; }

        public void Install(MRContext ctx, ICollection<IStartupStep> steps) { }
    }
}
