using UnityEngine;

namespace Evaveo.MRKit.UI
{
    /// <summary>Pure placement of a head-following panel: in front of the gaze projected on the horizontal plane.</summary>
    public static class MRPanelPlacement
    {
        public static void Pose(Vector3 headPosition, Vector3 headForward, float distance, float side, float eyeOffset,
            out Vector3 position, out Quaternion rotation)
        {
            var forward = Vector3.ProjectOnPlane(headForward, Vector3.up);
            if (forward.sqrMagnitude < 0.0001f)
                forward = Vector3.forward;
            forward.Normalize();
            var right = Vector3.Cross(Vector3.up, forward);
            position = headPosition + forward * distance + right * side + Vector3.up * eyeOffset;
            var facing = Vector3.ProjectOnPlane(position - headPosition, Vector3.up);
            rotation = Quaternion.LookRotation(facing.sqrMagnitude > 1e-4f ? facing : forward, Vector3.up);
        }
    }
}
