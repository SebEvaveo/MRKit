using System;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour
{
    [UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "GodMode.Behaviour", sourceAssembly: "GodMode.Behaviour")]
    [Serializable]
    public sealed class WanderStep : BehaviourStep
    {
        [Tooltip("Zone to wander in. Leave Name empty to wander around where the step started (Radius).")]
        public Target Area = new() { Kind = TargetKind.Zone };

        [Tooltip("Hop radius around the start point when no Area is set.")]
        [Min(0.01f)] public float Radius = 0.5f;

        [Min(0f)] public float MinSeconds = 3f;
        [Min(0f)] public float MaxSeconds = 8f;
        [Min(0f)] public float MinPause = 0.2f;
        [Min(0f)] public float MaxPause = 1f;
        [Min(0.01f)] public float SpeedFactor = 0.6f;
        [Min(0.001f)] public float Tolerance = 0.05f;

        public override void Enter(UnitContext unit)
        {
            unit.SpeedFactor = SpeedFactor;
            unit.StepDuration = Mathf.Lerp(MinSeconds, MaxSeconds, (float)unit.Rng.NextDouble());
            unit.PauseUntil = 0f;
            Hop(unit);
        }

        public override StepStatus Tick(UnitContext unit, float deltaTime)
        {
            if (unit.StepTime >= unit.StepDuration)
            {
                unit.Carry = unit.StepTime - unit.StepDuration;
                return StepStatus.Done;
            }

            if (unit.HasDestination)
            {
                var flat = unit.Position - unit.Destination;
                flat.y = 0f;
                if (flat.sqrMagnitude > Tolerance * Tolerance)
                    return StepStatus.Running;
                unit.StopMoving();
                unit.PauseUntil = unit.StepTime + Mathf.Lerp(MinPause, MaxPause, (float)unit.Rng.NextDouble());
            }

            if (unit.StepTime >= unit.PauseUntil)
                Hop(unit);
            return StepStatus.Running;
        }

        public override void Exit(UnitContext unit)
        {
            unit.StopMoving();
            unit.SpeedFactor = 1f;
        }

        void Hop(UnitContext unit)
        {
            unit.LegIndex++;
            bool found;
            Vector3 point;
            if (!string.IsNullOrEmpty(Area.Name))
                found = unit.World.TryResolve(Area, unit, unit.Rng, out point);
            else
                found = unit.World.TryRandomPointNear(unit.Origin, Radius, unit.Rng, out point);
            if (found)
                unit.MoveTo(point);
        }

        public override string Describe() =>
            string.IsNullOrEmpty(Area.Name) ? $"Errer (rayon {Radius:0.##}, {MinSeconds:0.#}–{MaxSeconds:0.#} s)"
                                            : $"Errer dans {Area} ({MinSeconds:0.#}–{MaxSeconds:0.#} s)";
    }
}
