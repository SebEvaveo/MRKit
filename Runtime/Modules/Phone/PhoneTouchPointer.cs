using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.EnhancedTouch;
using Evaveo.MRKit.Core.Modules;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace Evaveo.MRKit.Phone
{
    /// <summary>
    /// Téléphone : un toucher bref (pas un glisser, pas sur un panneau) sur un point d'intérêt ou une touche du Kit
    /// l'ouvre / l'appuie, comme le clic dans le navigateur (<see cref="IPointerTarget"/>). Actif une fois la maquette
    /// validée : avant, les touchers servent à la poser.
    /// </summary>
    public sealed class PhoneTouchPointer : MonoBehaviour
    {
        [SerializeField, Tooltip("AR camera (screen rays).")]
        Camera m_Camera;

        [SerializeField, Min(0f), Tooltip("Largest finger travel (pixels) for a touch to count as a tap.")]
        float m_TapSlop = 25f;

        [SerializeField, Min(0.1f), Tooltip("Longest ray, in meters.")]
        float m_MaxRayDistance = 20f;

        readonly RaycastHit[] m_Hits = new RaycastHit[32];

        void OnEnable() => EnhancedTouchSupport.Enable();

        void Update()
        {
            if (!PhoneMode.Active || !PhoneMode.Validated || m_Camera == null)
                return;
            foreach (var touch in Touch.activeTouches)
            {
                if (touch.phase != UnityEngine.InputSystem.TouchPhase.Ended)
                    continue;
                if ((touch.screenPosition - touch.startScreenPosition).magnitude > m_TapSlop)
                    continue;
                if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(touch.touchId))
                    continue;   // un panneau à plat a pris le toucher
                Tap(touch.screenPosition);
            }
        }

        void Tap(Vector2 screen)
        {
            var ray = m_Camera.ScreenPointToRay(screen);
            var count = Physics.RaycastNonAlloc(ray, m_Hits, m_MaxRayDistance, ~0, QueryTriggerInteraction.Collide);
            System.Array.Sort(m_Hits, 0, count, System.Collections.Generic.Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance)));
            for (var i = 0; i < count; i++)
            {
                var target = m_Hits[i].collider.GetComponentInParent<IPointerTarget>();
                if (target == null) continue;
                target.PointerOver(true);
                return;
            }
        }
    }
}
