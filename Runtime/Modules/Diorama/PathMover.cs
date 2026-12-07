using System;
using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.Diorama
{
    /// <summary>
    /// fait circuler un véhicule en boucle le long d'une suite de points (repère local du parent,
    /// en mètres à l'échelle 1). Un tronçon va d'un arrêt au suivant (ou d'un changement de sens) ; il est lissé
    /// (Catmull-Rom centripète) et parcouru avec un profil de vitesse réaliste : vitesse cible par point (le
    /// constructeur la baisse dans les virages), accélération et freinage limités, arrêt en fin de tronçon.
    ///
    /// Semi-remorque (<see cref="trailerAxle"/> &gt; 0) : la racine est la sellette.
    ///  - marche avant : les points sont ceux de la sellette ; l'essieu de remorque est traîné (il avance
    ///    toujours vers la sellette), d'où une remorque qui coupe l'intérieur des virages ;
    ///  - marche arrière : les points sont ceux de l'**essieu de remorque** — c'est la remorque qui guide,
    ///    comme pour une mise à quai ; la sellette en découle, et le tracteur suit la sellette.
    /// Pente : avec un sol (<see cref="ground"/>, le mesh de route), la hauteur et l'inclinaison avant / arrière viennent
    /// du sol sous les essieux — tracteur entre ses essieux, remorque entre la sellette et ses essieux (rampes de quai).
    /// Tout est précalculé : la pose (tracteur et remorque) ne dépend que du temps (Editor, tournage, décalages).
    /// Ne bouge qu'en Play ; en Editor, <see cref="ApplyPose"/> pose le véhicule à un instant donné.
    /// </summary>
    public class PathMover : MonoBehaviour
    {
        [Serializable]
        public struct Waypoint
        {
            [Tooltip("Position locale au parent (m). Semi en marche arrière : position de l'essieu de remorque.")] public Vector3 position;
            [Tooltip("Vitesse cible en arrivant à ce point (m/s, échelle 1).")] public float speed;
            [Tooltip("Le tronçon qui mène à ce point se fait en marche arrière.")] public bool reverse;
            [Tooltip("Arrêt à ce point (s). 0 = simple point de passage.")] public float wait;
        }

        public List<Waypoint> waypoints = new List<Waypoint>();
        [Tooltip("Décalage dans la boucle (s), pour désynchroniser les véhicules.")] public float timeOffset;
        [Tooltip("Durée totale de la boucle (s). Si elle dépasse le trajet, le véhicule est masqué au dernier point le temps restant. " +
                 "Une même durée pour tous les véhicules garde leurs croisements identiques d'un cycle à l'autre.")]
        public float loopDuration;
        [Tooltip("Accélération et freinage (m/s²).")] public float acceleration = 1.5f;
        [Tooltip("Multiplie toutes les vitesses.")] public float speedMultiplier = 1f;
        [Tooltip("Cap du modèle : 0 si son avant est +z, -90 si son avant est +x.")] public float modelYaw;
        [Tooltip("Rotation propre du modèle, appliquée après le cap (ex. pivot FBX).")] public Vector3 modelEuler;
        [Tooltip("Semi-remorque : distance sellette → essieux de remorque (m). 0 = véhicule rigide.")] public float trailerAxle;

        [Header("Sol")]
        [Tooltip("Surface de roulement (mesh de route), pour information : ses triangles sont copiés par SetGround " +
                 "(un mesh non lisible n'est pas accessible en Play). Vide = hauteur des points, véhicule à plat.")]
        public Mesh ground;
        [Tooltip("Position du mesh de sol dans le repère du parent.")] public Vector3 groundOffset;
        [SerializeField, HideInInspector] Vector3[] groundTriangles = new Vector3[0];   // repère du parent, 3 sommets par triangle
        [Tooltip("Essieux avant et arrière : distance à la racine le long de l'avant (m ; arrière négatif ou nul).")]
        public float frontAxle = 1.3f, rearAxle = -1.3f;

        const float SampleStep = 0.25f;   // pas d'échantillonnage des trajets (m)
        const float BlendLength = 12f;    // raccord d'un semi qui repart de son état réel (m)

        struct Leg
        {
            public List<Vector3> pos;      // racine (sellette pour un semi)
            public List<float> yaw, trailer, pitch, trailerPitch, time;
            public float duration, wait;
        }

        List<Leg> legs;
        List<(int leg, int sample)> waypointSample;
        float startWait, duration;
        Renderer[] renderers;
        bool shown = true;

        /// Cap de la remorque à la dernière pose appliquée (°, repère du parent ; NaN si véhicule rigide).
        public float TrailerYaw { get; private set; } = float.NaN;
        /// Inclinaison de la remorque (°, > 0 = avant plus haut que l'arrière) à la dernière pose appliquée.
        public float TrailerPitch { get; private set; }
        /// Durée du trajet seul (s).
        public float Duration { get { Build(); return duration; } }
        /// Durée de la boucle (s) : le trajet, ou loopDuration si elle est plus longue.
        public float Period { get { Build(); return Mathf.Max(duration, loopDuration); } }

        void OnValidate() { legs = null; tris = null; }

        /// À appeler après avoir modifié les points ou le sol par script.
        public void Rebuild() { legs = null; tris = null; }

        /// Sol de roulement : copie les triangles du mesh (Editor : un mesh importé sans lecture/écriture n'est lisible
        /// qu'en Editor), posés à offset dans le repère du parent.
        public void SetGround(Mesh mesh, Vector3 offset)
        {
            ground = mesh; groundOffset = offset;
            if (!mesh) { groundTriangles = new Vector3[0]; Rebuild(); return; }
            var v = mesh.vertices; var t = mesh.triangles;
            groundTriangles = new Vector3[t.Length];
            for (int i = 0; i < t.Length; i++) groundTriangles[i] = v[t[i]] + offset;
            Rebuild();
        }

        void Update()
        {
            if (Application.isPlaying) ApplyPose(Time.time + timeOffset);
        }

        public void ApplyPose(float time)
        {
            if (!Evaluate(time, out var pos, out float yaw, out float trailer, out float pitch, out float trailerPitch, out bool visible)) return;
            transform.localPosition = pos;
            // cap, puis inclinaison autour de l'axe droit du véhicule, puis orientation propre du modèle
            transform.localRotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(-pitch, 0f, 0f) * Quaternion.Euler(0f, modelYaw, 0f) * Quaternion.Euler(modelEuler);
            TrailerYaw = trailer;
            TrailerPitch = trailerPitch;
            if (visible != shown)
            {
                if (renderers == null) renderers = GetComponentsInChildren<Renderer>(true);
                // Un renderer ajouté puis détruit par un autre script (copies hologramme de l'apparition du plateau) : ignoré.
                foreach (var r in renderers) if (r) r.enabled = visible;
                shown = visible;
            }
        }

        /// Pose à un instant donné, sans rien modifier. yaw = cap de l'avant du véhicule (°).
        public bool Evaluate(float time, out Vector3 pos, out float yaw, out bool visible) => Evaluate(time, out pos, out yaw, out _, out visible);

        /// Pose à un instant donné ; trailerYaw = cap de la remorque (°), NaN pour un véhicule rigide.
        public bool Evaluate(float time, out Vector3 pos, out float yaw, out float trailerYaw, out bool visible) =>
            Evaluate(time, out pos, out yaw, out trailerYaw, out _, out _, out visible);

        /// Pose complète : inclinaisons (°, > 0 = avant plus haut) du véhicule et de la remorque.
        public bool Evaluate(float time, out Vector3 pos, out float yaw, out float trailerYaw, out float pitch, out float trailerPitch, out bool visible)
        {
            Build();
            pos = default; yaw = 0; trailerYaw = float.NaN; pitch = trailerPitch = 0; visible = true;
            if (legs.Count == 0 || duration <= 0) return false;
            float t = Mathf.Repeat(time, Period);
            var last = legs[legs.Count - 1];
            if (t > duration) { visible = false; Pose(last, last.duration, out pos, out yaw, out trailerYaw, out pitch, out trailerPitch); return true; }
            if (t < startWait) { Pose(legs[0], 0f, out pos, out yaw, out trailerYaw, out pitch, out trailerPitch); return true; }
            t -= startWait;
            foreach (var leg in legs)
            {
                if (t <= leg.duration) { Pose(leg, t, out pos, out yaw, out trailerYaw, out pitch, out trailerPitch); return true; }
                t -= leg.duration;
                if (t <= leg.wait) { Pose(leg, leg.duration, out pos, out yaw, out trailerYaw, out pitch, out trailerPitch); return true; }
                t -= leg.wait;
            }
            Pose(last, last.duration, out pos, out yaw, out trailerYaw, out pitch, out trailerPitch);
            return true;
        }

        /// Instant (s, depuis le début de la boucle) où le véhicule passe au point <paramref name="index"/>.
        public float TimeAtWaypoint(int index)
        {
            Build();
            if (index <= 0 || waypointSample.Count == 0) return startWait;
            var (li, si) = waypointSample[Mathf.Min(index, waypointSample.Count - 1)];
            float t = startWait;
            for (int i = 0; i < li; i++) t += legs[i].duration + legs[i].wait;
            return t + legs[li].time[si];
        }

        // ------------------------------------------------------------------ construction

        void Build()
        {
            if (legs != null) return;
            legs = new List<Leg>();
            waypointSample = new List<(int, int)> { (0, 0) };
            duration = 0;
            if (waypoints.Count < 2) return;
            startWait = waypoints[0].wait;
            duration = startWait;
            bool articulated = trailerAxle > 0f;
            // état courant d'un semi : sellette, essieu de remorque, cap du tracteur
            Vector3 root = waypoints[0].position, axle = default;
            float tractorYaw = float.NaN;
            bool hasState = false;
            int start = 0;
            for (int i = 1; i < waypoints.Count; i++)
            {
                bool end = i == waypoints.Count - 1 || waypoints[i].wait > 0 || waypoints[i + 1].reverse != waypoints[i].reverse;
                if (!end) continue;
                bool reverse = waypoints[i].reverse;
                // un semi repart de son état réel : la sellette en marche avant, l'essieu en marche arrière. Le premier point
                // du tronçon est son départ prévu ; l'écart (quelques centimètres : la remorque n'est jamais tout à fait dans
                // l'axe) est réparti sur les BlendLength premiers mètres, sinon il ferait un coup de volant et la sellette sauterait.
                bool fromState = articulated && hasState && i > start + 1;
                var origin = fromState ? (reverse ? axle : root) : waypoints[start].position;
                var pts = new List<Vector3> { origin };
                var speeds = new List<float> { 0f };
                var ptOf = new int[i - start + 1];   // point du chemin correspondant à chaque point de passage
                var delta = Vector3.zero;
                int first = start + 1;
                if (fromState) { delta = origin - waypoints[start + 1].position; delta.y = 0; first = start + 2; }
                float run = 0f;
                for (int k = first; k <= i; k++)
                {
                    run += Vector3.Distance(waypoints[k - 1].position, waypoints[k].position);
                    float w = 1f - Mathf.SmoothStep(0f, 1f, run / BlendLength);
                    pts.Add(waypoints[k].position + delta * w); speeds.Add(Mathf.Max(0.1f, waypoints[k].speed) * speedMultiplier);
                    ptOf[k - start] = pts.Count - 1;
                }
                Sample(pts, speeds, out var path, out var target, out var firstSampleOf);
                var leg = new Leg { pos = new List<Vector3>(), yaw = new List<float>(), trailer = new List<float>(),
                                    pitch = new List<float>(), trailerPitch = new List<float>(), wait = waypoints[i].wait };
                int n = path.Count;
                for (int s = 0; s < n; s++)
                {
                    var d = Tangent(path, s);
                    float travel = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                    if (!articulated)
                    {
                        leg.pos.Add(path[s]); leg.yaw.Add(reverse ? travel + 180f : travel); leg.trailer.Add(float.NaN);
                        continue;
                    }
                    if (!reverse)
                    {
                        // sellette sur le chemin, essieu traîné vers elle
                        var k = path[s];
                        if (!hasState) { axle = k - d * trailerAxle; hasState = true; }
                        var dir = k - axle; dir.y = 0;
                        dir = dir.sqrMagnitude > 1e-8f ? dir.normalized : d;
                        axle = k - dir * trailerAxle;
                        tractorYaw = travel;
                        leg.pos.Add(k); leg.yaw.Add(travel); leg.trailer.Add(Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg);
                    }
                    else
                    {
                        // essieu sur le chemin ; l'avant de la remorque est à l'opposé du déplacement ; la sellette en découle
                        var a = path[s];
                        var front = -d;
                        var k = a + front * trailerAxle;
                        if (s > 0)
                        {
                            var dk = k - leg.pos[s - 1]; dk.y = 0;
                            if (dk.sqrMagnitude > 1e-10f) tractorYaw = Mathf.Atan2(-dk.x, -dk.z) * Mathf.Rad2Deg;   // le tracteur recule
                        }
                        if (float.IsNaN(tractorYaw)) tractorYaw = Mathf.Atan2(front.x, front.z) * Mathf.Rad2Deg;
                        axle = a; hasState = true;
                        leg.pos.Add(k); leg.yaw.Add(tractorYaw); leg.trailer.Add(Mathf.Atan2(front.x, front.z) * Mathf.Rad2Deg);
                    }
                }
                if (articulated) root = leg.pos[n - 1];
                Settle(leg);
                leg.time = Timing(path, target, out leg.duration);
                for (int k = start + 1; k <= i; k++) waypointSample.Add((legs.Count, firstSampleOf[ptOf[k - start]]));
                legs.Add(leg);
                duration += leg.duration + leg.wait;
                start = i;
            }
        }

        // ------------------------------------------------------------------ sol

        List<(Vector3 a, Vector3 b, Vector3 c)> tris;
        Dictionary<(int, int), List<int>> cells;
        const float CellSize = 8f;

        /// Pose les échantillons sur le sol : hauteur de la racine et inclinaisons, d'après le sol sous les essieux.
        void Settle(Leg leg)
        {
            for (int s = 0; s < leg.pos.Count; s++)
            {
                float pitch = 0f, tp = 0f;
                var p = leg.pos[s];
                if (GroundHeight(p.x, p.z, out _))
                {
                    float yr = leg.yaw[s] * Mathf.Deg2Rad;
                    var f = new Vector3(Mathf.Sin(yr), 0f, Mathf.Cos(yr));
                    float wb = Mathf.Max(0.1f, frontAxle - rearAxle);
                    float hf = Height(p + f * frontAxle, p.y), hr = Height(p + f * rearAxle, p.y);
                    pitch = Mathf.Atan2(hf - hr, wb) * Mathf.Rad2Deg;
                    p.y = Mathf.Lerp(hr, hf, -rearAxle / wb);         // racine sur la droite qui joint les deux essieux
                    if (!float.IsNaN(leg.trailer[s]))
                    {
                        float ty = leg.trailer[s] * Mathf.Deg2Rad;
                        float ha = Height(p - new Vector3(Mathf.Sin(ty), 0f, Mathf.Cos(ty)) * trailerAxle, p.y);
                        tp = Mathf.Atan2(p.y - ha, trailerAxle) * Mathf.Rad2Deg;   // de la sellette aux essieux de remorque
                    }
                    leg.pos[s] = p;
                }
                leg.pitch.Add(pitch); leg.trailerPitch.Add(tp);
            }
        }

        float Height(Vector3 p, float fallback) => GroundHeight(p.x, p.z, out float h) ? h : fallback;

        /// Hauteur du sol (repère du parent) sous (x, z) : triangle du mesh qui contient le point, en vue de dessus.
        public bool GroundHeight(float x, float z, out float h)
        {
            h = 0f;
            if (groundTriangles == null || groundTriangles.Length < 3) return false;
            if (tris == null)
            {
                tris = new List<(Vector3, Vector3, Vector3)>();
                cells = new Dictionary<(int, int), List<int>>();
                var g = groundTriangles;
                for (int i = 0; i + 2 < g.Length; i += 3)
                {
                    Vector3 a = g[i], b = g[i + 1], c = g[i + 2];
                    int id = tris.Count; tris.Add((a, b, c));
                    int x0 = Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) / CellSize), x1 = Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) / CellSize);
                    int z0 = Mathf.FloorToInt(Mathf.Min(a.z, Mathf.Min(b.z, c.z)) / CellSize), z1 = Mathf.FloorToInt(Mathf.Max(a.z, Mathf.Max(b.z, c.z)) / CellSize);
                    for (int cx = x0; cx <= x1; cx++)
                        for (int cz = z0; cz <= z1; cz++)
                        {
                            if (!cells.TryGetValue((cx, cz), out var l)) cells[(cx, cz)] = l = new List<int>();
                            l.Add(id);
                        }
                }
            }
            if (!cells.TryGetValue((Mathf.FloorToInt(x / CellSize), Mathf.FloorToInt(z / CellSize)), out var list)) return false;
            foreach (int id in list)
            {
                var (a, b, c) = tris[id];
                float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                if (Mathf.Abs(d) < 1e-9f) continue;
                float u = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / d;
                float w = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / d;
                if (u < -1e-4f || w < -1e-4f || u + w > 1f + 1e-4f) continue;
                h = u * a.y + w * b.y + (1 - u - w) * c.y;
                return true;
            }
            return false;
        }

        static Vector3 Tangent(List<Vector3> p, int s)
        {
            var d = s < p.Count - 1 ? p[s + 1] - p[s] : p[s] - p[s - 1];
            d.y = 0;
            return d.sqrMagnitude > 1e-12f ? d.normalized : Vector3.forward;
        }

        /// Échantillonne le chemin (pas ≈ SampleStep) ; vitesse cible = celle du point d'arrivée du segment.
        static void Sample(List<Vector3> p, List<float> speeds, out List<Vector3> path, out List<float> target, out int[] firstSampleOf)
        {
            path = new List<Vector3> { p[0] };
            target = new List<float> { speeds.Count > 1 ? speeds[1] : 1f };
            firstSampleOf = new int[p.Count];
            for (int i = 0; i < p.Count - 1; i++)
            {
                Vector3 p1 = p[i], p2 = p[i + 1];
                // aux extrémités, point fantôme symétrique (évite un nœud de longueur nulle)
                Vector3 p0 = i > 0 ? p[i - 1] : 2 * p1 - p2, p3 = i + 2 < p.Count ? p[i + 2] : 2 * p2 - p1;
                int n = Mathf.Max(2, Mathf.CeilToInt(Vector3.Distance(p1, p2) / SampleStep));
                for (int s = 1; s <= n; s++) { path.Add(Centripetal(p0, p1, p2, p3, s / (float)n)); target.Add(speeds[i + 1]); }
                firstSampleOf[i + 1] = path.Count - 1;
            }
        }

        /// Profil de vitesse : départ et arrivée à l'arrêt, vitesse ≤ cible, accélération et freinage limités.
        List<float> Timing(List<Vector3> path, List<float> target, out float total)
        {
            int n = path.Count;
            float a = Mathf.Max(0.05f, acceleration);
            var v = new float[n];
            var ds = new float[n];
            for (int i = 1; i < n; i++) { var d = path[i] - path[i - 1]; d.y = 0; ds[i] = d.magnitude; }
            for (int i = 0; i < n; i++) v[i] = target[i];
            v[0] = 0f; v[n - 1] = 0f;
            for (int i = 1; i < n; i++) v[i] = Mathf.Min(v[i], Mathf.Sqrt(v[i - 1] * v[i - 1] + 2 * a * ds[i]));
            for (int i = n - 2; i >= 0; i--) v[i] = Mathf.Min(v[i], Mathf.Sqrt(v[i + 1] * v[i + 1] + 2 * a * ds[i + 1]));
            var t = new List<float>(n) { 0f };
            for (int i = 1; i < n; i++)
            {
                float vm = v[i - 1] + v[i];
                t.Add(t[i - 1] + (vm > 1e-5f ? 2f * ds[i] / vm : 0f));
            }
            total = t[n - 1];
            return t;
        }

        /// Catmull-Rom centripète (Barry-Goldman, alpha 0,5) entre p1 et p2. La version uniforme faisait des boucles
        /// (le véhicule reculait et faisait demi-tour en une fraction de seconde) quand deux tronçons voisins ont des
        /// longueurs très différentes.
        static Vector3 Centripetal(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float u)
        {
            float t0 = 0f;
            float t1 = t0 + Mathf.Max(1e-4f, Mathf.Sqrt(Vector3.Distance(p0, p1)));
            float t2 = t1 + Mathf.Max(1e-4f, Mathf.Sqrt(Vector3.Distance(p1, p2)));
            float t3 = t2 + Mathf.Max(1e-4f, Mathf.Sqrt(Vector3.Distance(p2, p3)));
            float t = Mathf.Lerp(t1, t2, u);
            var a1 = (t1 - t) / (t1 - t0) * p0 + (t - t0) / (t1 - t0) * p1;
            var a2 = (t2 - t) / (t2 - t1) * p1 + (t - t1) / (t2 - t1) * p2;
            var a3 = (t3 - t) / (t3 - t2) * p2 + (t - t2) / (t3 - t2) * p3;
            var b1 = (t2 - t) / (t2 - t0) * a1 + (t - t0) / (t2 - t0) * a2;
            var b2 = (t3 - t) / (t3 - t1) * a2 + (t - t1) / (t3 - t1) * a3;
            return (t2 - t) / (t2 - t1) * b1 + (t - t1) / (t2 - t1) * b2;
        }

        static void Pose(Leg leg, float t, out Vector3 pos, out float yaw, out float trailer, out float pitch, out float trailerPitch)
        {
            int i = leg.time.BinarySearch(t);
            if (i < 0) i = ~i;
            i = Mathf.Clamp(i, 1, leg.time.Count - 1);
            float seg = leg.time[i] - leg.time[i - 1];
            float u = seg > 1e-6f ? Mathf.Clamp01((t - leg.time[i - 1]) / seg) : 1f;
            pos = Vector3.Lerp(leg.pos[i - 1], leg.pos[i], u);
            yaw = Mathf.LerpAngle(leg.yaw[i - 1], leg.yaw[i], u);
            trailer = float.IsNaN(leg.trailer[i]) ? float.NaN : Mathf.LerpAngle(leg.trailer[i - 1], leg.trailer[i], u);
            pitch = Mathf.Lerp(leg.pitch[i - 1], leg.pitch[i], u);
            trailerPitch = Mathf.Lerp(leg.trailerPitch[i - 1], leg.trailerPitch[i], u);
        }
    }
}
