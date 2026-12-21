using System.Collections.Generic;
using Evaveo.MRKit.UI;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Evaveo.MRKit.Diorama
{
    /// <summary>
    /// Met l'<see cref="OrbitClock"/> en pause tant qu'un astre est visé par un rayon ou qu'une main s'en approche, pour
    /// qu'on puisse le toucher ou le sélectionner : tout le système s'arrête ensemble (ralenti doux, réglé sur
    /// l'horloge), puis repart quand on le quitte. À poser à côté de l'horloge, sur le plateau. Les astres sont les
    /// <see cref="OrbitMotion"/> sous l'horloge (leur volume = leurs renderers).
    /// </summary>
    [RequireComponent(typeof(OrbitClock))]
    public sealed class OrbitFocusPause : MonoBehaviour
    {
        [Tooltip("Une main (doigt, prise de près) à moins de cette distance d'un astre (mètres, depuis sa surface) arrête le système.")]
        [Range(0f, 0.3f)] [SerializeField] float m_HandDistance = 0.08f;
        [Tooltip("Marge autour d'un astre pour qu'un rayon le vise (mètres) : les petites planètes restent faciles à viser.")]
        [Range(0f, 0.1f)] [SerializeField] float m_RayMargin = 0.02f;
        [Tooltip("Longueur maximale du rayon pris en compte (mètres).")]
        [Range(0.5f, 10f)] [SerializeField] float m_RayLength = 5f;
        [Tooltip("Temps (secondes) pendant lequel le système reste arrêté après qu'on a quitté l'astre.")]
        [Range(0f, 3f)] [SerializeField] float m_ReleaseDelay = 0.6f;

        OrbitClock m_Clock;
        readonly List<OrbitMotion> m_Bodies = new List<OrbitMotion>();
        readonly List<NearFarInteractor> m_Rays = new List<NearFarInteractor>();
        readonly List<XRPokeInteractor> m_Pokes = new List<XRPokeInteractor>();
        float m_NextScan;
        float m_LastFocus = float.NegativeInfinity;
        bool m_Holding;

        /// <summary>Vrai tant qu'un astre est visé ou approché.</summary>
        public bool Focused { get; private set; }

        void Awake() => m_Clock = GetComponent<OrbitClock>();

        void OnDisable()
        {
            Focused = false;
            SetHold(false);
        }

        void Update()
        {
            if (Time.unscaledTime >= m_NextScan) Scan();
            Focused = AnyFocus();
            if (Focused) m_LastFocus = Time.unscaledTime;
            SetHold(Time.unscaledTime - m_LastFocus <= m_ReleaseDelay);
        }

        void SetHold(bool hold)
        {
            if (hold == m_Holding || m_Clock == null) return;
            m_Holding = hold;
            m_Clock.Hold(this, hold);
        }

        // Astres et interacteurs relus de temps en temps : un rig ou un astre peut apparaître après le démarrage.
        void Scan()
        {
            m_NextScan = Time.unscaledTime + 2f;
            m_Bodies.Clear();
            GetComponentsInChildren(false, m_Bodies);
            m_Rays.Clear();
            m_Rays.AddRange(FindObjectsByType<NearFarInteractor>(FindObjectsSortMode.None));
            m_Pokes.Clear();
            m_Pokes.AddRange(FindObjectsByType<XRPokeInteractor>(FindObjectsSortMode.None));
        }

        bool AnyFocus()
        {
            foreach (var body in m_Bodies)
            {
                if (body == null || !body.isActiveAndEnabled || !TryBounds(body.transform, out var center, out var radius))
                    continue;
                foreach (var poke in m_Pokes)
                    if (poke != null && poke.isActiveAndEnabled && Near(Point(poke), center, radius)) return true;
                foreach (var ray in m_Rays)
                {
                    if (ray == null || !ray.isActiveAndEnabled) continue;
                    if (Near(ray.transform.position, center, radius)) return true;
                    if (ray.enableFarCasting && MRInteractorRay.IsFar(ray)
                        && MRInteractorRay.TryGet(ray, null, Vector3.down, true, out var r) && Aims(r, center, radius))
                        return true;
                }
            }
            return false;
        }

        static Vector3 Point(XRPokeInteractor poke)
        {
            var attach = poke.attachTransform;
            return attach != null ? attach.position : poke.transform.position;
        }

        bool Near(Vector3 point, Vector3 center, float radius) => (point - center).magnitude - radius <= m_HandDistance;

        bool Aims(Ray ray, Vector3 center, float radius)
        {
            var along = Vector3.Dot(center - ray.origin, ray.direction);
            if (along < 0f || along > m_RayLength) return false;
            var closest = ray.origin + ray.direction * along;
            return (center - closest).magnitude <= radius + m_RayMargin;
        }

        // Volume visible de l'astre : ses renderers actifs (sphère, anneau), sans les orbites d'astres plus petits
        // posés dessous (Lune sous la Terre : elle a son propre OrbitMotion, comptée à part).
        static readonly List<Renderer> s_Renderers = new List<Renderer>();
        static bool TryBounds(Transform body, out Vector3 center, out float radius)
        {
            center = default;
            radius = 0f;
            s_Renderers.Clear();
            body.GetComponentsInChildren(false, s_Renderers);
            var found = false;
            var bounds = default(Bounds);
            foreach (var r in s_Renderers)
            {
                if (!r.enabled || r.forceRenderingOff || r is ParticleSystemRenderer || r.GetComponent<TMPro.TMP_Text>() != null) continue;
                var owner = r.GetComponentInParent<OrbitMotion>();
                if (owner != null && owner.transform != body) continue;
                if (!found) { bounds = r.bounds; found = true; }
                else bounds.Encapsulate(r.bounds);
            }
            if (!found) return false;
            center = bounds.center;
            radius = bounds.extents.magnitude * 0.8f;
            return true;
        }
    }
}
