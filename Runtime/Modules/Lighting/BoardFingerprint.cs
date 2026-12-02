using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Evaveo.MRKit.Lighting
{
    /// <summary>
    /// What a bake depends on, as one hash: every renderer's place in the prefab, mesh, materials, pose and on/off
    /// state. Taken at the bake and compared later to say « à jour » or « à recuire ». Order does not matter.
    /// </summary>
    public static class BoardFingerprint
    {
        public static string Compute(IEnumerable<(string path, string mesh, string materials, Matrix4x4 local, bool enabled)> renderers)
        {
            var lines = new List<string>();
            foreach (var r in renderers)
            {
                var m = r.local;
                var pose = string.Join(",", Enumerable.Range(0, 16).Select(i => m[i].ToString("F5", CultureInfo.InvariantCulture)));
                lines.Add($"{r.path}|{r.mesh}|{r.materials}|{pose}|{(r.enabled ? 1 : 0)}");
            }
            lines.Sort(System.StringComparer.Ordinal);
            using var sha = SHA1.Create();
            var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", lines)));
            return System.BitConverter.ToString(hash).Replace("-", "").Substring(0, 16);
        }
    }
}
