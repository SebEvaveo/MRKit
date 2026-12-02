using Evaveo.MRKit.Table;
using UnityEngine;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// Holds the board on the pose the colocaliser gives, and hides it whenever there is none.
    /// <para>
    /// The pose is recomputed from the room scan a few times a second; small changes (scan noise)
    /// are smoothed, big ones (relocalisation after a wake or a recentre) snap. While nothing valid
    /// comes the board stays hidden after a short grace: never "roughly" placed, never reversed.
    /// </para>
    /// </summary>
    public sealed class SharedTablePlacement : MonoBehaviour
    {
        [Tooltip("Below this distance, in metres, a new pose is ignored: scan noise, not a move.")]
        [SerializeField, Range(0f, 0.05f)]
        float m_DeadBandMetres = 0.01f;

        [Tooltip("Below this angle, in degrees, a new pose is ignored: scan noise, not a turn.")]
        [SerializeField, Range(0f, 3f)]
        float m_DeadBandDegrees = 0.5f;

        [Tooltip("Beyond this distance, in metres, the board jumps instead of gliding (relocalisation).")]
        [SerializeField, Range(0.05f, 1f)]
        float m_SnapMetres = 0.2f;

        [Tooltip("How fast the board glides to a new pose (higher = faster).")]
        [SerializeField, Range(1f, 30f)]
        float m_Sharpness = 8f;

        [Tooltip("How long, in seconds, the board stays up after the pose is lost (a scan reread can fail for a frame).")]
        [SerializeField, Range(0f, 5f)]
        float m_LostGraceSeconds = 1.5f;

        Transform m_Board;
        Vector3 m_TargetPosition;
        Quaternion m_TargetRotation = Quaternion.identity;
        bool m_HasTarget;
        bool m_Shown;
        float m_LostSince = -1f;

        public Transform Board => m_Board;

        public bool IsShown => m_Shown;

        public void Bind(Transform board)
        {
            m_Board = board;
            m_HasTarget = false;
            SetShown(false);
        }

        /// <summary>Lets go of the board (handed back to the local placement): no longer moved nor hidden by this.</summary>
        public void Unbind()
        {
            m_Board = null;
            m_HasTarget = false;
            m_Shown = false;
            m_LostSince = -1f;
        }

        /// <summary>A valid pose for the board, in this headset's world space.</summary>
        public void SetPose(Pose2 pose, double height)
        {
            var position = new Vector3((float)pose.X, (float)height, (float)pose.Z);
            var rotation = Quaternion.Euler(0f, (float)pose.Yaw, 0f);
            m_LostSince = -1f;

            if (!m_HasTarget || !m_Shown || Vector3.Distance(position, m_TargetPosition) > m_SnapMetres)
            {
                m_TargetPosition = position;
                m_TargetRotation = rotation;
                m_HasTarget = true;
                if (m_Board != null)
                    m_Board.SetPositionAndRotation(position, rotation);
                SetShown(true);
                return;
            }

            if (Vector3.Distance(position, m_TargetPosition) < m_DeadBandMetres &&
                Quaternion.Angle(rotation, m_TargetRotation) < m_DeadBandDegrees)
                return;
            m_TargetPosition = position;
            m_TargetRotation = rotation;
        }

        /// <summary>No valid pose this time: hide once the grace has run out (or at once).</summary>
        public void Lose(bool immediately = false)
        {
            if (immediately)
            {
                SetShown(false);
                return;
            }
            if (m_LostSince < 0f)
                m_LostSince = Time.time;
            else if (Time.time - m_LostSince > m_LostGraceSeconds)
                SetShown(false);
        }

        void LateUpdate()
        {
            if (m_Board == null || !m_Shown)
                return;
            var t = 1f - Mathf.Exp(-m_Sharpness * Time.deltaTime);
            m_Board.SetPositionAndRotation(Vector3.Lerp(m_Board.position, m_TargetPosition, t),
                Quaternion.Slerp(m_Board.rotation, m_TargetRotation, t));
        }

        void SetShown(bool shown)
        {
            m_Shown = shown;
            if (!shown)
                m_LostSince = -1f;
            if (m_Board != null && m_Board.gameObject.activeSelf != shown)
                m_Board.gameObject.SetActive(shown);
        }
    }
}
