using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Lighting.Editor
{
    /// <summary>
    /// Bakes the lighting of a prefab and stores it in the prefab (<see cref="PrefabLightmaps"/>), for boards that are
    /// instantiated at runtime and moved on a table. The prefab is put alone in a temporary scene, its main light set
    /// to Mixed / Subtractive (static objects fully baked, moving ones still lit and shadowed in realtime), baked
    /// asynchronously, then the lightmaps are copied next to the prefab and the temporary scene is deleted.
    /// Returns "OK …" / "ERREUR …" like the other kit commands; the end of the bake is logged the same way.
    /// </summary>
    public static class PrefabLightmapBaker
    {
        public sealed class Options
        {
            /// <summary>Texels per Unity unit, in the prefab's own space (a 1:200 board needs a lot).</summary>
            public float Resolution = 1500f;
            public int MaxLightmapSize = 2048;
            public int Bounces = 2;
            /// <summary>
            /// Ambient occlusion reach, as a fraction of the prefab's diagonal. A fixed distance is wrong at miniature
            /// scale: 1 unit was ≈ 230 m real on Experis (1:212), and every closed room baked nearly black.
            /// </summary>
            public float AoFraction = 0.02f;
            /// <summary>Environment light of the bake (gradient sky / horizon / ground).</summary>
            public Color Sky = new Color(0.62f, 0.70f, 0.82f);
            public Color Equator = new Color(0.55f, 0.56f, 0.55f);
            public Color Ground = new Color(0.32f, 0.30f, 0.28f);
            /// <summary>
            /// AO on direct light (0 = indirect only). Once the sun is baked, AO on it darkens every sunlit floor; the
            /// contact shadows come from SSAO.
            /// </summary>
            public float AoExponentDirect = 0.5f;
            /// <summary>Direct light without denoiser or filter: Auto filtering smeared sharp sun shadows into blotches.</summary>
            public bool SharpDirect;
            /// <summary>Direct samples per texel (more = less noise once the denoiser is off).</summary>
            public int DirectSamples = 32;
            /// <summary>
            /// A renderer that would get fewer texels than this (its surface × <see cref="Resolution"/>²) is lit
            /// like a moving object instead (realtime sun, ambient), but still casts its baked shadow: a pallet of thin
            /// slats got ~15 texels, UV islands under a texel, and baked black. 0 = off. Flat objects (floor markings)
            /// keep their lightmap.
            /// </summary>
            public float MinTexels;
            /// <summary>
            /// Android import of the lightmaps written by the bake (size cap, compression); 0 = Unity's defaults. Every
            /// bake writes new files, so a setting put by hand on the old ones is lost: the bake applies it itself.
            /// </summary>
            public int AndroidMaxSize;
            public TextureImporterFormat AndroidFormat = TextureImporterFormat.Automatic;
            /// <summary>Extra filter on the renderers that receive a lightmap (after <see cref="DefaultInclude"/>).</summary>
            public Func<Renderer, bool> Include;
            /// <summary>Called on the temporary instance before the bake (e.g. a roof that must not shade the inside).</summary>
            public Action<GameObject> Prepare;
            /// <summary>
            /// One bake per state when the prefab holds an <see cref="ILightmapKeyPreview"/> with two keys or more (the
            /// epochs of a Plateau 3D board…): each key is shown, baked and stored as a variant of
            /// <see cref="PrefabLightmaps"/> (picked at runtime by <c>LightmapVariantDriver</c>). False: one bake of the
            /// prefab as it is.
            /// </summary>
            public bool ByVariant = true;
            /// <summary>Called with "OK …" / "ERREUR …" when the bake is over.</summary>
            public Action<string> Done;
        }

        const string k_TempName = "_PrefabLightBake";

        static string s_PrefabPath;
        static string s_OutFolder;
        static Options s_Options;
        static SceneSetup[] s_Setup;
        static GameObject s_Instance;
        // bake by variant: the keys, the one being baked, what each bake gave (copied out at once)
        static ILightmapKeyPreview s_Preview;
        static List<string> s_Keys;
        static int s_KeyIndex;
        static readonly List<(string key, PrefabLightmaps.Map[] maps, List<(string path, int index, Vector4 st)> slots)> s_Captured = new();
        static List<(string path, LightBakingOutput output)> s_Lights;

        public static bool Busy => s_PrefabPath != null;

        /// <summary>Starts the bake of <paramref name="prefabPath"/>; lightmaps go to <paramref name="outFolder"/>.</summary>
        public static string Bake(string prefabPath, string outFolder, Options options = null)
        {
            if (Busy)
                return "ERREUR une cuisson est déjà en cours : " + s_PrefabPath;
            if (BuildPipeline.isBuildingPlayer)
                return "ERREUR un build est en cours : réessayer après";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
                return "ERREUR prefab introuvable : " + prefabPath;
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                if (SceneManager.GetSceneAt(i).isDirty)
                    return "ERREUR une scène ouverte n'est pas enregistrée : " + SceneManager.GetSceneAt(i).path;
            }
            options ??= new Options();
            EnsureLightmapVariants();
            if (!AssetDatabase.IsValidFolder(outFolder))
                AssetDatabase.CreateFolder(Path.GetDirectoryName(outFolder)!.Replace('\\', '/'), Path.GetFileName(outFolder));

            s_Setup = EditorSceneManager.GetSceneManagerSetup();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = options.Sky;
            RenderSettings.ambientEquatorColor = options.Equator;
            RenderSettings.ambientGroundColor = options.Ground;

            var settings = new LightingSettings
            {
                name = k_TempName,
                bakedGI = true,
                realtimeGI = false,
                mixedBakeMode = MixedLightingMode.Subtractive,
                lightmapper = LightingSettings.Lightmapper.ProgressiveGPU,
                lightmapResolution = options.Resolution,
                lightmapMaxSize = options.MaxLightmapSize,
                directionalityMode = LightmapsMode.NonDirectional,
                maxBounces = options.Bounces,
                lightmapCompression = LightmapCompression.NormalQuality,
                ao = true,
                aoExponentDirect = options.AoExponentDirect,
                directSampleCount = options.DirectSamples,
            };
            if (options.SharpDirect)
            {
                settings.filteringMode = LightingSettings.FilterMode.Advanced;
                settings.denoiserTypeDirect = LightingSettings.DenoiserType.None;
                settings.filterTypeDirect = LightingSettings.FilterType.None;
            }
            AssetDatabase.CreateAsset(settings, $"{outFolder}/{k_TempName}.lighting");
            Lightmapping.lightingSettings = settings;

            s_Instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            settings.aoMaxDistance = Mathf.Max(1e-4f, options.AoFraction * BoundsOf(s_Instance).size.magnitude);
            s_PrefabPath = prefabPath;
            s_OutFolder = outFolder;
            s_Options = options;
            s_Preview = null;
            s_Keys = null;
            s_KeyIndex = 0;
            s_Captured.Clear();
            s_Lights = null;
            if (options.ByVariant)
            {
                foreach (var c in s_Instance.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (c is ILightmapKeyPreview p && p.LightmapKeyOrder != null && p.LightmapKeyOrder.Count >= 2)
                    {
                        s_Preview = p;
                        s_Keys = new List<string>(p.LightmapKeyOrder);
                        break;
                    }
                }
            }
            var (baked, probeLit) = PrepareRenderers();
            if (!StartBake())
                return "ERREUR la cuisson n'a pas démarré";
            return s_Keys != null
                ? $"OK cuisson lancée par variante ({string.Join(", ", s_Keys)}) : « {s_Keys[0]} » d'abord, {baked} renderers cuits, dans {Path.GetFileName(prefabPath)}"
                : $"OK cuisson lancée : {baked} renderers cuits, {probeLit} petits éclairés comme mobiles, dans {Path.GetFileName(prefabPath)}";
        }

        /// <summary>
        /// Shows the current key (bake by variant), then sets which renderers take a lightmap (Contribute GI, receive
        /// GI) on the temporary instance: what a key hides is out of its bake.
        /// </summary>
        static (int baked, int probeLit) PrepareRenderers()
        {
            var options = s_Options;
            if (s_Keys != null)
                s_Preview.ShowLightmapKey(s_Keys[s_KeyIndex]);
            var baked = 0;
            var probeLit = 0;
            foreach (var r in s_Instance.GetComponentsInChildren<MeshRenderer>(true))
            {
                var flags = GameObjectUtility.GetStaticEditorFlags(r.gameObject);
                if (!DefaultInclude(r) || (options.Include != null && !options.Include(r)))
                {
                    // Art prefabs often come with Contribute GI already set: an excluded renderer must lose it.
                    GameObjectUtility.SetStaticEditorFlags(r.gameObject, flags & ~StaticEditorFlags.ContributeGI);
                    continue;
                }
                GameObjectUtility.SetStaticEditorFlags(r.gameObject, flags | StaticEditorFlags.ContributeGI);
                // A baked renderer loses its realtime shadow at runtime (PrefabLightmaps: it is in the shadowmask); left
                // in the scene, that state baked the next pass without cast shadows (GalloRomaine, 2026-12-08).
                if (r.shadowCastingMode == ShadowCastingMode.Off)
                    r.shadowCastingMode = ShadowCastingMode.On;
                if (options.MinTexels > 0f && !Flat(r) && Texels(r, options.Resolution) < options.MinTexels)
                {
                    r.receiveGI = ReceiveGI.LightProbes;
                    probeLit++;
                    continue;
                }
                r.receiveGI = ReceiveGI.Lightmaps;
                baked++;
            }
            foreach (var l in s_Instance.GetComponentsInChildren<Light>(true))
                l.lightmapBakeType = l.type == LightType.Directional ? LightmapBakeType.Mixed : LightmapBakeType.Realtime;
            options.Prepare?.Invoke(s_Instance);
            // A renderer the preparation switched off is out of the bake altogether: it must not keep the flag.
            foreach (var r in s_Instance.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!r.enabled)
                    GameObjectUtility.SetStaticEditorFlags(r.gameObject,
                        GameObjectUtility.GetStaticEditorFlags(r.gameObject) & ~StaticEditorFlags.ContributeGI);
            }

            return (baked, probeLit);
        }

        static bool StartBake()
        {
            EditorSceneManager.SaveScene(s_Instance.scene, $"{s_OutFolder}/{k_TempName}.unity");
            // Never twice: a bake left half done (its temporary files deleted under it) kept its handler, and the next
            // bake's end then ran Store twice -- the second time with no prefab, deleting the lightmaps just stored
            // (Experis V2, 2026-11-10: 14 lightmaps lost, the whole plateau dark).
            Lightmapping.bakeCompleted -= OnBakeCompleted;
            Lightmapping.bakeCompleted += OnBakeCompleted;
            if (Lightmapping.BakeAsync())
                return true;
            Lightmapping.bakeCompleted -= OnBakeCompleted;
            Finish("ERREUR la cuisson n'a pas démarré");
            return false;
        }

        /// <summary>Texels the renderer's surface would get at <paramref name="resolution"/> texels per world unit.</summary>
        public static float Texels(Renderer r, float resolution)
        {
            var mesh = r.GetComponent<MeshFilter>().sharedMesh;
            var v = mesh.vertices;
            var t = mesh.triangles;
            var m = r.transform.localToWorldMatrix;
            var area = 0f;
            for (var i = 0; i < t.Length; i += 3)
            {
                var a = m.MultiplyPoint3x4(v[t[i]]);
                area += Vector3.Cross(m.MultiplyPoint3x4(v[t[i + 1]]) - a, m.MultiplyPoint3x4(v[t[i + 2]]) - a).magnitude * 0.5f;
            }
            return area * resolution * resolution * (r is MeshRenderer mr ? mr.scaleInLightmap : 1f);
        }

        // Flat (markings, decals): thinner than a tenth of its width. Few texels but no thin slats: lightmap is fine.
        static bool Flat(Renderer r)
        {
            var s = r.bounds.size;
            return s.y < 0.1f * Mathf.Max(s.x, s.z);
        }

        /// <summary>
        /// Renderers that can hold a lightmap: enabled, opaque, with lightmap UVs (UV2), not under an Animator (it
        /// moves). The rest keeps its realtime lighting.
        /// </summary>
        public static bool DefaultInclude(Renderer r)
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy)
                return false;
            if ((r.gameObject.hideFlags & HideFlags.DontSave) != 0)   // preview objects (birds…): they move
                return false;
            if (!r.TryGetComponent<MeshFilter>(out var mf) || mf.sharedMesh == null ||
                !mf.sharedMesh.HasVertexAttribute(VertexAttribute.TexCoord1))
                return false;
            foreach (var m in r.sharedMaterials)
            {
                if (m == null || m.renderQueue >= (int)RenderQueue.AlphaTest + 50)
                    return false;
            }
            return !BakeExclude.IsMobile(r);   // under a BakeExclude or an Animator: it moves
        }

        /// <summary>
        /// Keeps exactly the lightmap shader variants the baker needs (<see cref="LightmapVariantPolicy"/>). With the
        /// default (automatic) stripping Unity removes them when no scene of the build is baked — our lightmaps live
        /// in prefabs, so the board would render unlit; keeping every mode multiplies the build's shader variants.
        /// </summary>
        public static string EnsureLightmapVariants()
        {
            var so = GraphicsSettingsObject();
            if (so == null)
                return "ERREUR GraphicsSettings introuvable";
            if (LightmapVariantPolicy.IsSatisfied(CurrentLightmapVariants(so, out var stripping), stripping))
                return "OK variantes lightmap déjà réglées (Plain + Subtractive)";
            so.FindProperty("m_LightmapStripping").intValue = LightmapVariantPolicy.CustomStripping;
            foreach (var kv in LightmapVariantPolicy.Desired)
                so.FindProperty(kv.Key).boolValue = kv.Value;
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            return "OK variantes lightmap réglées : Plain + Subtractive seulement";
        }

        /// <summary>
        /// Bake state of a prefab (its <see cref="PrefabLightmaps"/>, or a nested prefab's): baked or not, up to date
        /// with the prefab or to bake again, and a line for the XP manager.
        /// </summary>
        public static (bool baked, bool upToDate, string detail) Status(string prefabPath)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            var store = prefab != null ? prefab.GetComponentInChildren<PrefabLightmaps>(true) : null;
            if (store == null || store.MapCount == 0)
                return (false, false, "non cuit");
            var fingerprint = Fingerprint(store.gameObject);
            var upToDate = string.IsNullOrEmpty(store.Fingerprint) || store.Fingerprint == fingerprint;
            var when = string.IsNullOrEmpty(store.BakedAt) ? "date inconnue" : store.BakedAt;
            return (true, upToDate,
                $"{store.MapCount} lightmap(s), " + (store.Variants.Count > 0 ? $"{store.Variants.Count} variantes ({string.Join(", ", System.Linq.Enumerable.Select(store.Variants, v => v.Key))})" : $"{store.SlotCount} renderers cuits") + $", le {when}"
                + (upToDate ? (string.IsNullOrEmpty(store.Fingerprint) ? " (fraîcheur non vérifiable : recuire une fois)" : "")
                            : " — plateau modifié depuis : à recuire"));
        }

        /// <summary>The prefab's renderers as the bake saw them (<see cref="BoardFingerprint"/>).</summary>
        public static string Fingerprint(GameObject root)
        {
            var items = new List<(string, string, string, Matrix4x4, bool)>();
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                // Meshes made when the prefab is opened (TextMeshPro…) are never baked, and differ between loads.
                if (!r.TryGetComponent<MeshFilter>(out var mf) || mf.sharedMesh == null || !EditorUtility.IsPersistent(mf.sharedMesh))
                    continue;
                var mesh = AssetDatabase.GetAssetPath(mf.sharedMesh) + "#" + mf.sharedMesh.name;
                var mats = string.Join(",", System.Linq.Enumerable.Select(r.sharedMaterials, m => m != null ? AssetDatabase.GetAssetPath(m) + "#" + m.name : ""));
                items.Add((PathFrom(root.transform, r.transform), mesh, mats,
                    root.transform.worldToLocalMatrix * r.transform.localToWorldMatrix, r.enabled && ActiveUpTo(r.transform, root.transform)));
            }
            return BoardFingerprint.Compute(items);
        }

        // activeInHierarchy is always false on a prefab asset: walk activeSelf up to the root instead.
        static bool ActiveUpTo(Transform t, Transform root)
        {
            for (; t != null; t = t.parent)
            {
                if (!t.gameObject.activeSelf)
                    return false;
                if (t == root)
                    break;
            }
            return true;
        }

        static string PathFrom(Transform root, Transform t)
        {
            var parts = new List<string>();
            for (; t != null && t != root; t = t.parent)
                parts.Add(t.GetSiblingIndex().ToString());
            parts.Reverse();
            return string.Join("/", parts);
        }

        /// <summary>The lightmap keep flags of <c>GraphicsSettings</c>, and its stripping mode.</summary>
        public static Dictionary<string, bool> CurrentLightmapVariants(SerializedObject graphics, out int stripping)
        {
            stripping = graphics.FindProperty("m_LightmapStripping").intValue;
            var current = new Dictionary<string, bool>();
            foreach (var key in LightmapVariantPolicy.Desired.Keys)
            {
                var p = graphics.FindProperty(key);
                if (p != null)
                    current[key] = p.boolValue;
            }
            return current;
        }

        public static SerializedObject GraphicsSettingsObject()
        {
            var asset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            return asset.Length == 0 ? null : new SerializedObject(asset[0]);
        }

        static void OnBakeCompleted()
        {
            Lightmapping.bakeCompleted -= OnBakeCompleted;
            if (s_PrefabPath == null || s_Instance == null)
                return;   // Not a bake of ours, or one already stored: nothing to copy, and nothing to delete.
            string result;
            try
            {
                if (s_Keys != null)
                {
                    var err = CaptureVariant();
                    if (err == null && ++s_KeyIndex < s_Keys.Count)
                    {
                        Debug.Log($"OK variante « {s_Keys[s_KeyIndex - 1]} » cuite ; « {s_Keys[s_KeyIndex]} » ({s_KeyIndex + 1}/{s_Keys.Count})");
                        PrepareRenderers();
                        StartBake();
                        return;
                    }
                    result = err ?? StoreVariants();
                }
                else
                    result = Store();
            }
            catch (Exception e)
            {
                result = "ERREUR " + e.Message;
                Debug.LogException(e);
            }
            Finish(result);
        }

        static string Store()
        {
            var lightmaps = LightmapSettings.lightmaps;
            if (lightmaps == null || lightmaps.Length == 0)
                return "ERREUR la cuisson n'a produit aucune lightmap";
            var baseName = Path.GetFileNameWithoutExtension(s_PrefabPath);

            // Copy the lightmaps out of the temporary scene's folder, which is deleted afterwards.
            foreach (var old in AssetDatabase.FindAssets(baseName + "_Lightmap", new[] { s_OutFolder }))
                AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(old));
            var maps = new PrefabLightmaps.Map[lightmaps.Length];
            for (var i = 0; i < lightmaps.Length; i++)
            {
                maps[i] = new PrefabLightmaps.Map
                {
                    Color = CopyTexture(lightmaps[i].lightmapColor, $"{baseName}_Lightmap-{i}_light"),
                    Direction = CopyTexture(lightmaps[i].lightmapDir, $"{baseName}_Lightmap-{i}_dir"),
                    ShadowMask = CopyTexture(lightmaps[i].shadowMask, $"{baseName}_Lightmap-{i}_shadowmask"),
                };
            }

            var slots = new List<(string path, int index, Vector4 st)>();
            foreach (var r in s_Instance.GetComponentsInChildren<Renderer>(true))
            {
                if (r.lightmapIndex >= 0 && r.lightmapIndex < lightmaps.Length)
                    slots.Add((PathOf(r.transform), r.lightmapIndex, r.lightmapScaleOffset));
            }
            var lights = new List<(string path, LightBakingOutput output)>();
            foreach (var l in s_Instance.GetComponentsInChildren<Light>(true))
            {
                if (l.bakingOutput.isBaked)
                    lights.Add((PathOf(l.transform), l.bakingOutput));
            }

            var root = PrefabUtility.LoadPrefabContents(s_PrefabPath);
            try
            {
                var outSlots = new List<PrefabLightmaps.Slot>();
                foreach (var s in slots)
                {
                    var t = Resolve(root.transform, s.path);
                    if (t != null && t.TryGetComponent<Renderer>(out var r))
                        outSlots.Add(new PrefabLightmaps.Slot { Renderer = r, Lightmap = s.index, ScaleOffset = s.st });
                }
                var outLights = new List<PrefabLightmaps.BakedLight>();
                foreach (var l in lights)
                {
                    var t = Resolve(root.transform, l.path);
                    if (t != null && t.TryGetComponent<Light>(out var light))
                        outLights.Add(new PrefabLightmaps.BakedLight
                        {
                            Light = light, BakeType = l.output.lightmapBakeType, MixedMode = l.output.mixedLightingMode, OcclusionMaskChannel = l.output.occlusionMaskChannel,
                        });
                }
                if (!root.TryGetComponent<PrefabLightmaps>(out var store))
                    store = root.AddComponent<PrefabLightmaps>();
                store.SetBake(maps, outSlots.ToArray(), outLights.ToArray(), LightmapsMode.NonDirectional);
                store.SetBakeStamp(DateTime.Now.ToString("yyyy-MM-dd HH:mm"), Fingerprint(root));
                // Unity refuses to save a prefab holding a missing script, and only logs it: check, or the bake is lost
                // while this reports OK.
                PrefabUtility.SaveAsPrefabAsset(root, s_PrefabPath, out var saved);
                if (!saved)
                    return $"ERREUR lightmaps cuites mais prefab non enregistré ({s_PrefabPath}) : script manquant ? " +
                           "Voir la console, puis GameObjectUtility.RemoveMonoBehavioursWithMissingScript.";
                return $"OK cuisson terminée : {lightmaps.Length} lightmaps, {outSlots.Count} renderers, " +
                       $"{outLights.Count} lumières, dans {s_OutFolder}";
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>The bake of the current key, copied out of the temporary folder; null if fine, else "ERREUR …".</summary>
        static string CaptureVariant()
        {
            var key = s_Keys[s_KeyIndex];
            var lightmaps = LightmapSettings.lightmaps;
            if (lightmaps == null || lightmaps.Length == 0)
                return $"ERREUR variante « {key} » : la cuisson n'a produit aucune lightmap";
            var baseName = Path.GetFileNameWithoutExtension(s_PrefabPath);
            if (s_KeyIndex == 0)
                foreach (var old in AssetDatabase.FindAssets(baseName + "_Lightmap", new[] { s_OutFolder }))
                    AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(old));
            var maps = new PrefabLightmaps.Map[lightmaps.Length];
            for (var i = 0; i < lightmaps.Length; i++)
            {
                maps[i] = new PrefabLightmaps.Map
                {
                    Color = CopyTexture(lightmaps[i].lightmapColor, $"{baseName}_Lightmap-{key}-{i}_light"),
                    Direction = CopyTexture(lightmaps[i].lightmapDir, $"{baseName}_Lightmap-{key}-{i}_dir"),
                    ShadowMask = CopyTexture(lightmaps[i].shadowMask, $"{baseName}_Lightmap-{key}-{i}_shadowmask"),
                };
            }
            // only what this key shows: a hidden renderer keeps the index of another bake
            var slots = new List<(string path, int index, Vector4 st)>();
            foreach (var r in s_Instance.GetComponentsInChildren<Renderer>(true))
            {
                if (r.enabled && r.gameObject.activeInHierarchy && r.lightmapIndex >= 0 && r.lightmapIndex < lightmaps.Length)
                    slots.Add((PathOf(r.transform), r.lightmapIndex, r.lightmapScaleOffset));
            }
            s_Captured.Add((key, maps, slots));
            if (s_Lights == null)
            {
                s_Lights = new List<(string, LightBakingOutput)>();
                foreach (var l in s_Instance.GetComponentsInChildren<Light>(true))
                    if (l.bakingOutput.isBaked)
                        s_Lights.Add((PathOf(l.transform), l.bakingOutput));
            }
            return null;
        }

        /// <summary>Every variant into the prefab's <see cref="PrefabLightmaps"/> (older bakes forgotten).</summary>
        static string StoreVariants()
        {
            var root = PrefabUtility.LoadPrefabContents(s_PrefabPath);
            try
            {
                if (!root.TryGetComponent<PrefabLightmaps>(out var store))
                    store = root.AddComponent<PrefabLightmaps>();
                store.ClearBake();
                var outLights = new List<PrefabLightmaps.BakedLight>();
                foreach (var l in s_Lights ?? new List<(string, LightBakingOutput)>())
                {
                    var t = Resolve(root.transform, l.path);
                    if (t != null && t.TryGetComponent<Light>(out var light))
                        outLights.Add(new PrefabLightmaps.BakedLight
                        {
                            Light = light, BakeType = l.output.lightmapBakeType, MixedMode = l.output.mixedLightingMode,
                        });
                }
                var lines = new List<string>();
                var mapCount = 0;
                foreach (var (key, maps, slots) in s_Captured)
                {
                    var outSlots = new List<PrefabLightmaps.Slot>();
                    foreach (var sl in slots)
                    {
                        var t = Resolve(root.transform, sl.path);
                        if (t != null && t.TryGetComponent<Renderer>(out var r))
                            outSlots.Add(new PrefabLightmaps.Slot { Renderer = r, Lightmap = sl.index, ScaleOffset = sl.st });
                    }
                    store.SetVariant(key, maps, outSlots.ToArray(), outLights.ToArray(), LightmapsMode.NonDirectional);
                    lines.Add($"{key} {outSlots.Count}");
                    mapCount += maps.Length;
                }
                store.SetDefaultVariant(s_Keys[0]);
                store.SetBakeStamp(DateTime.Now.ToString("yyyy-MM-dd HH:mm"), Fingerprint(root));
                PrefabUtility.SaveAsPrefabAsset(root, s_PrefabPath, out var saved);
                if (!saved)
                    return $"ERREUR lightmaps cuites mais prefab non enregistré ({s_PrefabPath}) : script manquant ? Voir la console.";
                return $"OK cuisson terminée : {s_Captured.Count} variantes ({string.Join(", ", lines)} renderers), " +
                       $"{mapCount} lightmaps, dans {s_OutFolder}";
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        static Bounds BoundsOf(GameObject root)
        {
            var any = false;
            var bounds = new Bounds(root.transform.position, Vector3.zero);
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
            {
                if (!r.enabled)
                    continue;
                if (any)
                    bounds.Encapsulate(r.bounds);
                else
                    bounds = r.bounds;
                any = true;
            }
            return bounds;
        }

        static Texture2D CopyTexture(Texture2D source, string name)
        {
            if (source == null)
                return null;
            var from = AssetDatabase.GetAssetPath(source);
            var to = $"{s_OutFolder}/{name}{Path.GetExtension(from)}";
            AssetDatabase.CopyAsset(from, to);
            if (!SetAndroid(to, s_Options.AndroidMaxSize, s_Options.AndroidFormat))
                AssetDatabase.ImportAsset(to);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(to);
        }

        /// <summary>
        /// Android import (size cap, compression) of the lightmaps of <paramref name="prefabPath"/> already in
        /// <paramref name="folder"/>: the same setting a bake now applies, for lightmaps baked before.
        /// </summary>
        public static string ApplyAndroid(string prefabPath, string folder, int maxSize, TextureImporterFormat format)
        {
            if (Busy)
                return "ERREUR une cuisson est en cours : réessayer après";
            if (maxSize <= 0)
                return "ERREUR taille de lightmap Android non réglée";
            var baseName = Path.GetFileNameWithoutExtension(prefabPath);
            int found = 0, changed = 0;
            foreach (var guid in AssetDatabase.FindAssets(baseName + "_Lightmap t:Texture2D", new[] { folder }))
            {
                found++;
                if (SetAndroid(AssetDatabase.GUIDToAssetPath(guid), maxSize, format))
                    changed++;
            }
            return found == 0
                ? $"ERREUR aucune lightmap de {baseName} dans {folder} : cuire d'abord"
                : $"OK {changed} lightmaps réglées ({found - changed} déjà bonnes) : Android {maxSize} px, {format}";
        }

        /// <summary>The Android import of each lightmap of <paramref name="prefabPath"/>: (path, size, format).</summary>
        public static List<(string path, int maxSize, TextureImporterFormat format)> AndroidState(string prefabPath, string folder)
        {
            var list = new List<(string, int, TextureImporterFormat)>();
            if (!AssetDatabase.IsValidFolder(folder))
                return list;
            foreach (var guid in AssetDatabase.FindAssets(Path.GetFileNameWithoutExtension(prefabPath) + "_Lightmap t:Texture2D",
                         new[] { folder }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetImporter.GetAtPath(path) is not TextureImporter ti)
                    continue;
                var a = ti.GetPlatformTextureSettings("Android");
                list.Add(a.overridden ? (path, a.maxTextureSize, a.format) : (path, ti.maxTextureSize, TextureImporterFormat.Automatic));
            }
            return list;
        }

        /// <summary>Puts the Android override on one texture and reimports it; false when nothing changed (or 0 = off).</summary>
        internal static bool SetAndroid(string path, int maxSize, TextureImporterFormat format)
        {
            if (maxSize <= 0 || AssetImporter.GetAtPath(path) is not TextureImporter ti)
                return false;
            var a = ti.GetPlatformTextureSettings("Android");
            if (a.overridden && a.maxTextureSize == maxSize && a.format == format)
                return false;
            a.overridden = true;
            a.maxTextureSize = maxSize;
            a.format = format;
            ti.SetPlatformTextureSettings(a);
            ti.SaveAndReimport();
            return true;
        }

        static void Finish(string result)
        {
            var folder = s_OutFolder;
            s_PrefabPath = null;
            s_Instance = null;
            s_Preview = null;
            s_Keys = null;
            s_Captured.Clear();
            s_Lights = null;
            var done = s_Options?.Done;
            s_Options = null;
            try
            {
                if (s_Setup != null && s_Setup.Length > 0 && !string.IsNullOrEmpty(s_Setup[0].path))
                    EditorSceneManager.RestoreSceneManagerSetup(s_Setup);
                else
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
            finally
            {
                s_Setup = null;
                if (folder != null)
                {
                    AssetDatabase.DeleteAsset($"{folder}/{k_TempName}.unity");
                    AssetDatabase.DeleteAsset($"{folder}/{k_TempName}.lighting");
                    AssetDatabase.DeleteAsset($"{folder}/{k_TempName}");
                }
            }
            if (result.StartsWith("OK"))
                Debug.Log(result);
            else
                Debug.LogError(result);
            done?.Invoke(result);
        }

        // Sibling indices from the root: names repeat (hundreds of "box_med" side by side), indices do not.
        static string PathOf(Transform t)
        {
            var parts = new List<string>();
            for (; t != null && t != s_Instance.transform; t = t.parent)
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
