using UnityEngine;

namespace Evaveo.MRKit.Behaviour
{
    /// <summary>
    /// Moves a unit along its path corners. Pure: the caller owns time, speed and the per-frame
    /// path budget (path queries are the expensive part, so they are rationed across units).
    /// </summary>
    public static class UnitMover
    {
        /// <param name="pathBudget">Path queries still allowed this frame; decremented when one is used.</param>
        public static void Advance(UnitContext unit, IPathProvider paths, float baseSpeed, float deltaTime, ref int pathBudget)
        {
            if (!unit.HasDestination)
                return;

            if (unit.PathPending)
            {
                if (pathBudget <= 0)
                    return;   // Try again next frame; the unit simply waits in place.
                pathBudget--;
                unit.PathPending = false;
                if (!paths.TryGetPath(unit.Position, unit.Destination, unit.Corners) || unit.Corners.Count == 0)
                {
                    unit.Corners.Clear();
                    unit.StopMoving();
                    return;
                }
                unit.Destination = unit.Corners[^1];   // Real reachable end, so arrival is reachable.
                // The first corner is the unit's own spot on the walkable mesh: skipped when it is already
                // there, walked to when it is not (just put down off the mesh) instead of jumping onto it.
                var startsHere = unit.Corners.Count > 1 && (unit.Corners[0] - unit.Position).sqrMagnitude < 1e-4f;
                unit.CornerIndex = startsHere ? 1 : 0;
            }

            var remaining = baseSpeed * unit.SpeedFactor * deltaTime;
            while (remaining > 0f && unit.CornerIndex < unit.Corners.Count)
            {
                var corner = unit.Corners[unit.CornerIndex];
                var toCorner = corner - unit.Position;
                var distance = toCorner.magnitude;

                var flat = new Vector3(toCorner.x, 0f, toCorner.z);
                if (flat.sqrMagnitude > 1e-10f)
                    unit.Facing = flat.normalized;

                if (distance <= remaining)
                {
                    unit.Position = corner;
                    remaining -= distance;
                    unit.CornerIndex++;
                }
                else
                {
                    unit.Position += toCorner / distance * remaining;
                    remaining = 0f;
                }
            }
        }
    }
}
