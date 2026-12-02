using System;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour
{
    /// <summary>
    /// Does the assigned zone's job once: walks into the zone, takes an input from its stock, works
    /// for the time the zone's data says, then drops the output in the zone. Fails when there is no
    /// assigned zone, no input left, or the output stock is full (route it with OnFail).
    /// </summary>
    [UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "GodMode.Behaviour", sourceAssembly: "GodMode.Behaviour")]
    [Serializable]
    public sealed class WorkStep : BehaviourStep
    {
        const int k_Failed = -1;
        const int k_Walking = 0;
        const int k_Working = 1;
        const int k_Done = 2;

        [Tooltip("Animator trigger fired when the work starts. Empty = none.")]
        public string Trigger;

        [Tooltip("Arrived when closer than this, metres (board-local, horizontal plane).")]
        [Min(0.001f)] public float Tolerance = 0.01f;

        public override void Enter(UnitContext unit)
        {
            var target = new Target { Kind = TargetKind.AssignedZone };
            if (unit.World.TryResolve(target, unit, unit.Rng, out var spot))
            {
                unit.LegIndex = k_Walking;
                unit.MoveTo(spot);
            }
            else
            {
                unit.LegIndex = k_Failed;
                unit.StopMoving();
            }
        }

        public override StepStatus Tick(UnitContext unit, float deltaTime)
        {
            switch (unit.LegIndex)
            {
                case k_Walking:
                {
                    if (!unit.HasDestination)
                        return StepStatus.Failed;
                    var dx = unit.Position.x - unit.Destination.x;
                    var dz = unit.Position.z - unit.Destination.z;
                    if (dx * dx + dz * dz > Tolerance * Tolerance)
                        return StepStatus.Running;

                    if (!unit.World.TryStartWork(unit, out var seconds))
                        return StepStatus.Failed;
                    unit.StopMoving();
                    unit.LegIndex = k_Working;
                    unit.PauseUntil = unit.StepTime;   // Work start (PauseUntil is only Wander's otherwise).
                    unit.StepDuration = unit.StepTime + Mathf.Max(0.01f, seconds);
                    if (!string.IsNullOrEmpty(Trigger))
                        unit.AnimTrigger = Trigger;
                    return StepStatus.Running;
                }
                case k_Working:
                {
                    if (unit.StepTime < unit.StepDuration)
                    {
                        unit.World.SetWorkProgress(unit, (unit.StepTime - unit.PauseUntil) / (unit.StepDuration - unit.PauseUntil));
                        return StepStatus.Running;
                    }
                    unit.Carry = unit.StepTime - unit.StepDuration;
                    unit.WorkAnim = null;
                    unit.World.FinishWork(unit);
                    unit.LegIndex = k_Done;
                    return StepStatus.Done;
                }
                default:
                    return StepStatus.Failed;
            }
        }

        public override void Exit(UnitContext unit)
        {
            unit.WorkAnim = null;
            if (unit.LegIndex == k_Working)
                unit.World.AbortWork(unit);
            unit.StopMoving();
        }

        public override string Describe() => "Travailler dans la zone assignée";
    }
}
