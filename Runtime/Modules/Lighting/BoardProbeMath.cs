using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Evaveo.MRKit.Lighting
{
    /// <summary>
    /// Calculs purs (testés) des light probes d'un plateau (<see cref="BoardLightProbes"/>, 2026-12-15) : rotation d'une
    /// harmonique sphérique L2 et mélange des probes voisines d'un point.
    /// </summary>
    public static class BoardProbeMath
    {
        /// <summary>Coefficients par probe (3 couleurs × 9).</summary>
        public const int Stride = 27;

        // Unity range ses coefficients déjà multipliés par les constantes de la base : f(d) = c0 + c1 y + c2 z + c3 x
        // + c4 xy + c5 yz + c6 (3z²-1) + c7 xz + c8 (x²-y²) (relevé par SphericalHarmonicsL2.Evaluate, 2026-12-15).
        const float KA = 1f;   // xy, yz, xz
        const float KB = 1f;   // 3z² - 1
        const float KC = 1f;   // x² - y²

        /// <summary>
        /// L'éclairage <paramref name="sh"/> tourné de <paramref name="rotation"/> : la lumière qui venait de la direction
        /// d vient ensuite de rotation·d. Exact : la bande 1 tourne comme un vecteur, la bande 2 comme une forme quadratique.
        /// </summary>
        public static SphericalHarmonicsL2 Rotate(SphericalHarmonicsL2 sh, Quaternion rotation)
        {
            var r = Matrix4x4.Rotate(rotation);
            var o = sh;
            for (var c = 0; c < 3; c++)
            {
                // bande 1 : f(d) = v·d, v = (x, y, z) = (c3, c1, c2)
                var v = r.MultiplyVector(new Vector3(sh[c, 3], sh[c, 1], sh[c, 2]));
                o[c, 3] = v.x; o[c, 1] = v.y; o[c, 2] = v.z;

                // bande 2 : f(d) = dᵀ M d (M symétrique, de trace nulle sur la sphère), M' = R M Rᵀ
                float c4 = sh[c, 4], c5 = sh[c, 5], c6 = sh[c, 6], c7 = sh[c, 7], c8 = sh[c, 8];
                var m = new Matrix4x4();
                m[0, 0] = -KB * c6 + KC * c8;
                m[1, 1] = -KB * c6 - KC * c8;
                m[2, 2] = 2f * KB * c6;
                m[0, 1] = m[1, 0] = 0.5f * KA * c4;
                m[1, 2] = m[2, 1] = 0.5f * KA * c5;
                m[0, 2] = m[2, 0] = 0.5f * KA * c7;
                m[3, 3] = 1f;
                var t = r * m * r.transpose;
                o[c, 4] = 2f * t[0, 1] / KA;
                o[c, 5] = 2f * t[1, 2] / KA;
                o[c, 7] = 2f * t[0, 2] / KA;
                o[c, 6] = t[2, 2] / (2f * KB);
                o[c, 8] = (t[0, 0] - t[1, 1]) / (2f * KC);
            }
            return o;
        }

        /// <summary>La probe <paramref name="index"/> de <paramref name="coefficients"/> (<see cref="Stride"/> par probe).</summary>
        public static SphericalHarmonicsL2 Read(float[] coefficients, int index)
        {
            var sh = new SphericalHarmonicsL2();
            var at = index * Stride;
            for (var c = 0; c < 3; c++)
                for (var i = 0; i < 9; i++)
                    sh[c, i] = coefficients[at + c * 9 + i];
            return sh;
        }

        public static void Write(SphericalHarmonicsL2 sh, float[] coefficients, int index)
        {
            var at = index * Stride;
            for (var c = 0; c < 3; c++)
                for (var i = 0; i < 9; i++)
                    coefficients[at + c * 9 + i] = sh[c, i];
        }

        /// <summary>
        /// L'éclairage au point <paramref name="p"/> : moyenne des <paramref name="neighbours"/> probes les plus proches,
        /// pondérées par l'inverse du carré de la distance (une probe sous le point = elle seule). Hors du nuage de
        /// probes, ce sont les plus proches qui comptent. False s'il n'y a aucune probe.
        /// </summary>
        public static bool Interpolate(IReadOnlyList<Vector3> positions, float[] coefficients, Vector3 p,
            out SphericalHarmonicsL2 result, int neighbours = 4)
        {
            result = new SphericalHarmonicsL2();
            var n = positions?.Count ?? 0;
            if (n == 0 || coefficients == null || coefficients.Length < n * Stride) return false;
            neighbours = Mathf.Clamp(neighbours, 1, Math.Min(8, n));

            Span<int> best = stackalloc int[8];
            Span<float> dist = stackalloc float[8];
            var count = 0;
            for (var i = 0; i < n; i++)
            {
                var d = (positions[i] - p).sqrMagnitude;
                if (count < neighbours) { best[count] = i; dist[count] = d; count++; }
                else
                {
                    var worst = 0;
                    for (var k = 1; k < count; k++) if (dist[k] > dist[worst]) worst = k;
                    if (d >= dist[worst]) continue;
                    best[worst] = i; dist[worst] = d;
                }
            }

            var total = 0f;
            for (var k = 0; k < count; k++)
            {
                if (dist[k] < 1e-8f) { result = Read(coefficients, best[k]); return true; }
                var w = 1f / dist[k];
                total += w;
                result += Read(coefficients, best[k]) * w;
            }
            result *= 1f / total;
            return true;
        }
    }
}
