using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;

namespace Evaveo.MRKit.Rig
{
    /// <summary>
    /// The far laser ends exactly where the ray aims. XRI's <c>CurveVisualController</c> draws the line from another
    /// point than the cast (hands: "Pinch Visual Offset", not the aim pose) and eases its end towards the hit, so on the
    /// headset the drawn end sat 17–27 mm off the point the keys were actually hit at (2026-11-05, <c>[GMRAY]</c>
    /// line-to-hit). Just before rendering, this redraws the line straight from its start to the physics hit of the
    /// cast origin — the same raycast the keys (<c>MRKey</c>) use. No hit: XRI's line is left as it is.
    /// Put it next to the <see cref="LineRenderer"/> of a Near-Far Interactor.
    /// </summary>
    [DefaultExecutionOrder(10000)]
    [RequireComponent(typeof(LineRenderer))]
    public sealed class RayLineToHit : MonoBehaviour
    {
        static readonly System.Collections.Generic.Dictionary<NearFarInteractor, System.Func<Vector3?>> s_Pins = new();

        /// <summary>
        /// While set, the laser of <paramref name="ray"/> ends on <paramref name="end"/> (world point, read every frame; null = back to the hit)
        /// instead of its hit. Used by keys during a pinch: pinching moves the hand's aim, and the laser slid off the key
        /// that was being clicked. Null removes it.
        /// </summary>
        public static void Pin(NearFarInteractor ray, System.Func<Vector3?> end)
        {
            if (ray == null)
                return;
            if (end == null)
                s_Pins.Remove(ray);
            else
                s_Pins[ray] = end;
        }

        [SerializeField]
        [Tooltip("The hand's pinch dot (XRI « Pinch Visual »), put at the start of the laser every frame. Empty = found by name " +
                 "on the hand.")]
        Transform m_PinchDot;

        [SerializeField]
        [Tooltip("Point de visée posé là où le rayon touche (prefab, ex. Kit Rig/Prefabs/PF_RayReticle). Vide = pas de point.")]
        GameObject m_Reticle;

        [SerializeField, Min(0.001f)]
        [Tooltip("Diamètre du point de visée à 1 m (m) ; il garde la même taille à l'œil quelle que soit la distance.")]
        float m_ReticleSize = 0.012f;

        LineRenderer m_Line;
        NearFarInteractor m_Ray;
        Transform m_ReticleInstance;
        bool m_WasSelecting;

