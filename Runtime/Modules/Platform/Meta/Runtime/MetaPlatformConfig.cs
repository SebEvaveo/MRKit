using System;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Platform.Meta
{
    /// <summary>Réglages du module Platform.Meta (aucun pour l'instant : sa présence suffit).</summary>
    [UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "GodMode.Kit.Platform.Meta", sourceAssembly: "GodMode.Kit.Platform.Meta")]
    [Serializable]
    public sealed class MetaPlatformConfig : ModuleConfig
    {
        public override string ModuleId => MetaPlatformModule.ModuleId;
        public override int CurrentVersion => 1;
        public override IMRModule CreateModule() => new MetaPlatformModule();
    }
}
