using System;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour
{
    public enum TargetKind
    {
        /// <summary>A WaypointMarker, by name.</summary>
        Point,
        /// <summary>A random point inside a SandboxZone, by Id.</summary>
        Zone,
        /// <summary>The zone the player assigned by dropping the unit in it.</summary>
        AssignedZone,
        /// <summary>The closest unit holding the item named here.</summary>
        CarrierOf,
        /// <summary>Another unit, by its BehaviourUnit name (Follow).</summary>
        Unit,
    }

    /// <summary>Where a step goes. Resolved at run time by <see cref="IUnitWorld"/>, never baked.</summary>
    [Serializable]
    public struct Target
    {
        public TargetKind Kind;

        [Tooltip("Point = WaypointMarker name, Zone = SandboxZone Id, CarrierOf = item Id. Unused for AssignedZone.")]
        public string Name;

        public override string ToString() => Kind == TargetKind.AssignedZone ? "zone assignée" : $"{Kind} '{Name}'";
    }
}
