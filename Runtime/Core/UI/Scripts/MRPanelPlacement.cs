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

        /// <summary>Repère du cap de <paramref name="rotation"/> : sa rotation autour de la verticale seulement.</summary>
        public static Quaternion Yaw(Quaternion rotation)
        {
            var forward = Vector3.ProjectOnPlane(rotation * Vector3.forward, Vector3.up);
            return forward.sqrMagnitude < 1e-6f ? Quaternion.identity : Quaternion.LookRotation(forward.normalized, Vector3.up);
        }

        /// <summary>
        /// Pose d'un panneau attaché : <paramref name="offset"/> (mètres, repère du cap de la cible) depuis la cible,
        /// debout ; tourné vers <paramref name="head"/> s'il est donné (le dos du panneau vers la tête, comme
        /// <see cref="Pose"/>), sinon dans le cap de la cible.
        /// </summary>
        public static void Anchored(Vector3 targetPosition, Quaternion targetRotation, Vector3 offset, Vector3? head,
            out Vector3 position, out Quaternion rotation)
        {
            var yaw = Yaw(targetRotation);
            position = targetPosition + yaw * offset;
            var facing = head.HasValue ? Vector3.ProjectOnPlane(position - head.Value, Vector3.up) : yaw * Vector3.forward;
            rotation = Quaternion.LookRotation(facing.sqrMagnitude > 1e-4f ? facing.normalized : yaw * Vector3.forward, Vector3.up);
        }

        /// <summary>Décalage (repère du cap de la cible) qui ramène à <paramref name="position"/> : l'inverse d'<see cref="Anchored"/>.</summary>
        public static Vector3 OffsetOf(Vector3 targetPosition, Quaternion targetRotation, Vector3 position) =>
            Quaternion.Inverse(Yaw(targetRotation)) * (position - targetPosition);
    }
}
