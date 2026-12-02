using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour.Tests
{
    sealed class FakePaths : IPathProvider
    {
        public int Calls;
        public Vector3? Unreachable;
        public Vector3? StartOnMesh;   // Where the mesh puts the unit's own start (put down off the mesh).
        public float ProjectY;   // Simulates the NavMesh surface height.

        public bool TryGetPath(Vector3 from, Vector3 to, List<Vector3> corners)
        {
            Calls++;
            corners.Clear();
            if (Unreachable.HasValue && (Unreachable.Value - to).sqrMagnitude < 1e-6f)
                return false;
            corners.Add(StartOnMesh ?? from);
            corners.Add(new Vector3(to.x, ProjectY, to.z));
            return true;
        }
    }
}
