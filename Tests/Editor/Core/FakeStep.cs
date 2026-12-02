using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Core.Tests
{
    /// <summary>Étape de démarrage factice pour les tests du pipeline et de la barre d'état.</summary>
    sealed class FakeStep : IStartupStep
    {
        public FakeStep(string id, StartupPhase phase, params string[] exits)
        {
            Id = id;
            Phase = phase;
            Exits = exits.Select(e => new StepExit(e, e.ToUpperInvariant())).ToList();
        }

        public string Id { get; }
        public StartupPhase Phase { get; }
        public IReadOnlyList<StepExit> Exits { get; }
        public StepHandle Handle;
        public int Begun;
        public readonly List<string> Taken = new List<string>();

        public void Begin(StepHandle handle)
        {
            Handle = handle;
            Begun++;
        }

        public void Tick(float dt) { }

        public void TakeExit(string exitId) => Taken.Add(exitId);
    }
}
