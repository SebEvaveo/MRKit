using UnityEngine;

namespace Evaveo.MRKit.Plateau3D
{
    /// <summary>
    /// Caméra de banc d'essai (Kit Plateau3D) : tourne autour d'un point en Play, sans casque ni Input System (événements
    /// IMGUI). Clic droit glissé = tourner, molette = zoom, clic molette ou Alt + clic gauche = déplacer, F = revenir au
    /// cadrage de départ. Les touches 1 à 9 vont aux points de vue <see cref="m_Views"/>.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class OrbitCameraPreview : MonoBehaviour
    {
        [SerializeField] Vector3 m_Target;
        [SerializeField] float m_Distance = 60f;
        [SerializeField] float m_Yaw = 20f;
        [SerializeField] float m_Pitch = 30f;
        [SerializeField] float m_MinDistance = 1f;
        [SerializeField] float m_MaxDistance = 600f;
        [Tooltip("Points visés par les touches 1 à 9.")]
        [SerializeField] Transform[] m_Views = new Transform[0];
        [Tooltip("Aide affichée en bas de l'écran.")]
        [SerializeField] string m_Help = "clic droit : tourner · molette : zoom · clic molette / Alt+clic : déplacer · F : cadrage de départ · 1-9 : points de vue";

        Vector3 m_StartTarget;
        float m_StartDistance, m_StartYaw, m_StartPitch;

        void Start()
        {
            m_StartTarget = m_Target; m_StartDistance = m_Distance; m_StartYaw = m_Yaw; m_StartPitch = m_Pitch;
        }

        void LateUpdate()
        {
            var rot = Quaternion.Euler(m_Pitch, m_Yaw, 0);
            transform.SetPositionAndRotation(m_Target - rot * Vector3.forward * m_Distance, rot);
        }

        void OnGUI()
        {
            var e = Event.current;
            if (e.type == EventType.KeyDown)
            {
                if (e.keyCode == KeyCode.F) { m_Target = m_StartTarget; m_Distance = m_StartDistance; m_Yaw = m_StartYaw; m_Pitch = m_StartPitch; e.Use(); }
                var i = e.keyCode - KeyCode.Alpha1;
                if (i >= 0 && i < 9 && i < m_Views.Length && m_Views[i] != null) { m_Target = m_Views[i].position; e.Use(); }
            }
            else if (e.type == EventType.ScrollWheel)
            {
                m_Distance = Mathf.Clamp(m_Distance * (1f + e.delta.y * 0.05f), m_MinDistance, m_MaxDistance);
                e.Use();
            }
            else if (e.type == EventType.MouseDrag)
            {
                if (e.button == 1)
                {
                    m_Yaw += e.delta.x * 0.3f;
                    m_Pitch = Mathf.Clamp(m_Pitch + e.delta.y * 0.3f, -10f, 89f);
                    e.Use();
                }
                else if (e.button == 2 || (e.button == 0 && e.alt))
                {
                    var k = m_Distance * 0.0015f;
                    var r = Quaternion.Euler(0, m_Yaw, 0);
                    m_Target += (-(r * Vector3.right) * e.delta.x + r * Vector3.forward * e.delta.y) * k;
                    e.Use();
                }
            }
            if (!string.IsNullOrEmpty(m_Help))
                GUI.Label(new Rect(10, Screen.height - 28, Screen.width - 20, 24), m_Help);
        }
    }
}
