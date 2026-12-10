namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>
    /// Étape de démarrage qui attend un geste de l'utilisateur (pas un blocage) : tant que <see cref="WaitsForUser"/>
    /// est vrai, <see cref="StartupPipeline"/> ne propose pas ses sorties au bout du délai de blocage.
    /// </summary>
    public interface IWaitsForUser
    {
        bool WaitsForUser { get; }
    }
}
