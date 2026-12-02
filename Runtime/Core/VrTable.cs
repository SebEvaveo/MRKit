using UnityEngine;

namespace Evaveo.MRKit.VR
{
    /// <summary>
    /// Marks the table of a virtual room (VR build): the board is centred on this transform, yawed like it. Put it on
    /// the table top of the room prefab, its blue axis towards the player's seat side.
    /// </summary>
    public sealed class VrTable : MonoBehaviour
    {
        [SerializeField, Tooltip("Height of the board above this transform, in metres (0 = on it).")]
        float m_Lift;

        /// <summary>Where the board's visible centre goes: on this point, yaw only (never tilted).</summary>
        public Pose TopPose => TopPoseOf(transform.position, transform.rotation, m_Lift);

        public static Pose TopPoseOf(Vector3 position, Quaternion rotation, float lift)
        {
            var forward = Vector3.ProjectOnPlane(rotation * Vector3.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-6f)
                forward = Vector3.forward;
            return new Pose(position + Vector3.up * lift, Quaternion.LookRotation(forward.normalized, Vector3.up));
        }
    }
}
