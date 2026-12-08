using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Evaveo.MRKit.Core
{
    /// <summary>
    /// Draws prefabs many times, GPU-instanced (Kit, from Glade 2026-12-08): every enabled mesh renderer of a prefab
    /// (its materials, its offset inside the prefab) is drawn once per placement. The prefabs are read as they are in
    /// the project, so editing one shows on the next run; nothing is generated. Fill a <see cref="Batches"/> with
    /// <see cref="Add"/>, then call <see cref="Draw"/> every frame (Graphics.Render* lasts one frame).
    /// </summary>
    public sealed class PrefabInstancer
    {
        struct Part
        {
            public Mesh Mesh;
            public int SubMesh;
            public Material Material;
            public Matrix4x4 Local;
            public ShadowCastingMode Shadows;
        }

        /// <summary>Draw lists in the caller's space: per (mesh, submesh, material), the instance matrices.</summary>
        public sealed class Batches
        {
            internal readonly Dictionary<(Mesh mesh, int subMesh, Material material), (List<Matrix4x4> local, ShadowCastingMode shadows)> Lists = new();

            /// <summary>Instances queued (one per part of each placement).</summary>
            public int Count;

            /// <summary>Empties the lists, keeping their memory.</summary>
            public void Clear()
            {
                foreach (var list in Lists.Values)
                    list.local.Clear();
                Count = 0;
            }
        }

        const int k_MaxInstances = 1023;

        readonly Dictionary<GameObject, List<Part>> m_Parts = new();
        readonly Matrix4x4[] m_World = new Matrix4x4[k_MaxInstances];

        /// <summary>Queues <paramref name="prefab"/> at <paramref name="matrix"/>.</summary>
        /// <param name="material">Draw every part with this material instead of the prefab's (ex. a ghost), without shadows.</param>
        public void Add(Batches batches, GameObject prefab, Matrix4x4 matrix, Material material = null)
        {
            if (batches == null || prefab == null)
                return;
            foreach (var part in PartsOf(prefab))
            {
                var key = (part.Mesh, part.SubMesh, material != null ? material : part.Material);
                if (!batches.Lists.TryGetValue(key, out var list))
                    batches.Lists[key] = list = (new List<Matrix4x4>(), material != null ? ShadowCastingMode.Off : part.Shadows);
                list.local.Add(matrix * part.Local);
                batches.Count++;
            }
        }

        /// <summary>Queues the batches for this frame's cameras, placed by <paramref name="parent"/> (caller's space to world).</summary>
        public void Draw(Batches batches, Matrix4x4 parent, int layer)
        {
            foreach (var entry in batches.Lists)
            {
                var (mesh, subMesh, material) = entry.Key;
                var (local, shadows) = entry.Value;
                if (local.Count == 0 || mesh == null || material == null)
                    continue;
                var parameters = new RenderParams(material)
                {
                    layer = layer,
                    shadowCastingMode = shadows,
                    receiveShadows = shadows != ShadowCastingMode.Off,
                };
                if (!material.enableInstancing)
                {
                    // A material without GPU instancing ticked still draws, one instance at a time.
                    foreach (var matrix in local)
                        Graphics.RenderMesh(parameters, mesh, subMesh, parent * matrix);
                    continue;
                }
                for (var start = 0; start < local.Count; start += k_MaxInstances)
                {
                    var count = Mathf.Min(k_MaxInstances, local.Count - start);
                    for (var i = 0; i < count; i++)
                        m_World[i] = parent * local[start + i];
                    Graphics.RenderMeshInstanced(parameters, mesh, subMesh, m_World, count);
                }
            }
        }

        /// <summary>The prefab's renderers flattened once: mesh, submesh, material and offset from the prefab root.</summary>
        List<Part> PartsOf(GameObject prefab)
        {
            if (m_Parts.TryGetValue(prefab, out var parts))
                return parts;
            parts = new List<Part>();
            var root = prefab.transform.worldToLocalMatrix;
            foreach (var renderer in prefab.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (!renderer.enabled)
                    continue;
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null)
                    continue;
                var materials = renderer.sharedMaterials;
                for (var s = 0; s < filter.sharedMesh.subMeshCount; s++)
                {
                    var material = materials.Length == 0 ? null : materials[Mathf.Min(s, materials.Length - 1)];
                    if (material == null)
                        continue;
                    parts.Add(new Part
                    {
                        Mesh = filter.sharedMesh,
                        SubMesh = s,
                        Material = material,
                        Local = root * renderer.transform.localToWorldMatrix,
                        Shadows = renderer.shadowCastingMode,
                    });
                }
            }
            m_Parts[prefab] = parts;
            return parts;
        }
    }
}
