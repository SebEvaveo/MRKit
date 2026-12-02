using UnityEngine;
using UnityEngine.Rendering;

namespace Evaveo.MRKit.Lighting
{
    /// <summary>
    /// Cycle jour / nuit en temps réel (Kit, 2026-11-10) : une seule lumière directionnelle, soleil le jour et lune la
    /// nuit, sur la course réelle du soleil (<see cref="SolarPosition"/> : latitude, jour de l'année, obliquité), plus
    /// l'ambiance en dégradé (Trilight) et un global shader <c>_GodModeNight</c> (0 jour → 1 nuit) pour les émissifs.
    /// <para>
    /// <b>Alternative à l'éclairage cuit du Kit</b> (<c>PrefabLightmaps</c>), pas un complément : une ombre cuite ne
    /// tourne pas avec le soleil. Une XP qui l'utilise n'a ni lightmap ni light probe ; la lumière est en Realtime.
    /// </para>
    /// <para>
    /// Le nord suit <see cref="m_North"/> (le plateau, posé et tourné sur la table) : les ombres tombent du bon côté des
    /// monuments quel que soit le sens de la table dans la pièce. Lune stylisée : à l'opposé du soleil (pleine lune),
    /// hauteur = −hauteur du soleil. En Editor (hors Play), le composant s'applique quand on modifie ses réglages ; le
    /// temps ne défile qu'en Play.
    /// </para>
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class DayNightCycle : MonoBehaviour
    {
        const float k_MinElev = -18f, k_MaxElev = 90f;

        [Header("Lumière")]
        [Tooltip("Directionnelle pilotée (soleil et lune). Vide = celle de cet objet.")]
        [SerializeField] Light m_Light;

        [Header("Lieu et date")]
        [Tooltip("Latitude en degrés (nord positif). Gizeh : 29,98.")]
        [SerializeField, Range(-89f, 89f)] float m_Latitude = 29.98f;
        [Tooltip("Jour de l'année, 1 = 1er janvier (équinoxe de printemps ≈ 81, solstice d'été ≈ 172).")]
        [SerializeField, Range(1, 365)] int m_DayOfYear = 32;
        [Tooltip("Obliquité de l'écliptique (degrés) : 23,44 aujourd'hui, ≈ 23,98 vers 2500 av. J.-C.")]
        [SerializeField, Range(22f, 24.5f)] float m_Obliquity = SolarPosition.PresentObliquity;

        [Header("Orientation")]
        [Tooltip("Repère du nord (le plateau). Vide = le monde. Le nord est son +Z, tourné de « Décalage du nord ».")]
        [SerializeField] Transform m_North;
        [Tooltip("Rotation (degrés, autour de la verticale) du nord par rapport au +Z du repère.")]
        [SerializeField] float m_NorthOffset;

        [Header("Heure")]
        [Tooltip("Heure solaire locale (12 = soleil au sud dans l'hémisphère nord).")]
        [SerializeField, Range(0f, 24f)] float m_Hour = 9f;
        [Tooltip("Le temps défile en Play.")]
        [SerializeField] bool m_Playing = true;
        [Tooltip("Durée réelle d'une journée de 24 h (minutes).")]
        [SerializeField, Min(0.1f)] float m_DayLengthMinutes = 4f;
        [Tooltip("Accélération pendant la nuit (soleil sous −6°).")]
        [SerializeField, Min(0.1f)] float m_NightSpeed = 3f;

        [Header("Soleil (selon sa hauteur, de −18° à 90°)")]
        [SerializeField] Gradient m_SunColor = Keys((-2f, "#FF7A50"), (1f, "#FFA070"), (6f, "#FFB46B"), (15f, "#FFD9A8"), (30f, "#FFF1DC"), (90f, "#FFF6EA"));
        [Tooltip("Intensité du soleil selon sa hauteur (degrés).")]
        [SerializeField] AnimationCurve m_SunIntensity = new AnimationCurve(
            new Keyframe(-2f, 0f), new Keyframe(0f, 0.2f), new Keyframe(3f, 0.6f), new Keyframe(10f, 1.1f),
            new Keyframe(25f, 1.45f), new Keyframe(60f, 1.65f));
        [SerializeField, Range(0f, 1f)] float m_SunShadowStrength = 0.85f;

        [Header("Lune")]
        [SerializeField] Color m_MoonColor = new Color(0.561f, 0.659f, 0.847f);   // #8FA8D8
        [SerializeField, Min(0f)] float m_MoonIntensity = 0.3f;
        [SerializeField, Range(0f, 1f)] float m_MoonShadowStrength = 0.4f;

        [Header("Ambiance (Trilight, selon la hauteur du soleil)")]
        [SerializeField] bool m_DriveAmbient = true;
        [SerializeField] Gradient m_AmbientSky = Keys((-18f, "#1A2140"), (-8f, "#29294D"), (0f, "#6B6185"), (8f, "#8C7366"), (25f, "#6B809E"), (90f, "#6B809E"));
        [SerializeField] Gradient m_AmbientEquator = Keys((-18f, "#1C2138"), (-8f, "#332B47"), (0f, "#9E756B"), (8f, "#A88061"), (25f, "#8C7D6B"), (90f, "#8C7D6B"));
        [SerializeField] Gradient m_AmbientGround = Keys((-18f, "#0D0F1A"), (-8f, "#14121A"), (0f, "#3D2E29"), (25f, "#42362B"), (90f, "#42362B"));

        [Header("Sortie")]
        [Tooltip("Global shader 0 (jour) → 1 (nuit), pour les émissifs de nuit. Vide = rien.")]
        [SerializeField] string m_NightGlobal = "_GodModeNight";

        bool m_ApplyPending;
        int m_NightId;

        /// <summary>Heure solaire locale [0, 24[.</summary>
        public float Hour
        {
            get => m_Hour;
            set { m_Hour = SolarPosition.WrapHour(value); Apply(); }
        }

        /// <summary>Le temps défile (en Play).</summary>
        public bool Playing { get => m_Playing; set => m_Playing = value; }

        /// <summary>Jour de l'année (1..365).</summary>
        public int DayOfYear
        {
            get => m_DayOfYear;
            set { m_DayOfYear = Mathf.Clamp(value, 1, 365); Apply(); }
        }

        /// <summary>Hauteur du soleil (degrés), azimut (degrés depuis le nord), nuit (0..1), après le dernier Apply.</summary>
        /// <summary>Direction du nord dans le monde (horizontale, unitaire) : repère + décalage.</summary>
        public Vector3 NorthDirection => NorthRotation() * Vector3.forward;

        public float SunElevation { get; private set; }
        public float SunAzimuth { get; private set; }
        public float Night { get; private set; }

        static Gradient Keys(params (float elev, string hex)[] keys)
        {
            var g = new Gradient();
            var colors = new GradientColorKey[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                ColorUtility.TryParseHtmlString(keys[i].hex, out var c);
                colors[i] = new GradientColorKey(c, Mathf.InverseLerp(k_MinElev, k_MaxElev, keys[i].elev));
            }
            g.SetKeys(colors, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return g;
        }

        static float T(float elev) => Mathf.InverseLerp(k_MinElev, k_MaxElev, elev);

        void Reset()
        {
            m_Light = GetComponent<Light>();
        }

        void OnValidate()
        {
            m_ApplyPending = true;
            m_NightId = 0;
        }

        // hors Play rien n'est appliqué à l'ouverture de la scène (elle serait marquée modifiée sans raison)
        void OnEnable()
        {
            if (Application.isPlaying)
                Apply();
        }

        void Update()
        {
            if (Application.isPlaying)
            {
                if (m_Playing)
                {
                    float speed = 24f / (m_DayLengthMinutes * 60f) * (SunElevation < -6f ? m_NightSpeed : 1f);
                    m_Hour = SolarPosition.WrapHour(m_Hour + Time.deltaTime * speed);
                    m_ApplyPending = true;
                }
            }
            // hors Play : seulement après une modification des réglages (sinon la scène serait salie à chaque image)
            if (m_ApplyPending)
                Apply();
        }

        /// <summary>Applique l'heure courante : lumière, ambiance, global de nuit.</summary>
        [ContextMenu("Appliquer")]
        public void Apply()
        {
            m_ApplyPending = false;
            var light = m_Light != null ? m_Light : GetComponent<Light>();
            SolarPosition.Compute(m_Latitude, m_DayOfYear, m_Hour, m_Obliquity, out var elev, out var az);
            SunElevation = (float)elev;
            SunAzimuth = (float)az;
            float e = SunElevation;
            Night = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2f, -8f, e));

            // une seule lumière : le soleil s'éteint sous −2°, la lune monte de −6° à −10° ; bascule de direction à −4°,
            // quand les deux sont à zéro (pas de saut d'ombre visible)
            float sun = Mathf.Max(0f, m_SunIntensity.Evaluate(e));
            float moon = m_MoonIntensity * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-6f, -10f, e));
            bool isMoon = e < -4f;
            Vector3 local = isMoon ? SolarPosition.Direction(-e, az + 180.0) : SolarPosition.Direction(e, az);

            if (light != null)
            {
                Vector3 toSky = NorthRotation() * local;
                if (toSky.sqrMagnitude > 1e-8f)
                    light.transform.rotation = Quaternion.LookRotation(-toSky, Vector3.up);
                light.color = isMoon ? m_MoonColor : m_SunColor.Evaluate(T(e));
                light.intensity = isMoon ? moon : sun;
                light.shadowStrength = isMoon ? m_MoonShadowStrength : m_SunShadowStrength;
                bool lit = light.intensity > 0.001f;
                if (light.enabled != lit)
                    light.enabled = lit;
            }

            if (m_DriveAmbient)
            {
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = m_AmbientSky.Evaluate(T(e));
                RenderSettings.ambientEquatorColor = m_AmbientEquator.Evaluate(T(e));
                RenderSettings.ambientGroundColor = m_AmbientGround.Evaluate(T(e));
            }

            if (!string.IsNullOrEmpty(m_NightGlobal))
            {
                if (m_NightId == 0)
                    m_NightId = Shader.PropertyToID(m_NightGlobal);
                Shader.SetGlobalFloat(m_NightId, Night);
            }
        }

        // lacet seul : un plateau légèrement incliné ne fait pas basculer le ciel
        Quaternion NorthRotation()
        {
            Vector3 f = m_North != null ? m_North.forward : Vector3.forward;
            f = Quaternion.AngleAxis(m_NorthOffset, Vector3.up) * f;
            f.y = 0f;
            return f.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(f.normalized, Vector3.up) : Quaternion.identity;
        }
    }
}
