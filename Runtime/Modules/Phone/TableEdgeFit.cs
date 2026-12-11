using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.Phone
{
    /// <summary>Dessus de table proposé : rectangle horizontal (centre, cap, demi-tailles) à une hauteur donnée.</summary>
    public struct TableRect
    {
        public Vector3 Center;
        /// <summary>Cap (degrés autour de Y) de l'axe X local du rectangle.</summary>
        public float Yaw;
        /// <summary>Demi-largeur (X local) et demi-profondeur (Z local), en mètres.</summary>
        public Vector2 HalfSize;

        public Vector3 Corner(int i)
        {
            var sx = i == 0 || i == 3 ? -1f : 1f;
            var sz = i < 2 ? -1f : 1f;
            return Center + Quaternion.Euler(0f, Yaw, 0f) * new Vector3(sx * HalfSize.x, 0f, sz * HalfSize.y);
        }
    }

    /// <summary>
    /// Ajustement d'un dessus de table sur des points 3D de profondeur brute (logique pure, testée) :
    /// RANSAC sur la hauteur (les points hors du plan — sol, objets, bords bruités — sont écartés), moindres carrés
    /// sur les points gardés, puis rectangle d'aire minimale autour de leur enveloppe convexe (bords proposés).
    /// Et pose du plateau donnée par deux coins touchés d'un même bord, aimantés sur les coins proposés.
    /// </summary>
    public static class TableEdgeFit
    {
        /// <summary>
        /// Hauteur du dessus de table parmi <paramref name="points"/> : la hauteur qui regroupe le plus de points à
        /// ±<paramref name="tolerance"/> (RANSAC), affinée par la moyenne de ces points. Faux si trop peu de points.
        /// </summary>
        public static bool FitHeight(IReadOnlyList<Vector3> points, float tolerance, int minInliers, int iterations, int seed, out float height, List<Vector3> inliers)
        {
            height = 0f;
            inliers?.Clear();
            if (points == null || points.Count < minInliers)
                return false;
            var rng = new System.Random(seed);
            var best = 0;
            var bestY = 0f;
            for (var i = 0; i < iterations; i++)
            {
                var y = points[rng.Next(points.Count)].y;
                var count = 0;
                for (var p = 0; p < points.Count; p++)
                    if (Mathf.Abs(points[p].y - y) <= tolerance)
                        count++;
                if (count > best)
                {
                    best = count;
                    bestY = y;
                }
            }
            if (best < minInliers)
                return false;
            // Moindres carrés pour un plan horizontal = moyenne des hauteurs gardées.
            var sum = 0.0;
            var n = 0;
            for (var p = 0; p < points.Count; p++)
                if (Mathf.Abs(points[p].y - bestY) <= tolerance)
                {
                    sum += points[p].y;
                    n++;
                    inliers?.Add(points[p]);
                }
            height = (float)(sum / n);
            return true;
        }

        /// <summary>Enveloppe convexe (XZ, sens trigonométrique vu d'en haut) — chaîne monotone d'Andrew.</summary>
        public static List<Vector2> Hull(IReadOnlyList<Vector3> points)
        {
            var pts = new List<Vector2>(points.Count);
            foreach (var p in points)
                pts.Add(new Vector2(p.x, p.z));
            pts.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            var hull = new List<Vector2>();
            if (pts.Count < 3)
                return pts;
            for (var pass = 0; pass < 2; pass++)
            {
                var start = hull.Count;
                for (var k = 0; k < pts.Count; k++)
                {
                    var p = pts[pass == 0 ? k : pts.Count - 1 - k];
                    while (hull.Count >= start + 2 && Cross(hull[^2], hull[^1], p) <= 0f)
                        hull.RemoveAt(hull.Count - 1);
                    hull.Add(p);
                }
                hull.RemoveAt(hull.Count - 1);
            }
            return hull;
        }

        static float Cross(Vector2 o, Vector2 a, Vector2 b) => (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);

        /// <summary>Rectangle d'aire minimale contenant l'enveloppe (un côté du rectangle porte un côté de l'enveloppe).</summary>
        public static bool MinAreaRect(List<Vector2> hull, float height, out TableRect rect)
        {
            rect = default;
            if (hull == null || hull.Count < 3)
                return false;
            var bestArea = float.MaxValue;
            for (var i = 0; i < hull.Count; i++)
            {
                var e = hull[(i + 1) % hull.Count] - hull[i];
                if (e.sqrMagnitude < 1e-10f)
                    continue;
                var ux = e.normalized;
                var uz = new Vector2(-ux.y, ux.x);
                float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
                foreach (var p in hull)
                {
                    var x = Vector2.Dot(p, ux);
                    var z = Vector2.Dot(p, uz);
                    minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x);
                    minZ = Mathf.Min(minZ, z); maxZ = Mathf.Max(maxZ, z);
                }
                var area = (maxX - minX) * (maxZ - minZ);
                if (area >= bestArea)
                    continue;
                bestArea = area;
                var c = ux * ((minX + maxX) * 0.5f) + uz * ((minZ + maxZ) * 0.5f);
                // Axe X local = ux (dans le plan XZ du monde : x → X, y → Z) ; cap Unity mesuré de +Z vers +X.
                rect = new TableRect
                {
                    Center = new Vector3(c.x, height, c.y),
                    Yaw = Mathf.Atan2(-ux.y, ux.x) * Mathf.Rad2Deg,
                    HalfSize = new Vector2((maxX - minX) * 0.5f, (maxZ - minZ) * 0.5f),
                };
            }
            return bestArea < float.MaxValue;
        }

        /// <summary>Tout l'ajustement : hauteur puis rectangle. Faux si pas assez de points sur un même plan.</summary>
        public static bool Fit(IReadOnlyList<Vector3> points, float tolerance, int minInliers, out TableRect rect)
        {
            rect = default;
            var inliers = new List<Vector3>();
            return FitHeight(points, tolerance, minInliers, 64, 12345, out var h, inliers)
                   && MinAreaRect(Hull(inliers), h, out rect);
        }

        /// <summary>Le coin proposé le plus proche de <paramref name="point"/> s'il est à moins de <paramref name="radius"/>, sinon le point lui-même.</summary>
        public static Vector3 Snap(Vector3 point, TableRect? rect, float radius, out bool snapped)
        {
            snapped = false;
            if (rect is not { } r)
                return point;
            var best = point;
            var bestD = radius * radius;
            for (var i = 0; i < 4; i++)
            {
                var c = r.Corner(i);
                var d = new Vector2(c.x - point.x, c.z - point.z).sqrMagnitude;
                if (d <= bestD)
                {
                    bestD = d;
                    best = new Vector3(c.x, point.y, c.z);
                    snapped = true;
                }
            }
            return best;
        }

        /// <summary>
        /// Pose du plateau donnée par deux coins <paramref name="a"/>, <paramref name="b"/> d'un même bord, vus depuis
        /// <paramref name="viewer"/> : l'avant (Z) du plateau part du bord vers l'intérieur de la table (à l'opposé de
        /// celui qui regarde). Centre = celui du rectangle proposé s'il porte ce bord, sinon le milieu du bord reculé de
        /// <paramref name="inset"/> vers l'intérieur.
        /// </summary>
        public static Pose PoseFromEdge(Vector3 a, Vector3 b, Vector3 viewer, TableRect? rect, float inset)
        {
            var mid = (a + b) * 0.5f;
            var edge = Vector3.ProjectOnPlane(b - a, Vector3.up);
            var inward = edge.sqrMagnitude < 1e-8f ? Vector3.forward : Vector3.Cross(edge.normalized, Vector3.up);
            var toViewer = Vector3.ProjectOnPlane(viewer - mid, Vector3.up);
            if (Vector3.Dot(inward, toViewer) > 0f)
                inward = -inward;
            var centre = mid + inward * inset;
            if (rect is { } r)
            {
                var d = Vector3.ProjectOnPlane(r.Center - mid, Vector3.up);
                // Le rectangle est du bon côté du bord et le bord touché en est bien un côté (centre ≈ à mi-profondeur).
                if (Vector3.Dot(d, inward) > 0.05f && Vector3.ProjectOnPlane(d - inward * Vector3.Dot(d, inward), Vector3.up).magnitude < 0.1f)
                    centre = new Vector3(r.Center.x, mid.y, r.Center.z);
            }
            return new Pose(centre, Quaternion.LookRotation(inward, Vector3.up));
        }
    }
}
