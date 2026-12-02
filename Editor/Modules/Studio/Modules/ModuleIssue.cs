namespace Evaveo.MRKit.Editor
{
    /// <summary>État d'un module actif de la fiche, pour la pastille de l'onglet Modules (gravité : <c>XpModules.Worst</c>).</summary>
    public enum ModuleIssueKind { Ready, MissingSetting, ExitToChoose, MissingPackage, UpgradeAvailable }

    /// <summary>Un constat de <see cref="XpModules.Diagnose"/> sur un module.</summary>
    public struct ModuleIssue
    {
        public string ModuleId;
        public ModuleIssueKind Kind;
        public string Message;

        public ModuleIssue(string moduleId, ModuleIssueKind kind, string message)
        {
            ModuleId = moduleId;
            Kind = kind;
            Message = message;
        }

        public override string ToString() => $"{ModuleId} | {Kind} | {Message}";
    }
}
