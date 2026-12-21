using System;
using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.Diorama
{
    /// <summary>
    /// Apparition en séquence d'une maquette (système solaire : le Soleil s'allume, puis les planètes une à une). Chaque
    /// élément, à son heure : son tracé (un <see cref="LineRenderer"/>, ex. l'orbite) se dessine comme au crayon, en
    /// partant de l'objet ; l'objet apparaît en « dissous aquarelle » (propriété <c>_Reveal</c> du shader DA_Aquarelle,
    /// la couleur part du côté tourné vers <see cref="m_Origin"/>) ; ses lumières montent ; ses objets « grandir »
    /// s'ouvrent ; ses objets « après » s'allument (étiquette). Les mouvements (<c>OrbitMotion</c>) ne sont pas touchés :
    /// les astres apparaissent déjà en mouvement, le tracé part de là où est l'objet quand il commence.
    /// <para>
    /// À brancher sur un <c>StateTarget</c> (<c>Entered</c> de la valeur d'ouverture → <see cref="Play"/>, des autres →
    /// <see cref="Finish"/>), ou <see cref="m_PlayOnStart"/> pour essayer dans une scène sans contenu. Rien n'est
    /// modélisé : les matériaux restent intacts (bloc de propriétés par renderer), les tracés reprennent leurs points.
    /// </para>
    /// </summary>
    public sealed class PaintedReveal : MonoBehaviour
    {
        [Serializable]
        public sealed class Item
        {
            [Tooltip("Nom (lisibilité seulement).")]
            public string Name;
            [Tooltip("Départ, en secondes depuis le début de la séquence.")]
            public float Start;
            [Tooltip("Objet qui apparaît : ses renderers au shader DA_Aquarelle (_Reveal) se peignent ; les autres sont laissés.")]
            public Transform Target;
            [Tooltip("Tracé dessiné avant l'objet, à partir du point le plus proche de lui (ex. l'orbite). Facultatif.")]
            public LineRenderer Trace;
            [Tooltip("Lumières qui montent de 0 à leur intensité pendant l'apparition.")]
            public Light[] Lights = Array.Empty<Light>();
            [Tooltip("Objets allumés au début de l'apparition, qui grandissent de 0 à leur échelle (ex. halo).")]
            public Transform[] Grow = Array.Empty<Transform>();
            [Tooltip("Objets montrés à la fin de l'apparition (ex. étiquette du nom).")]
            public GameObject[] ShowAfter = Array.Empty<GameObject>();
        }

        [SerializeField] Item[] m_Items = Array.Empty<Item>();
        [Tooltip("Vers où la couleur part sur chaque objet (ex. le Soleil). Vide = du haut.")]
        [SerializeField] Transform m_Origin;
        [Tooltip("Jouer au démarrage (essai dans une scène sans contenu). Sinon : Play() par un StateTarget.")]
        [SerializeField] bool m_PlayOnStart;
        [Tooltip("Tout cacher au démarrage, en attendant Play() (sinon tout reste visible jusqu'à Play()).")]
        [SerializeField] bool m_HideOnStart = true;

        [Header("Durées (s)")]
        [Tooltip("Tracé dessiné en entier.")]
        [SerializeField, Min(0f)] float m_TraceDuration = 1.2f;
        [Tooltip("Début de l'apparition de l'objet, après le début du tracé.")]
        [SerializeField, Min(0f)] float m_RevealDelay = 0.9f;
        [Tooltip("Apparition de l'objet (dissous aquarelle, lumières, grandir).")]
        [SerializeField, Min(0.01f)] float m_RevealDuration = 1.4f;

        static readonly int k_Reveal = Shader.PropertyToID("_Reveal");
        static readonly int k_RevealDir = Shader.PropertyToID("_RevealDir");

        sealed class State
        {
            public readonly List<Renderer> Renderers = new List<Renderer>();
            public float[] Intensities;
            public Vector3[] Scales;
            public Vector3[] Raw;
            public Vector3[] Points;   // ordre du tracé, fixé quand il commence
            public bool Loop;
            public bool Shown;
        }

        State[] m_States;
        MaterialPropertyBlock m_Block;
        float m_T = -1f;

        /// <summary>La séquence est en cours.</summary>
        public bool Playing => m_T >= 0f;

        void Start()
        {
            Capture();
            if (m_PlayOnStart) Play();
            else if (m_HideOnStart) ApplyAt(0f, true);
        }

        /// <summary>Rejoue la séquence depuis le début (tout est d'abord caché).</summary>
        public void Play()
        {
            Capture();
            foreach (var s in m_States) { s.Points = null; s.Shown = false; }
            m_T = 0f;
            ApplyAt(0f, true);
        }

        /// <summary>Saute à la fin : tout visible, tout en mouvement (étapes suivantes, arrivée en cours de route).</summary>
        public void Finish()
        {
            Capture();
            m_T = -1f;
            ApplyAt(float.MaxValue, false);
        }

        void Update()
        {
            if (m_T < 0f) return;
            m_T += Time.deltaTime;
            ApplyAt(m_T, false);
            if (m_T > EndTime()) m_T = -1f;
        }

        float EndTime()
        {
            float end = 0f;
            foreach (var item in m_Items)
                if (item != null) end = Mathf.Max(end, item.Start + RevealStart(item) + m_RevealDuration);
            return end;
        }

        float RevealStart(Item item) => item.Trace != null ? m_RevealDelay : 0f;

        void Capture()
        {
            if (m_States != null) return;
            m_States = new State[m_Items.Length];
            for (int i = 0; i < m_Items.Length; i++)
            {
                var item = m_Items[i];
                var s = m_States[i] = new State();
                if (item == null) continue;
                if (item.Target != null)
                    foreach (var r in item.Target.GetComponentsInChildren<Renderer>(true))
                        if (r.sharedMaterial != null && r.sharedMaterial.HasProperty(k_Reveal)) s.Renderers.Add(r);
                s.Intensities = Array.ConvertAll(item.Lights, l => l != null ? l.intensity : 0f);
                s.Scales = Array.ConvertAll(item.Grow, g => g != null ? g.localScale : Vector3.one);
                if (item.Trace != null)
                {
                    s.Loop = item.Trace.loop;
                    s.Raw = new Vector3[item.Trace.positionCount];
                    item.Trace.GetPositions(s.Raw);
                }
            }
        }

        // Fait commencer le tracé au point le plus proche de l'objet : le crayon part de lui et y revient.
        static Vector3[] StartNearest(LineRenderer line, Vector3[] points, bool loop, Transform target)
        {
            if (target == null || points.Length < 2 || !loop) return points;
            var p = line.useWorldSpace ? target.position : line.transform.InverseTransformPoint(target.position);
            int best = 0;
            float bestD = float.MaxValue;
            for (int i = 0; i < points.Length; i++)
            {
                float d = (points[i] - p).sqrMagnitude;
                if (d < bestD) { bestD = d; best = i; }
            }
            var ordered = new Vector3[points.Length];
            for (int i = 0; i < points.Length; i++) ordered[i] = points[(best + i) % points.Length];
            return ordered;
        }

        void ApplyAt(float t, bool reset)
        {
            m_Block ??= new MaterialPropertyBlock();
            for (int i = 0; i < m_Items.Length; i++)
            {
                var item = m_Items[i];
                var s = m_States[i];
                if (item == null) continue;
                float local = t - item.Start;

                if (item.Trace != null && s.Raw != null)
                {
                    // l'objet tourne déjà : le crayon part de là où il est quand le tracé commence
                    if (s.Points == null && local >= 0f) s.Points = StartNearest(item.Trace, s.Raw, s.Loop, item.Target);
                    DrawTrace(item.Trace, s, Mathf.Clamp01(local / Mathf.Max(0.01f, m_TraceDuration)));
                }

                float k = Mathf.Clamp01((local - RevealStart(item)) / m_RevealDuration);
                SetReveal(s, item.Target, k);
                float ease = 1f - (1f - k) * (1f - k);
                for (int j = 0; j < item.Lights.Length; j++)
                    if (item.Lights[j] != null) item.Lights[j].intensity = s.Intensities[j] * ease;
                for (int j = 0; j < item.Grow.Length; j++)
                {
                    var g = item.Grow[j];
                    if (g == null) continue;
                    g.localScale = s.Scales[j] * EaseOutBack(k);
                    if (g.gameObject.activeSelf != k > 0f) g.gameObject.SetActive(k > 0f);
                }

                bool done = k >= 1f;
                if (done != s.Shown || reset)
                {
                    s.Shown = done;
                    foreach (var go in item.ShowAfter)
                        if (go != null && go.activeSelf != done) go.SetActive(done);
                }
            }
        }

        static float EaseOutBack(float k)
        {
            const float c1 = 1.4f, c3 = c1 + 1f;
            float x = k - 1f;
            return 1f + c3 * x * x * x + c1 * x * x;
        }

        static void DrawTrace(LineRenderer line, State s, float k)
        {
            var points = s.Points ?? s.Raw;
            int n = points.Length;
            if (k >= 1f)
            {
                line.loop = s.Loop;
                line.positionCount = n;
                line.SetPositions(points);
                return;
            }
            line.loop = false;
            int segments = s.Loop ? n : n - 1;
            float f = k * segments;
            int whole = Mathf.FloorToInt(f);
            if (k <= 0f || segments <= 0)
            {
                line.positionCount = 0;
                return;
            }
            line.positionCount = whole + 2;
            for (int i = 0; i <= whole; i++) line.SetPosition(i, points[i % n]);
            line.SetPosition(whole + 1, Vector3.Lerp(points[whole % n], points[(whole + 1) % n], f - whole));
        }

        void SetReveal(State s, Transform target, float k)
        {
            foreach (var r in s.Renderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(m_Block);
                m_Block.SetFloat(k_Reveal, k);
                var dir = Vector3.up;
                if (m_Origin != null)
                {
                    var toOrigin = r.transform.InverseTransformDirection(m_Origin.position - r.transform.position);
                    if (toOrigin.sqrMagnitude > 1e-8f) dir = toOrigin.normalized;
                }
                m_Block.SetVector(k_RevealDir, dir);
                r.SetPropertyBlock(m_Block);
            }
        }
    }
}
