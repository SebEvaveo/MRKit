using System;
using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// Scan de pièce (plans, boîtes de mobilier, Space Setup de Meta) : <see cref="SandboxRoom"/>, posé par le module
    /// de table qui le lit. N'ajoute pas d'étape : la demande d'autorisation est celle de Platform.Meta.
    /// </summary>
    public sealed class SpaceModule : IMRModule
    {
        public const string ModuleId = "Space";

        public string Id => ModuleId;

        public void Install(MRContext ctx, ICollection<IStartupStep> steps) { }
    }

    /// <summary>Réglages du module Space (aucun pour l'instant).</summary>
    [UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "GodMode.Kit.Table", sourceAssembly: "GodMode.Kit.Space.Unity")]
    [Serializable]
    public sealed class SpaceConfig : ModuleConfig
    {
        public override string ModuleId => SpaceModule.ModuleId;
        public override int CurrentVersion => 1;
        public override IMRModule CreateModule() => new SpaceModule();
    }
}
