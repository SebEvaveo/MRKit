using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Merges the static meshes of one group of a prefab by material (fewer draw calls). Nothing is invented: the
    /// merged meshes are the existing ones put together, saved as assets anyone can open, with lightmap UVs computed
    /// from them. The originals are switched off, not deleted. Journalled: <see cref="Revert"/> deletes the merged
    /// meshes and switches the originals back on. Renderers the XP protects (<see cref="IXpEditorExtension.MayTouch"/>),
    /// in a LOD group, or with several materials partly unmatched, are left as they are.
    /// </summary>
    public static class MeshMerger
    {
        public const string Action = "Merge";
        const string k_Prefix = "Merged_";

        /// <summary>Merges <paramref name="groupPath"/> (path from the prefab root) of <paramref name="prefabPath"/>.</summary>
        public static string Merge(string xpId, string prefabPath, string groupPath, string outFolder, int maxVertices = 65000)
        {
            var busy = XpEditorExtensions.BusyReason();
            if (busy != null)
                return busy;
            var root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                var group = string.IsNullOrEmpty(groupPath) ? root.transform : root.transform.Find(groupPath);
                if (group == null)
                    return $"ERREUR groupe introuvable : {groupPath}";
                var ext = XpEditorExtensions.For(xpId);
                var owners = 0;
                var items = new List<MergeItem>();
                var parts = new List<(MeshRenderer renderer, Mesh mesh, int sub, Material material)>();
                foreach (var r in group.GetComponentsInChildren<MeshRenderer>(false))
                {
                    if (!r.enabled || r.name.StartsWith(k_Prefix) || r.GetComponentInParent<LODGroup>(true) != null ||
                        !r.TryGetComponent<MeshFilter>(out var mf) || mf.sharedMesh == null || !XpEditorExtensions.MayTouch(ext, r))
                        continue;
                    var mesh = mf.sharedMesh;
                    var mats = r.sharedMaterials;
                    if (mesh.subMeshCount > mats.Length)
                        continue;   // A sub-mesh without material: not ours to guess.
                    var owner = owners++;
                    for (var s = 0; s < mesh.subMeshCount; s++)
                    {
                        items.Add(new MergeItem
                        {
                            Index = parts.Count, Owner = owner, MaterialKey = MaterialKey(mats[s]), Layer = r.gameObject.layer,
                            CastShadows = r.shadowCastingMode != ShadowCastingMode.Off, Vertices = mesh.GetSubMesh(s).vertexCount,
                        });
                        parts.Add((r, mesh, s, mats[s]));
                    }
                }

                var groups = MergeGrouping.Group(items, maxVertices);
                if (groups.Count == 0)
                    return $"OK rien à fusionner dans {group.name}";
                if (!AssetDatabase.IsValidFolder(outFolder))
                    CreateFolder(outFolder);

                var created = new List<string>();
                var mergedNames = new List<string>();
                var toLocal = group.worldToLocalMatrix;
                var n = 0;
                foreach (var g in groups)
                {
                    var combine = g.Select(i => new CombineInstance
                    {
                        mesh = parts[i].mesh, subMeshIndex = parts[i].sub,
                        transform = toLocal * parts[i].renderer.localToWorldMatrix,
                    }).ToArray();
                    var mesh = new Mesh { name = $"{group.name}_{n}", indexFormat = IndexFormat.UInt32 };
                    mesh.CombineMeshes(combine, true, true, false);
                    Unwrapping.GenerateSecondaryUVSet(mesh);
                    mesh.RecalculateBounds();
                    var path = AssetDatabase.GenerateUniqueAssetPath($"{outFolder}/{SafeName(group.name)}_{n}.asset");
                    AssetDatabase.CreateAsset(mesh, path);
                    created.Add(path);

                    var first = parts[g[0]].renderer;
                    var go = new GameObject($"{k_Prefix}{n}") { layer = first.gameObject.layer };
                    go.transform.SetParent(group, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = parts[g[0]].material;
                    mr.shadowCastingMode = first.shadowCastingMode;
                    mr.receiveShadows = first.receiveShadows;
                    GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(first.gameObject));
                    mergedNames.Add(go.name);
                    n++;
                }

                var switchedOff = new HashSet<MeshRenderer>(groups.SelectMany(g => g).Select(i => parts[i].renderer));
                foreach (var r in switchedOff)
                    r.enabled = false;
                var offPaths = switchedOff.Select(r => IndexPath(group, r.transform)).ToList();

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                var log = OptimisationJournal.Load();
                var entry = log.Add(xpId, Action, $"{AssetDatabase.AssetPathToGUID(prefabPath)}:{groupPath}", "merge",
                    string.Join("\n", offPaths), string.Join("\n", mergedNames));
                entry.CreatedAssets = created.ToArray();
                OptimisationJournal.Save(log);
                return $"OK {group.name} : {switchedOff.Count} renderers fusionnés en {n} (entrée {entry.Id}) — à recuire";
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>Undoes a merge: merged objects and meshes deleted, originals switched back on.</summary>
        public static string Revert(string entryId)
        {
            var busy = XpEditorExtensions.BusyReason();
            if (busy != null)
                return busy;
            var log = OptimisationJournal.Load();
            var entry = log.Find(entryId);
            if (entry == null || entry.Action != Action)
                return "ERREUR entrée de fusion inconnue : " + entryId;
            var split = entry.Target.IndexOf(':');
            var prefabPath = AssetDatabase.GUIDToAssetPath(entry.Target.Substring(0, split));
            var groupPath = entry.Target.Substring(split + 1);
            var root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                var group = string.IsNullOrEmpty(groupPath) ? root.transform : root.transform.Find(groupPath);
                if (group == null)
                    return "ERREUR groupe introuvable : " + groupPath;
                var current = string.Join("\n", group.Cast<Transform>().Where(t => t.name.StartsWith(k_Prefix)).Select(t => t.name));
                var check = log.CanRevert(entryId, current);
                if (check != RevertCheck.Ok)
                    return OptimisationJournal.Describe(check);
                foreach (var name in entry.NewValue.Split('\n'))
                {
                    var t = group.Find(name);
                    if (t != null)
                        Object.DestroyImmediate(t.gameObject);
                }
                foreach (var path in entry.OldValue.Split('\n'))
                {
                    var t = Resolve(group, path);
                    if (t != null && t.TryGetComponent<MeshRenderer>(out var r))
                        r.enabled = true;
                }
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
            foreach (var asset in entry.CreatedAssets)
                AssetDatabase.DeleteAsset(asset);
            log.MarkReverted(entryId);
            OptimisationJournal.Save(log);
            return $"OK fusion annulée ({entry.CreatedAssets.Length} meshes supprimés) — à recuire";
        }

        static string MaterialKey(Material m) =>
            m == null ? "null" : AssetDatabase.TryGetGUIDAndLocalFileIdentifier(m, out var guid, out long id) ? $"{guid}:{id}" : m.GetInstanceID().ToString();

        static string SafeName(string s) => string.Concat(s.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

        // Sibling indices from the group: names repeat (hundreds of "box_med"), indices do not; merged objects are
        // appended after the originals, so these paths stay valid.
        static string IndexPath(Transform group, Transform t)
        {
            var parts = new List<string>();
            for (; t != null && t != group; t = t.parent)
                parts.Add(t.GetSiblingIndex().ToString());
            parts.Reverse();
            return string.Join("/", parts);
        }

        static Transform Resolve(Transform group, string path)
        {
            var t = group;
            foreach (var part in path.Split('/'))
            {
                if (!int.TryParse(part, out var i) || i >= t.childCount)
                    return null;
                t = t.GetChild(i);
            }
            return t;
        }

        static void CreateFolder(string folder)
        {
            var parent = Path.GetDirectoryName(folder)!.Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(parent))
                CreateFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }
    }
}
