using UnityEngine;

namespace Evaveo.MRKit.Diorama
{
    /// <summary>
    /// Fait tourner un objet autour d'un centre (révolution) et son corps sur lui-même (rotation), aux durées réelles
    /// compressées par l'<see cref="OrbitClock"/> trouvée dans les parents. Posé sur l'ancrage d'un astre : tout ce qui est
    /// dessous suit. Le rayon et l'angle de départ sont ceux de la position posée dans le prefab ; l'orbite se fait dans le
    /// plan horizontal du parent, dans le sens inverse des aiguilles d'une montre vu de dessus (sens réel du système solaire).
    /// <para>
    /// Le centre peut lui-même bouger (Lune autour de la Terre) : il est mis à jour d'abord. Un objet qui doit accompagner
    /// un astre sans tourner autour de lui (satellite, télescope au point L2) prend le même centre et la même durée
    /// d'orbite que l'astre : il garde sa place par rapport à lui.
    /// </para>
    /// Ne bouge qu'en Play ; le prefab garde ses positions posées.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OrbitMotion : MonoBehaviour
    {
        [Header("Révolution")]
        [Tooltip("Centre de l'orbite, même parent que cet objet (ex. l'ancrage du Soleil, ou de la Terre pour la Lune). Vide = pas d'orbite.")]
        [SerializeField] Transform m_Center;
        [Tooltip("Durée réelle d'une orbite, en jours (période sidérale ; ex. Terre 365,26). 0 = pas d'orbite.")]
        [SerializeField] float m_OrbitDays;

        [Header("Rotation sur soi")]
        [Tooltip("Ce qui tourne sur soi et s'incline (la sphère de l'astre ; pas l'ancrage, sinon tout ce qui est dessous tourne).")]
        [SerializeField] Transform m_Body;
        [Tooltip("Inclinés comme le corps sans tourner sur eux-mêmes (ex. l'anneau de Saturne).")]
        [SerializeField] Transform[] m_TiltOnly = new Transform[0];
        [Tooltip("Durée réelle d'un tour sur soi, en heures (période sidérale). Négatif = rétrograde (Vénus, Uranus). 0 = fixe.")]
        [SerializeField] float m_SpinHours;
        [Tooltip("Rotation synchrone : montre toujours la même face au centre (la Lune). Ignore la durée ci-dessus.")]
        [SerializeField] bool m_TidalLock;
        [Tooltip("Inclinaison de l'axe, en degrés ; l'axe garde sa direction pendant l'orbite (saisons).")]
        [SerializeField] float m_AxialTilt;
        [Tooltip("Direction vers laquelle l'axe penche, en degrés autour de la verticale du parent.")]
        [SerializeField] float m_TiltAzimuth;

        OrbitClock m_Clock;
        Vector3 m_Offset;          // position de départ par rapport au centre (repère du parent)
        float m_StartAngle;        // angle de départ autour du centre
        Quaternion m_BodyRest;
        Quaternion[] m_TiltRest;
        int m_StepFrame = -1;
        bool m_Ready;

        Vector3 m_RestLocal;

        public Transform Center => m_Center;

        /// <summary>Position posée dans le prefab (avant tout mouvement).</summary>
        public Vector3 RestLocalPosition => m_Ready ? m_RestLocal : transform.localPosition;

        void OnEnable()
        {
            m_Clock = GetComponentInParent<OrbitClock>();
            if (m_Clock == null)
            {
                Debug.LogWarning($"OrbitMotion « {name} » : pas d'OrbitClock dans les parents, immobile.", this);
                return;
            }
            if (m_Center != null && m_Center.parent != transform.parent)
                Debug.LogWarning($"OrbitMotion « {name} » : le centre « {m_Center.name} » n'a pas le même parent ; orbite calculée dans le repère du parent.", this);
            if (!m_Ready)
            {
                m_RestLocal = transform.localPosition;
                if (m_Center != null)
                {
                    // écart au centre AU REPOS : le centre a pu déjà bouger (ordre d'activation non garanti)
                    var centerRest = m_Center.TryGetComponent<OrbitMotion>(out var cm) && m_Center.parent == transform.parent
                        ? cm.RestLocalPosition : CenterLocal();
                    m_Offset = m_RestLocal - centerRest;
                    m_StartAngle = Mathf.Atan2(m_Offset.z, m_Offset.x) * Mathf.Rad2Deg;
                }
                if (m_Body != null) m_BodyRest = m_Body.localRotation;
                m_TiltRest = new Quaternion[m_TiltOnly.Length];
                for (int i = 0; i < m_TiltOnly.Length; i++)
                    if (m_TiltOnly[i] != null) m_TiltRest[i] = m_TiltOnly[i].localRotation;
                m_Ready = true;
            }
            Step();
        }

        void Update() => Step();

        /// <summary>Pose l'objet au temps de l'horloge (une fois par image ; le centre d'abord).</summary>
        public void Step()
        {
            if (!m_Ready || m_Clock == null || m_StepFrame == Time.frameCount) return;
            m_StepFrame = Time.frameCount;
            if (m_Center != null && m_Center.TryGetComponent<OrbitMotion>(out var parentMotion))
                parentMotion.Step();

            double t = m_Clock.Now;
            float orbitAngle = 0f;
            if (m_Center != null)
            {
                double period = m_Clock.OrbitSeconds(m_OrbitDays);
                // sens direct vu de dessus = angle croissant dans le plan XZ (x → z)
                orbitAngle = period == 0 ? 0f : Shown(OrbitClock.Angle(t, period));
                float a = (m_StartAngle + orbitAngle) * Mathf.Deg2Rad;
                float r = new Vector2(m_Offset.x, m_Offset.z).magnitude;
                transform.localPosition = CenterLocal() + new Vector3(Mathf.Cos(a) * r, m_Offset.y, Mathf.Sin(a) * r);
            }

            var tilt = Quaternion.AngleAxis(m_TiltAzimuth, Vector3.up) * Quaternion.AngleAxis(m_AxialTilt, Vector3.forward)
                       * Quaternion.AngleAxis(-m_TiltAzimuth, Vector3.up);
            if (m_Body != null)
            {
                float spin;
                if (m_TidalLock && m_Center != null)
                    spin = -orbitAngle;   // un tour sur soi par orbite : même face vers le centre
                else
                {
                    double sp = m_Clock.SpinSeconds(m_SpinHours);
                    spin = sp == 0 ? 0f : (sp > 0 ? -OrbitClock.Angle(t, sp) : OrbitClock.Angle(t, -sp));
                }
                // rotation Unity autour de +Y = sens horaire vu de dessus : angle négatif = sens direct
                m_Body.localRotation = tilt * Quaternion.AngleAxis(spin, Vector3.up) * m_BodyRest;
            }
            for (int i = 0; i < m_TiltOnly.Length; i++)
                if (m_TiltOnly[i] != null) m_TiltOnly[i].localRotation = tilt * m_TiltRest[i];
        }

        bool m_WasGathering;
        float m_GatherFrom, m_GatherLag;   // repris à chaque changement de sens : le mouvement reste continu
        float m_ShownAngle;

        // Angle montré : celui de l'horloge, ou ramené vers la place du prefab (OrbitClock.Gather).
        float Shown(float live)
        {
            var g = m_Clock.Gathered;
            if (m_Clock.Gathering != m_WasGathering)
            {
                m_WasGathering = m_Clock.Gathering;
                var now = Mathf.DeltaAngle(0f, m_ShownAngle);
                if (m_WasGathering) m_GatherFrom = g < 0.99f ? now / (1f - g) : 0f;
                else m_GatherLag = g > 0.01f ? Mathf.DeltaAngle(m_ShownAngle, live) / g : 0f;
            }
            return m_ShownAngle = g <= 0f && !m_WasGathering ? live : OrbitClock.GatheredAngle(m_WasGathering, g, live, m_GatherFrom, m_GatherLag);
        }

        Vector3 CenterLocal() =>
            m_Center.parent == transform.parent ? m_Center.localPosition
            : transform.parent != null ? transform.parent.InverseTransformPoint(m_Center.position) : m_Center.position;
    }
}
