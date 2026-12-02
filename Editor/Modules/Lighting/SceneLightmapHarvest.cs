using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Evaveo.MRKit.Lighting.Editor
{
    /// <summary>
    /// Takes a lighting bake already made in a scene (by the art team, with the scene's own lights and settings) into
    /// one or several prefabs, without baking again: for each <see cref="Target"/>, the renderers under a scene object
    /// give their lightmap and UV rectangle to the same renderers of a prefab, which then carries them
    /// (<see cref="PrefabLightmaps"/>) wherever it is instantiated. The lightmaps used are copied once into the output
    /// folder and shared by all the prefabs. Matching is by hierarchy (sibling indices from the target's root) and checked
    /// by mesh: the prefab must hold the same objects as the scene (typically the same nested prefab).
    /// The scene's lights are not carried: a prefab gets light and shadow from the lightmaps only.
    /// Returns "OK …" / "ERREUR …" like the other kit commands.
    /// </summary>
    public static class SceneLightmapHarvest
    {
        /// <summary>A scene object whose baked lighting goes to an object of a prefab.</summary>
        public struct Target
        {
            /// <summary>Path of the object in the scene, from a root object ("Room/VR_Only/PF_Classroom").</summary>
            public string SceneObject;
            /// <summary>The prefab that receives the lighting (and the <see cref="PrefabLightmaps"/> on its root).</summary>
            public string Prefab;
            /// <summary>Path of the matching object inside the prefab, from its root ("" = the root itself).</summary>
            public string PrefabObject;

            public Target(string sceneObject, string prefab, string prefabObject = "")
            {
                SceneObject = sceneObject;
                Prefab = prefab;
                PrefabObject = prefabObject ?? "";
            }
        }

        /// <summary>A baked renderer under a target: where it is, which mesh, which lightmap and UV rectangle.</summary>
        public struct Entry
        {
            public string Path;
            public Mesh Mesh;
            public int Lightmap;
            public Vector4 ScaleOffset;
        }

        /// <summary>
        /// Reads the bake of <paramref name="scenePath"/> into the prefabs of <paramref name="targets"/>; lightmaps go to
        /// <paramref name="outFolder"/> (Android import capped at <paramref name="androidMaxSize"/> px if &gt; 0).
        /// </summary>
        public static string Harvest(string scenePath, string outFolder, Target[] targets, int androidMaxSize = 0,
            TextureImporterFormat androidFormat = TextureImporterFormat.Automatic)
        {
            if (targets == null || targets.Length == 0)
                return "ERREUR aucune cible";
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) == null)
                return "ERREUR scène introuvable : " + scenePath;
            if (PrefabLightmapBaker.Busy || Lightmapping.isRunning)
                return "ERREUR une cuisson est en cours : réessayer après";
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var open = SceneManager.GetSceneAt(i);
                if (open.path == scenePath)
                    return "ERREUR la scène est déjà ouverte : la fermer d'abord";
                if (open.isDirty)
                    return "ERREUR une scène ouverte n'est pas enregistrée : " + open.path;
            }
            foreach (var t in targets)
                if (AssetDatabase.LoadAssetAtPath<GameObject>(t.Prefab) == null)
                    return "ERREUR prefab introuvable : " + t.Prefab;

            PrefabLightmapBaker.EnsureLightmapVariants();
            var perTarget = new List<Entry>[targets.Length];
            LightmapData[] lightmaps;
            LightmapsMode mode;
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            try
            {
                lightmaps = LightmapSettings.lightmaps ?? Array.Empty<LightmapData>();
                mode = LightmapSettings.lightmapsMode;
                for (var i = 0; i < targets.Length; i++)
                {
                    var root = Find(scene, targets[i].SceneObject);
                    if (root == null)
                        return $"ERREUR objet introuvable dans la scène : {targets[i].SceneObject}";
                    perTarget[i] = Collect(root, lightmaps.Length);
                    if (perTarget[i].Count == 0)
                        return $"ERREUR rien de cuit sous {targets[i].SceneObject} (la scène est-elle cuite ?)";
                }
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }

            // The lightmaps used by any target, copied once and shared.
            if (!AssetDatabase.IsValidFolder(outFolder))
                AssetDatabase.CreateFolder(Path.GetDirectoryName(outFolder)!.Replace('\\', '/'), Path.GetFileName(outFolder));
            var baseName = Path.GetFileNameWithoutExtension(scenePath);
            // Copies named after the bake's own files (Lightmap-0_comp_light…), not after the index in the merged list:
            // that index depends on the other scenes open. The previous copies of this scene go first.
            foreach (var guid in AssetDatabase.FindAssets(baseName + "_", new[] { outFolder }))
            {
                var old = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileName(old).StartsWith(baseName + "_Lightmap"))
                    AssetDatabase.DeleteAsset(old);
            }
            var copied = new Dictionary<int, PrefabLightmaps.Map>();
            foreach (var list in perTarget)
                foreach (var e in list)
                    if (!copied.ContainsKey(e.Lightmap))
                    {
                        var d = lightmaps[e.Lightmap];
                        copied[e.Lightmap] = new PrefabLightmaps.Map
                        {
                            Color = Copy(d.lightmapColor, outFolder, baseName, androidMaxSize, androidFormat),
                            Direction = Copy(d.lightmapDir, outFolder, baseName, androidMaxSize, androidFormat),
                            ShadowMask = Copy(d.shadowMask, outFolder, baseName, androidMaxSize, androidFormat),
                        };
                    }

            var report = new List<string>();
            for (var i = 0; i < targets.Length; i++)
            {
                var result = Store(targets[i], perTarget[i], copied, mode);
                if (result.StartsWith("ERREUR"))
                    return result;
                report.Add(result);
            }
            AssetDatabase.SaveAssets();
            return $"OK bake de {baseName} repris : {copied.Count} lightmap(s) dans {outFolder} ; " + string.Join(" ; ", report);
        }

        /// <summary>The renderers under <paramref name="root"/> that have a lightmap among the scene's <paramref name="mapCount"/>.</summary>
        public static List<Entry> Collect(Transform root, int mapCount)
        {
            var list = new List<Entry>();
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.lightmapIndex < 0 || r.lightmapIndex >= mapCount || !r.TryGetComponent<MeshFilter>(out var mf))
                    continue;
                list.Add(new Entry { Path = PathOf(root, r.transform), Mesh = mf.sharedMesh, Lightmap = r.lightmapIndex, ScaleOffset = r.lightmapScaleOffset });
            }
            return list;
        }

        /// <summary>
        /// The slots of <paramref name="entries"/> on the renderers under <paramref name="root"/>, with lightmap indices
        /// renumbered 0.. in order of first use (<paramref name="used"/> = scene index of each). An entry whose object is
        /// missing or holds another mesh is counted in <paramref name="missing"/>.
        /// </summary>
        public static PrefabLightmaps.Slot[] Match(Transform root, IReadOnlyList<Entry> entries, List<int> used, out int missing)
        {
            var slots = new List<PrefabLightmaps.Slot>();
            missing = 0;
            foreach (var e in entries)
            {
                var t = Resolve(root, e.Path);
                if (t == null || !t.TryGetComponent<MeshRenderer>(out var r) || !t.TryGetComponent<MeshFilter>(out var mf) || mf.sharedMesh != e.Mesh)
                {
                    missing++;
                    continue;
                }
                var index = used.IndexOf(e.Lightmap);
                if (index < 0)
                {
                    index = used.Count;
                    used.Add(e.Lightmap);
                }
                slots.Add(new PrefabLightmaps.Slot { Renderer = r, Lightmap = index, ScaleOffset = e.ScaleOffset });
            }
            return slots.ToArray();
        }

        static string Store(Target target, List<Entry> entries, Dictionary<int, PrefabLightmaps.Map> copied, LightmapsMode mode)
        {
            var root = PrefabUtility.LoadPrefabContents(target.Prefab);
            try
            {
                var at = string.IsNullOrEmpty(target.PrefabObject) ? root.transform : root.transform.Find(target.PrefabObject);
                if (at == null)
                    return $"ERREUR {target.PrefabObject} introuvable dans {target.Prefab}";
                var used = new List<int>();
                var slots = Match(at, entries, used, out var missing);
                if (slots.Length == 0)
                    return $"ERREUR aucun renderer de {target.Prefab} ne correspond à {target.SceneObject} (hiérarchie différente ?)";
                var maps = new PrefabLightmaps.Map[used.Count];
                for (var i = 0; i < used.Count; i++)
                    maps[i] = copied[used[i]];
                if (!root.TryGetComponent<PrefabLightmaps>(out var store))
                    store = root.AddComponent<PrefabLightmaps>();
                store.SetBake(maps, slots, Array.Empty<PrefabLightmaps.BakedLight>(), mode);
                store.SetBakeStamp(DateTime.Now.ToString("yyyy-MM-dd HH:mm"), PrefabLightmapBaker.Fingerprint(root));
                PrefabUtility.SaveAsPrefabAsset(root, target.Prefab, out var saved);
                if (!saved)
                    return $"ERREUR {target.Prefab} non enregistré (script manquant ?)";
                return $"{Path.GetFileName(target.Prefab)} : {slots.Length} renderers" + (missing > 0 ? $", {missing} sans correspondant" : "");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        static Texture2D Copy(Texture2D source, string folder, string sceneName, int androidMaxSize, TextureImporterFormat format)
        {
            if (source == null)
                return null;
            var from = AssetDatabase.GetAssetPath(source);
            var to = $"{folder}/{sceneName}_{Path.GetFileName(from)}";
            AssetDatabase.DeleteAsset(to);
            AssetDatabase.CopyAsset(from, to);
            if (!PrefabLightmapBaker.SetAndroid(to, androidMaxSize, format))
                AssetDatabase.ImportAsset(to);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(to);
        }

        static Transform Find(Scene scene, string path)
        {
            var parts = path.Split('/');
            foreach (var go in scene.GetRootGameObjects())
            {
                if (go.name != parts[0])
                    continue;
                var t = parts.Length == 1 ? go.transform : go.transform.Find(string.Join("/", parts, 1, parts.Length - 1));
                if (t != null)
                    return t;
            }
            return null;
        }

        // Sibling indices from the root: names repeat (legs, chairs…), indices do not.
        static string PathOf(Transform root, Transform t)
        {
            var parts = new List<string>();
            for (; t != null && t != root; t = t.parent)
                parts.Add(t.GetSiblingIndex().ToString());
            parts.Reverse();
            return string.Join("/", parts);
        }

        static Transform Resolve(Transform root, string path)
        {
            if (string.IsNullOrEmpty(path))
                return root;
            var t = root;
            foreach (var part in path.Split('/'))
            {
                var i = int.Parse(part);
                if (i >= t.childCount)
                    return null;
                t = t.GetChild(i);
            }
            return t;
        }
    }
}
