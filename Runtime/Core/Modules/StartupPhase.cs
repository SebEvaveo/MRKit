namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>Ordre des étapes de démarrage : par phase, puis par ordre d'apparition.</summary>
    public enum StartupPhase
    {
        Permissions = 0,
        Space = 1,
        Session = 2,
        Placement = 3,
        Content = 4,
    }

    /// <summary>Une sortie qu'une étape sait prendre (ex. « Réessayer », « Continuer seul »).</summary>
    public readonly struct StepExit
    {
        /// <summary>Sortie « retour » : le pipeline recommence l'étape précédente.</summary>
        public const string Back = "back";

        public StepExit(string id, string label)
        {
            Id = id;
            Label = label;
        }

        public string Id { get; }

        public string Label { get; }
    }
}
