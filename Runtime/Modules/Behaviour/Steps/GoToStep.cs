using System;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour
{
    [UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "GodMode.Behaviour", sourceAssembly: "GodMode.Behaviour")]
    [Serializable]
    public sealed class GoToStep : BehaviourStep
    {
        public Target Target;

        [Tooltip("Multiplier on the unit's base speed.")]
        [Min(0.01f)] public float SpeedFactor = 1f;

        [Tooltip("Arrived when closer than this, metres (board-local, horizontal plane).")]
        [Min(0.001f)] public float Tolerance = 0.01f;

        public override void Enter(UnitContext unit)
        {
            unit.SpeedFactor = SpeedFactor;
            if (unit.World.TryResolve(Target, unit, unit.Rng, out var destination))
                unit.MoveTo(destination);
            else
                unit.StopMoving();
        }

        public override StepStatus Tick(UnitContext unit, float deltaTime)
        {
            if (!unit.HasDestination)
                return StepStatus.Failed;
            // Board horizontal plane (XZ) only: the mover walks the NavMesh at a different Y than the marker.
            var dx = unit.Position.x - unit.Destination.x;
            var dz = unit.Position.z - unit.Destination.z;
            var arrived = dx * dx + dz * dz <= Tolerance * Tolerance;
            return arrived ? StepStatus.Done : StepStatus.Running;
        }

        public override void Exit(UnitContext unit)
        {
            unit.StopMoving();
            unit.SpeedFactor = 1f;
        }

        public override string Describe() => $"Aller à {Target}";
    }
}
