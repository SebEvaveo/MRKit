using System;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour
{
    [UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "GodMode.Behaviour", sourceAssembly: "GodMode.Behaviour")]
    [Serializable]
    public sealed class FollowStep : BehaviourStep
    {
        [Tooltip("Unit (by name) or CarrierOf (item Id) to follow.")]
        public Target Target = new() { Kind = TargetKind.Unit };

        [Tooltip("Stays this far behind the target.")]
        [Min(0f)] public float Distance = 0.5f;

        [Tooltip("Re-aims only when the goal moved more than this since the last aim.")]
        [Min(0.001f)] public float Repath = 0.2f;

        [Min(0f)] public float MinSeconds = 5f;
        [Min(0f)] public float MaxSeconds = 10f;
        [Min(0.01f)] public float SpeedFactor = 1.1f;

        public override void Enter(UnitContext unit)
        {
            unit.SpeedFactor = SpeedFactor;
            unit.StepDuration = Mathf.Lerp(MinSeconds, MaxSeconds, (float)unit.Rng.NextDouble());
        }

        public override StepStatus Tick(UnitContext unit, float deltaTime)
        {
            if (!unit.World.TryGetUnitPosition(Target, unit, out var target))
                return StepStatus.Failed;
            if (unit.StepTime >= unit.StepDuration)
            {
                unit.Carry = unit.StepTime - unit.StepDuration;
                return StepStatus.Done;
            }

            var away = unit.Position - target;
            away.y = 0f;
            var goal = away.sqrMagnitude > 1e-8f ? target + away.normalized * Distance : target;
            // Horizontal only: the mover rewrites Destination.y to the navmesh height.
            var moved = goal - unit.Destination;
            moved.y = 0f;
            if (!unit.HasDestination || moved.sqrMagnitude > Repath * Repath)
                unit.MoveTo(goal);
            return StepStatus.Running;
        }

        public override void Exit(UnitContext unit)
        {
            unit.StopMoving();
            unit.SpeedFactor = 1f;
        }

        public override string Describe() => $"Suivre {Target} à {Distance:0.##}";
    }
}
