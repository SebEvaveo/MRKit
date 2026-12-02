using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour
{
    /// <summary>What the engine asks the game. All positions are nav space. Faked in tests.</summary>
    public interface IUnitWorld
    {
        /// <summary>Position for the target, or false if it does not exist right now.</summary>
        bool TryResolve(in Target target, UnitContext unit, System.Random rng, out Vector3 position);

        /// <summary>Whether the unit holds that item (tool or carried).</summary>
        bool Has(UnitContext unit, string itemId);

        /// <summary>Ordered points of a PatrolRoute, by name.</summary>
        bool TryGetRoute(string name, out IReadOnlyList<Vector3> points);

        /// <summary>Current position of a moving target (Unit, CarrierOf). Re-read every tick.</summary>
        bool TryGetUnitPosition(in Target target, UnitContext self, out Vector3 position);

        /// <summary>A walkable point within radius of center.</summary>
        bool TryRandomPointNear(Vector3 center, float radius, System.Random rng, out Vector3 position);

        /// <summary>Closest threat (a player's hand) within radius, if any.</summary>
        bool TryGetThreat(Vector3 position, float radius, out Vector3 threat);

        // ---- Zone job (WorkStep). The zone is unit.AssignedZone; its recipe comes from the zone's data.

        /// <summary>Takes one input from the zone's stock and starts the job. False = nothing to do (no zone, no input, output full).</summary>
        bool TryStartWork(UnitContext unit, out float seconds);

        /// <summary>Job progress 0..1, for the status label.</summary>
        void SetWorkProgress(UnitContext unit, float progress);

        /// <summary>Job done: the output lands in the zone's output stock.</summary>
        void FinishWork(UnitContext unit);

        /// <summary>Job interrupted (unit picked up, profile restarted): the input goes back to the stock.</summary>
        void AbortWork(UnitContext unit);

        // ---- Haul (TransportStep): an output stock to an input stock, chosen from the zones' data.

        /// <summary>Picks and reserves an item to haul (needs free hands). False = nothing to carry right now.</summary>
        bool TryPlanHaul(UnitContext unit);

        /// <summary>Where the reserved item lies now. False = it is gone (someone took it).</summary>
        bool TryGetHaulPickup(UnitContext unit, out Vector3 position);

        /// <summary>Takes the reserved item into the unit's hands; gives the delivery point.</summary>
        bool TryPickUp(UnitContext unit, out Vector3 destination);

        /// <summary>Puts the carried item down in the destination zone. False = it is no longer carried.</summary>
        bool DropOff(UnitContext unit);

        /// <summary>Forgets the plan (reservation released); an item still in the hands stays there.</summary>
        void CancelHaul(UnitContext unit);
    }
}
