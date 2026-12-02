using Evaveo.MRKit.Core.Modules;
using Evaveo.MRKit.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Evaveo.MRKit.Desktop
{
    /// <summary>
    /// Third-person mouse camera around the board for the desktop (WebGL) variant: a drag (left or right button) turns
    /// around the board and raises / lowers the view, the wheel zooms; the camera always looks at the board (no pan).
    /// Pointing a point of interest or a panel key shows its hover, a left click (without drag) opens / presses it.
    /// Drives the scene's main camera (its XR pose drivers are turned off).
    /// </summary>
    public sealed class DesktopOrbitRig : MonoBehaviour
    {
        [SerializeField, Tooltip("What the camera orbits around (the board).")]
        Transform m_Target;

        [SerializeField, Tooltip("Starting distance from the target, in metres.")]
        float m_Distance = 1.1f;

        [SerializeField] float m_MinDistance = 0.15f;
        [SerializeField] float m_MaxDistance = 4f;

        [SerializeField, Tooltip("Starting pitch, degrees above the horizon.")]
        float m_Pitch = 40f;

        [SerializeField] float m_MinPitch = 5f;
        [SerializeField] float m_MaxPitch = 89f;

        [SerializeField, Tooltip("Degrees per pixel of drag.")]
        float m_OrbitSpeed = 0.25f;

        [SerializeField, Tooltip("Fraction of the distance per wheel notch.")]
        float m_ZoomStep = 0.1f;

        [SerializeField, Tooltip("Pixels the mouse may move with the button down and still count as a click.")]
        float m_ClickSlop = 6f;

        [SerializeField, Tooltip("Background colour (no passthrough in a browser).")]
        Color m_Background = new Color(0.13f, 0.15f, 0.18f, 1f);

        [SerializeField] float m_FieldOfView = 50f;
        [SerializeField] float m_MaxRayDistance = 20f;

        Camera m_Camera;
        Vector3 m_Pivot;
        float m_Yaw;
        Vector2 m_DownAt;
        bool m_Dragged;
        bool m_Orbiting;
        readonly RaycastHit[] m_Hits = new RaycastHit[32];

        public Camera Camera => m_Camera;

        /// <summary>Starts orbiting <paramref name="target"/>, looking at it from its front.</summary>
        public void Bind(Transform target, Camera camera)
        {
            m_Target = target;
            m_Camera = camera;
            if (m_Camera == null)
            {
                var go = new GameObject("Desktop Camera", typeof(Camera));
                m_Camera = go.GetComponent<Camera>();
                go.tag = "MainCamera";
            }
            // The XR rig's pose drivers would keep the camera at the (untracked) head pose.
            foreach (var b in m_Camera.GetComponents<Behaviour>())
            {
                var type = b.GetType().Name;
                if (type.Contains("TrackedPoseDriver"))
                    b.enabled = false;
            }
            m_Camera.clearFlags = CameraClearFlags.SolidColor;
            m_Camera.backgroundColor = m_Background;
            m_Camera.fieldOfView = m_FieldOfView;
            m_Camera.nearClipPlane = 0.01f;
            m_Pivot = target != null ? target.position : Vector3.zero;
            m_Yaw = target != null ? target.eulerAngles.y : 0f;
            Apply();
        }

        void LateUpdate()
        {
            if (m_Camera == null)
                return;
            var mouse = Mouse.current;
            if (mouse == null)
                return;

            var position = mouse.position.ReadValue();
            var delta = mouse.delta.ReadValue();

            var overUI = DesktopScreenUI.IsOverUI(position);
            if (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame)
            {
                m_DownAt = position;
                m_Dragged = false;
                m_Orbiting = !overUI;   // a press on a panel never turns the camera
            }
            var held = mouse.leftButton.isPressed || mouse.rightButton.isPressed;
            if (held && (position - m_DownAt).magnitude > m_ClickSlop)
                m_Dragged = true;

            // Third-person orbit around the board: turn around it and look from higher up; the pivot never moves.
            if (held && m_Dragged && m_Orbiting)
            {
                m_Yaw += delta.x * m_OrbitSpeed;
                m_Pitch = Mathf.Clamp(m_Pitch - delta.y * m_OrbitSpeed, m_MinPitch, m_MaxPitch);
            }
            var scroll = mouse.scroll.ReadValue().y;
            if (!overUI && Mathf.Abs(scroll) > 0.01f)
                m_Distance = Mathf.Clamp(m_Distance * (1f - Mathf.Sign(scroll) * m_ZoomStep), m_MinDistance, m_MaxDistance);

            if (m_Target != null)
                m_Pivot = m_Target.position;
            Apply();
            if (!overUI)
                Point(position, mouse.leftButton.wasReleasedThisFrame && !m_Dragged && m_Orbiting);
        }

        void Apply()
        {
            var rotation = Quaternion.Euler(m_Pitch, m_Yaw, 0f);
            m_Camera.transform.SetPositionAndRotation(m_Pivot - rotation * Vector3.forward * m_Distance, rotation);
        }

        /// <summary>The nearest key or point under the mouse gets the hover; a click presses / opens it.</summary>
        void Point(Vector2 screen, bool click)
        {
            var ray = m_Camera.ScreenPointToRay(screen);
            var count = Physics.RaycastNonAlloc(ray, m_Hits, m_MaxRayDistance, ~0, QueryTriggerInteraction.Collide);
            System.Array.Sort(m_Hits, 0, count, HitComparer.Instance);
            for (var i = 0; i < count; i++)
            {
                var collider = m_Hits[i].collider;
                var target = collider.GetComponentInParent<IPointerTarget>();
                if (target != null)
                {
                    target.PointerOver(click);
                    return;
                }
            }
        }

        sealed class HitComparer : System.Collections.Generic.IComparer<RaycastHit>
        {
            public static readonly HitComparer Instance = new HitComparer();
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }
    }
}
