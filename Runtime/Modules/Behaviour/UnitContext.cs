using UnityEngine;

namespace Evaveo.MRKit.Behaviour
{
    /// <summary>
    /// Run-time state of one unit, written by the runner and the steps, read by the mover.
    /// Positions are board-local. The mover (lot 2) moves <see cref="Position"/> toward
    /// <see cref="Destination"/> while <see cref="HasDestination"/> is set, at base speed x
    /// <see cref="SpeedFactor"/>.
    /// </summary>
    public sealed class UnitContext
    {
        public IUnitWorld World;
        public uint Seed;

        public Vector3 Position;
        public Vector3 Destination;
        public bool HasDestination;
        public float SpeedFactor = 1f;

        /// <summary>Where the current step started (Wander radius centre, lot 3 resume point).</summary>
        public Vector3 Origin;

        /// <summary>Horizontal facing, written by the mover.</summary>
        public Vector3 Facing = Vector3.forward;

        /// <summary>Segment inside a multi-leg step (Patrol point, Wander hop).</summary>
        public int LegIndex;

        /// <summary>Wander: step time at which the current pause ends.</summary>
        public float PauseUntil;

        /// <summary>Animator trigger to fire once, consumed by the presenter. Null = none.</summary>
        public string AnimTrigger;

        /// <summary>Animator bool held true while a zone job runs (set by the world from the zone's data, cleared by WorkStep). Null = none.</summary>
        public string WorkAnim;

        // Path state, owned by UnitMover.
        public readonly System.Collections.Generic.List<Vector3> Corners = new();
        public int CornerIndex;
        public bool PathPending;

        /// <summary>Running interrupt (index in Profile.Interrupts), -1 = none.</summary>
        public int InterruptIndex = -1;

        public string AssignedZone;

        public int StepIndex;
        public float StepTime;
        public float StepDuration;
        public bool Stopped;

        /// <summary>Time left over when a step finished mid-tick; consumed by the next step so timing is frame-rate independent.</summary>
        public float Carry;

        /// <summary>Set by a step to jump instead of going to the next one. -1 = none.</summary>
        public int JumpTo = -1;

        /// <summary>Seeded per step entry, so every headset draws the same values. Null = step not entered yet.</summary>
        public System.Random Rng;

        /// <summary>Number of step entries since spawn; part of the RNG seed.</summary>
        public int EntryCount;

        public void MoveTo(Vector3 destination)
        {
            if (!HasDestination || (destination - Destination).sqrMagnitude > 1e-8f)
                PathPending = true;
            Destination = destination;
            HasDestination = true;
        }

        public void StopMoving() => HasDestination = false;
    }
}
