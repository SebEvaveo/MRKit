using System;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour
{
    [UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "GodMode.Behaviour", sourceAssembly: "GodMode.Behaviour")]
    [Serializable]
    public sealed class FleeStep : BehaviourStep
    {
        [Tooltip("A hand closer than this makes the unit run (nav metres).")]
        [Min(0.01f)] public float Radius = 0.3f;

        [Tooltip("How far it runs from the hand.")]
        [Min(0.01f)] public float FleeDistance = 1f;

        [Min(0.01f)] public float SpeedFactor = 2f;

        [Tooltip("Re-aims only when the flee goal moved more than this (horizontal) since the last aim, or after a finished dash.")]
        [Min(0.001f)] public float Repath = 0.2f;

        public override bool WantsInterrupt(UnitContext unit) =>
            unit.World.TryGetThreat(unit.Position, Radius, out _);

        public override StepStatus Tick(UnitContext unit, float deltaTime)
        {
            if (!unit.World.TryGetThreat(unit.Position, Radius, out var threat))
            {
                if (unit.HasDestination)
                {
                    var flat = unit.Position - unit.Destination;
                    flat.y = 0f;
                    if (flat.sqrMagnitude > 1e-4f)
                        return StepStatus.Running;   // Finish the dash.
                }
                unit.Carry = deltaTime;
                return StepStatus.Done;
            }

            unit.SpeedFactor = SpeedFactor;
            var away = unit.Position - threat;
            away.y = 0f;
            if (away.sqrMagnitude < 1e-8f)
                away = new Vector3((float)unit.Rng.NextDouble() - 0.5f, 0f, (float)unit.Rng.NextDouble() - 0.5f);
            var goal = unit.Position + away.normalized * FleeDistance;
            if (NeedsAim(unit, goal))
                unit.MoveTo(goal);
            return StepStatus.Running;
        }

        bool NeedsAim(UnitContext unit, Vector3 goal)
        {
            if (!unit.HasDestination)
                return true;
            var arrived = unit.Position - unit.Destination;
            arrived.y = 0f;
            if (arrived.sqrMagnitude <= 1e-4f)
                return true;   // Dash finished, hand still there.
            var moved = goal - unit.Destination;
            moved.y = 0f;
            return moved.sqrMagnitude > Repath * Repath;
        }

        public override void Exit(UnitContext unit)
        {
            unit.StopMoving();
            unit.SpeedFactor = 1f;
        }

        public override string Describe() => $"Fuir la main (< {Radius:0.##})";
    }
}