        void Awake()
        {
            m_Line = GetComponent<LineRenderer>();
            m_Ray = GetComponentInParent<NearFarInteractor>();
            if (m_PinchDot == null && m_Ray != null && m_Ray.transform.parent != null)
                foreach (var t in m_Ray.transform.parent.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Pinch Visual")
                    {
                        m_PinchDot = t;
                        break;
                    }
        }

        void Start()
        {
            Application.onBeforeRender += Snap;
            if (m_Reticle != null)
            {
                m_ReticleInstance = Instantiate(m_Reticle).transform;
                m_ReticleInstance.name = m_Reticle.name;
                m_ReticleInstance.gameObject.SetActive(false);
            }
        }

        void OnDestroy()
        {
            Application.onBeforeRender -= Snap;
            if (m_ReticleInstance != null) Destroy(m_ReticleInstance.gameObject);
        }

        void OnDisable() => ShowReticle(false);

        // Point de visée au bout du rayon, tourné face au rayon, à taille constante pour l'œil.
        void PlaceReticle(Vector3 point, Vector3 normal)
        {
            if (m_ReticleInstance == null) return;
            var cam = Camera.main;
            var distance = cam != null ? Vector3.Distance(cam.transform.position, point) : 1f;
            m_ReticleInstance.SetPositionAndRotation(point + normal * 0.002f, Quaternion.LookRotation(-normal));
            m_ReticleInstance.localScale = Vector3.one * (m_ReticleSize * Mathf.Clamp(distance, 0.25f, 4f));
            ShowReticle(true);
        }

        void ShowReticle(bool on)
        {
            if (m_ReticleInstance != null && m_ReticleInstance.gameObject.activeSelf != on)
                m_ReticleInstance.gameObject.SetActive(on);
        }
        void LateUpdate() => Snap();

        // onBeforeRender runs by BeforeRenderOrder, not by registration: XRI's CurveVisualController draws its curve at
        // 101 (k_BeforeRenderLineVisual). At the default 0 this ran first and XRI drew its curve over it — the laser
        // stayed bent and high on the keys (2026-11-05), while the log measured this line before it was overwritten.
        [BeforeRenderOrder(1000)]
        void Snap()
        {
            if (m_Line == null || m_Ray == null || !isActiveAndEnabled || !m_Line.enabled || m_Line.positionCount < 2
                || !m_Line.useWorldSpace)
            {
                ShowReticle(false);
                return;
            }
            if (m_Ray.farInteractionCaster is not CurveInteractionCaster caster || caster.effectiveCastOrigin == null)
                return;
            var n = m_Line.positionCount;
            // The line starts where the ray is really cast from, never from XRI's pinch point: with a hand aim cast from
            // the knuckle, a hit under the hand lay behind the fingertips and the laser turned back towards the fingers
            // (Seb, 2026-11-13). Drawn this way the laser is the ray itself: it can only go forward.
            var castFrom = caster.effectiveCastOrigin;
            var start = castFrom.position;
            m_Line.SetPosition(0, start);
            // The pinch dot sits where the laser starts. XRI draws it between thumb and index tips, while the ray is cast
            // from the aim pose (Meta's, or the Kit's at the index knuckle): the two were centimetres apart and the laser
            // looked offset from the hand (headset videos 2026-11-12 → 16).
            if (m_PinchDot != null)
                m_PinchDot.position = start;
            if (s_Pins.TryGetValue(m_Ray, out var pin) && pin() is { } pinned)
            {
                Draw(start, pinned, n);
                PlaceReticle(pinned, -(pinned - start).normalized);
                m_WasSelecting = true;
                return;
            }
            var origin = caster.effectiveCastOrigin;
            if (!Physics.Raycast(origin.position, origin.forward, out var hit, caster.castDistance, caster.raycastMask,
                    caster.raycastTriggerInteraction))
            {
                // No hit: straight along the ray, as long as XRI's line was.
                var length = Mathf.Max((m_Line.GetPosition(n - 1) - m_Line.GetPosition(0)).magnitude, 0.3f);
                Draw(start, start + origin.forward * length, n);
                ShowReticle(false);
                m_WasSelecting = false;
                return;
            }
            var before = (m_Line.GetPosition(n - 1) - hit.point).magnitude;
            Draw(start, hit.point, n);
            PlaceReticle(hit.point, hit.normal);

            // One line per pinch on the headset (logcat): what XRI drew, and what is drawn now.
            var selecting = m_Ray.selectInput != null && m_Ray.selectInput.ReadIsPerformed();
            if (selecting && !m_WasSelecting)
                Debug.Log($"[GMRAY] laser {m_Ray.transform.parent?.name}: hit={hit.collider.name} " +
                          $"bout XRI={before * 1000f:F0} mm, bout corrigé={(m_Line.GetPosition(n - 1) - hit.point).magnitude * 1000f:F0} mm");
            m_WasSelecting = selecting;
        }

        void Draw(Vector3 start, Vector3 end, int n)
        {
            for (var i = 1; i < n; i++)
                m_Line.SetPosition(i, Vector3.Lerp(start, end, i / (float)(n - 1)));
        }

        /// <summary>Gap between the drawn end and the aimed point, in metres (−1 = no hit). For logs and tests.</summary>
        public float EndGap()
        {
            if (m_Ray == null || m_Ray.farInteractionCaster is not CurveInteractionCaster caster || caster.effectiveCastOrigin == null
                || m_Line.positionCount == 0)
                return -1f;
            var o = caster.effectiveCastOrigin;
            return Physics.Raycast(o.position, o.forward, out var hit, caster.castDistance, caster.raycastMask,
                caster.raycastTriggerInteraction)
                ? (m_Line.GetPosition(m_Line.positionCount - 1) - hit.point).magnitude
                : -1f;
        }
    }
}
