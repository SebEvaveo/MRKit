using System;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour
{
    public enum PatrolMode { Order, PingPong, Random }

    [UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "GodMode.Behaviour", sourceAssembly: "GodMode.Behaviour")]
    [Serializable]
    public sealed class PatrolStep : BehaviourStep
    {
        [Tooltip("PatrolRoute name, placed in the board prefab.")]
        public string Route;

        public PatrolMode Mode = PatrolMode.Order;

        [Tooltip("Laps before going on. 0 = forever. PingPong: one lap = there and back.")]
        [Min(0)] public int Laps;

        [Min(0.01f)] public float SpeedFactor = 1f;

        [Tooltip("Arrived at a point when closer than this (nav space, metres at village scale).")]
        [Min(0.001f)] public float Tolerance = 0.1f;

        public override void Enter(UnitContext unit)
        {
            unit.SpeedFactor = SpeedFactor;
            if (unit.World.TryGetRoute(Route, out var points) && points.Count > 0)
                unit.MoveTo(points[PointFor(unit, points.Count)]);
            else
                unit.StopMoving();
        }

        public override StepStatus Tick(UnitContext unit, float deltaTime)
        {
            if (!unit.HasDestination || !unit.World.TryGetRoute(Route, out var points) || points.Count == 0)
                return StepStatus.Failed;

            var flat = unit.Position - unit.Destination;
            flat.y = 0f;
            if (flat.sqrMagnitude > Tolerance * Tolerance)
                return StepStatus.Running;

            unit.LegIndex++;
            if (Laps > 0 && unit.LegIndex >= LegsPerLap(points.Count) * Laps)
            {
                unit.Carry = deltaTime;
                return StepStatus.Done;
            }
            unit.MoveTo(points[PointFor(unit, points.Count)]);
            return StepStatus.Running;
        }

        public override void Exit(UnitContext unit)
        {
            unit.StopMoving();
            unit.SpeedFactor = 1f;
        }

        int LegsPerLap(int count) => Mode == PatrolMode.PingPong ? Mathf.Max(1, 2 * (count - 1)) : count;

        int PointFor(UnitContext unit, int count)
        {
            if (count == 1)
                return 0;
            switch (Mode)
            {
                case PatrolMode.PingPong:
                    var period = 2 * (count - 1);
                    var k = unit.LegIndex % period;
                    return k < count ? k : period - k;
                case PatrolMode.Random:
                    return unit.Rng.Next(count);
                default:
                    return unit.LegIndex % count;
            }
        }

        public override string Describe() => $"Ronde '{Route}' ({Mode}, {(Laps == 0 ? "∞" : Laps + " tours")})";
    }
}
