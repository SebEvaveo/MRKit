using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour
{
    /// <summary>Path queries in nav space. Implemented on the board NavMesh by the XP, faked in tests.</summary>
    public interface IPathProvider
    {
        /// <summary>
        /// Fills corners from start to the reachable end (projected on the walkable surface).
        /// False when no path exists. corners[0] is the start, corners[^1] the real end.
        /// </summary>
        bool TryGetPath(Vector3 from, Vector3 to, List<Vector3> corners);
    }
}
