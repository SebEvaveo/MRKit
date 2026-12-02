namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>Indications pour le module d'occlusion, posées par d'autres modules sans le référencer.</summary>
    public static class OcclusionHints
    {
        /// <summary>Retirer les mains réelles de la profondeur d'environnement (les mains physiques les remplacent).</summary>
        public static bool HandRemoval { get; set; }
    }
}
