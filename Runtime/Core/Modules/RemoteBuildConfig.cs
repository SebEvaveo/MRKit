using System;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>
    /// Module Studio.RemoteBuild : section « Build sur le serveur » de l'onglet Build. Sans réglage sur la fiche (adresse,
    /// jeton, projet : par poste, dans les EditorPrefs). Dans Core car la fiche, qui la sérialise, existe aussi dans l'APK.
    /// </summary>
    [UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "GodMode.Kit.Core.Modules", sourceAssembly: "GodMode.Kit.Core")]
    [Serializable]
    public sealed class RemoteBuildConfig : ModuleConfig
    {
        public const string Id = "Studio.RemoteBuild";

        public override string ModuleId => Id;
        public override int CurrentVersion => 1;
        public override IMRModule CreateModule() => new PassiveModule(Id);
    }
}
