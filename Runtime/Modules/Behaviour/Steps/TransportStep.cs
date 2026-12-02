using System;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour
{
    /// <summary>
    /// Hauls one item by itself: picks an item lying in some zone's output stock that another zone
    /// takes as input (wheat: Champ -> Marché), carries it there and puts it down. Everything comes
    /// from the zones' data. Fails when there is nothing to carry (route it with OnFail).
    /// </summary>
    [UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "GodMode.Behaviour", sourceAssembly: "GodMode.Behaviour")]
    [Serializable]
    public sealed class TransportStep : BehaviourStep
    {
        const int k_Failed = -1;
        const int k_ToPickup = 0;
        const int k_ToDropOff = 1;
        const int k_Done = 2;

        [Min(0.001f)] public float Tolerance = 0.01f;

        [Tooltip("The item moved (picked up by hand and put down elsewhere): head for its new spot only past this distance. Recomputing every frame would keep resetting the path's real end.")]
        [Min(0.001f)] public float RetargetDistance = 0.05f;

        public override void Enter(UnitContext unit)
        {
            unit.StopMoving();
            if (unit.World.TryPlanHaul(unit) && unit.World.TryGetHaulPickup(unit, out var pickup))
            {
                unit.LegIndex = k_ToPickup;
                unit.Origin = pickup;   // Where we are heading (Origin is otherwise only Wander's).
                unit.MoveTo(pickup);
            }
            else
                unit.LegIndex = k_Failed;
        }

        public override StepStatus Tick(UnitContext unit, float deltaTime)
        {
            switch (unit.LegIndex)
            {
                case k_ToPickup:
                {
                    if (!unit.World.TryGetHaulPickup(unit, out var pickup))
                        return StepStatus.Failed;   // Taken by someone else on the way.
                    var moved = pickup - unit.Origin;
                    moved.y = 0f;
                    if (moved.sqrMagnitude > RetargetDistance * RetargetDistance)
                    {
                        unit.Origin = pickup;
                        unit.MoveTo(pickup);
                    }
                    if (!Arrived(unit))
                        return StepStatus.Running;
                    if (!unit.World.TryPickUp(unit, out var destination))
                        return StepStatus.Failed;
                    unit.LegIndex = k_ToDropOff;
                    unit.MoveTo(destination);
                    return StepStatus.Running;
                }
                case k_ToDropOff:
                {
                    if (!unit.HasDestination)
                        return StepStatus.Failed;
                    if (!Arrived(unit))
                        return StepStatus.Running;
                    if (!unit.World.DropOff(unit))
                        return StepStatus.Failed;   // Taken back out of its hands.
                    unit.LegIndex = k_Done;
                    return StepStatus.Done;
                }
                default:
                    return StepStatus.Failed;
            }
        }

        public override void Exit(UnitContext unit)
        {
            if (unit.LegIndex != k_Done)
                unit.World.CancelHaul(unit);
            unit.StopMoving();
        }

        bool Arrived(UnitContext unit)
        {
            var dx = unit.Position.x - unit.Destination.x;
            var dz = unit.Position.z - unit.Destination.z;
            return dx * dx + dz * dz <= Tolerance * Tolerance;
        }

        public override string Describe() => "Transporter (sortie d'une zone → entrée d'une autre)";
    }
}
