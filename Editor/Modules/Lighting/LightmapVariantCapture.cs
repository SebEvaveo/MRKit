using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Evaveo.MRKit.Lighting.Editor
{
    /// <summary>
    /// Takes the bake just made in the open scene into a <b>variant</b> of the <see cref="PrefabLightmaps"/> on
    /// <c>root</c> (Kit Lighting, 2026-12-07) : one bake per state of the board (an epoch of a Plateau 3D board…).
    /// Procedure per state: show the state, bake the scene, call <see cref="Capture"/> with the state's key while the
    /// state is still shown (only visible renderers are taken). The
    /// lightmaps used are copied to <c>outFolder</c> as <c>&lt;key&gt;_&lt;file&gt;</c> (the previous copies of that key go
    /// first), so the next bake can overwrite the scene's own files. Returns "OK …" / "ERREUR …".
    /// </summary>
    public static class LightmapVariantCapture
    {
        public static string Capture(Transform root, string key, string outFolder, int androidMaxSize = 0,
            TextureImporterFormat androidFormat = TextureImporterFormat.Automatic)
        {
            if (root == null) return "ERREUR racine absente";
            if (string.IsNullOrEmpty(key)) return "ERREUR clé vide";
            if (Lightmapping.isRunning) return "ERREUR une cuisson est en cours";
            var lightmaps = LightmapSettings.lightmaps ?? Array.Empty<LightmapData>();
            if (lightmaps.Length == 0) return "ERREUR la scène n'est pas cuite";

            var used = new List<int>();
            var slots = new List<PrefabLightmaps.Slot>();
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                // only what is shown in this state: a hidden renderer keeps the index of an older bake
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (r.lightmapIndex < 0 || r.lightmapIndex >= lightmaps.Length) continue;
                var at = used.IndexOf(r.lightmapIndex);
                if (at < 0) { used.Add(r.lightmapIndex); at = used.Count - 1; }
                slots.Add(new PrefabLightmaps.Slot { Renderer = r, Lightmap = at, ScaleOffset = r.lightmapScaleOffset });
            }
            if (slots.Count == 0) return "ERREUR aucun renderer cuit sous " + root.name;

            if (!AssetDatabase.IsValidFolder(outFolder))
                AssetDatabase.CreateFolder(Path.GetDirectoryName(outFolder)!.Replace('\\', '/'), Path.GetFileName(outFolder));
            foreach (var guid in AssetDatabase.FindAssets(key + "_", new[] { outFolder }))
            {
                var old = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileName(old).StartsWith(key + "_Lightmap")) AssetDatabase.DeleteAsset(old);
            }
            var maps = new PrefabLightmaps.Map[used.Count];
            for (var i = 0; i < used.Count; i++)
            {
                var d = lightmaps[used[i]];
                maps[i] = new PrefabLightmaps.Map
                {
                    Color = Copy(d.lightmapColor, outFolder, key, androidMaxSize, androidFormat),
                    Direction = Copy(d.lightmapDir, outFolder, key, androidMaxSize, androidFormat),
                    ShadowMask = Copy(d.shadowMask, outFolder, key, androidMaxSize, androidFormat),
                };
            }

            // baked state of the scene's lights (the board's sun…), shared by all variants
            var lights = new List<PrefabLightmaps.BakedLight>();
            foreach (var go in root.gameObject.scene.GetRootGameObjects())
                foreach (var l in go.GetComponentsInChildren<Light>(true))
                    if (l.bakingOutput.isBaked)
                        lights.Add(new PrefabLightmaps.BakedLight { Light = l, BakeType = l.bakingOutput.lightmapBakeType, MixedMode = l.bakingOutput.mixedLightingMode, OcclusionMaskChannel = l.bakingOutput.occlusionMaskChannel });

            if (!root.TryGetComponent<PrefabLightmaps>(out var store))
                store = Undo.AddComponent<PrefabLightmaps>(root.gameObject);
            Undo.RecordObject(store, "Variante de lightmaps");
            var now = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            var probes = CaptureProbes(root);
            store.SetVariant(key, maps, slots.ToArray(), lights.ToArray(), LightmapSettings.lightmapsMode, now, probes);
            if (probes.Count > 0 && !root.TryGetComponent<BoardLightProbes>(out _))
                Undo.AddComponent<BoardLightProbes>(root.gameObject);
            store.SetBakeStamp(now, PrefabLightmapBaker.Fingerprint(root.gameObject));
            EditorUtility.SetDirty(store);
            PrefabUtility.RecordPrefabInstancePropertyModifications(store);
            EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
            return $"OK variante « {key} » : {slots.Count} renderers, {maps.Length} lightmap(s) dans {outFolder}, {probes.Count} light probe(s) ; {store.Variants.Count} variante(s), {store.MapCount} lightmap(s) en tout";
        }

        /// <summary>
        /// Les light probes cuites de la scène, ramenées dans l'espace de <paramref name="root"/> (positions locales,
        /// éclairage tourné de l'inverse de sa rotation) : <see cref="BoardLightProbes"/> les relit où que soit le plateau.
        /// </summary>
        public static PrefabLightmaps.ProbeSet CaptureProbes(Transform root)
        {
            var lp = LightmapSettings.lightProbes;
            var positions = lp != null ? lp.positions : null;
            var baked = lp != null ? lp.bakedProbes : null;
            if (positions == null || baked == null || positions.Length == 0 || baked.Length != positions.Length)
                return default;
            var inverse = Quaternion.Inverse(root.rotation);
            var set = new PrefabLightmaps.ProbeSet
            {
                Positions = new Vector3[positions.Length],
                Coefficients = new float[positions.Length * BoardProbeMath.Stride],
            };
            for (var i = 0; i < positions.Length; i++)
            {
                set.Positions[i] = root.InverseTransformPoint(positions[i]);
                BoardProbeMath.Write(BoardProbeMath.Rotate(baked[i], inverse), set.Coefficients, i);
            }
            return set;
        }

        static Texture2D Copy(Texture2D source, string folder, string key, int androidMaxSize, TextureImporterFormat format)
        {
            if (source == null) return null;
            var from = AssetDatabase.GetAssetPath(source);
            var to = $"{folder}/{key}_{Path.GetFileName(from)}";
            AssetDatabase.DeleteAsset(to);
            AssetDatabase.CopyAsset(from, to);
            if (!PrefabLightmapBaker.SetAndroid(to, androidMaxSize, format))
                AssetDatabase.ImportAsset(to);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(to);
        }
    }
}
