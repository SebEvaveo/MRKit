using System;
using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Evaveo.MRKit.Lighting.Editor
{
    /// <summary>
    /// Ciel cuit : une skybox Cubemap tirée d'une reflection probe placée au centre d'un dôme peint (scène de cuisson),
    /// avec un soleil peint dans la direction d'une lumière du plateau. Cette fiche relie les trois et sait dire si le
    /// cubemap est encore juste : lumière déplacée, soleil peint ailleurs, dôme / matériau / scène changés depuis la
    /// cuisson. Le contrôle de build (<see cref="BakedSkyBuildCheck"/>) refuse un ciel qui ne l'est plus ; un shader qui a
    /// évolué depuis ne fait qu'avertir.
    /// <para>Le soleil est repéré dans le repère <see cref="m_FramePath"/> du plateau (la maquette) : le ciel est cuit
    /// dans ce repère et <c>BoardDive</c> le fait tourner avec elle.</para>
    /// </summary>
    [CreateAssetMenu(menuName = "MRKit/Ciel cuit", fileName = "BakedSky")]
    public sealed class BakedSky : ScriptableObject
    {
        [Header("Lumière")]
        [Tooltip("Prefab du plateau qui porte la lumière (celui de la fiche).")]
        public GameObject m_Board;
        [Tooltip("Chemin, sous le plateau, du repère dans lequel le ciel est cuit (la maquette que BoardDive fait tourner). Vide = racine du plateau.")]
        public string m_FramePath;
        [Tooltip("Chemin, sous le plateau, de la lumière directionnelle que le soleil peint doit suivre.")]
        public string m_LightPath;

        [Header("Ciel")]
        [Tooltip("Scène de cuisson : le dôme et une reflection probe à son centre (dôme en Reflection Probe Static).")]
        public SceneAsset m_BakeScene;
        [Tooltip("Cubemap produit par la probe (texture de la skybox). Vide : créé à la première cuisson, à côté de la fiche.")]
        public Cubemap m_Cubemap;
        [Tooltip("Matériau Skybox/Cubemap qui affiche le cubemap (celui que BoardDive pose pendant la plongée).")]
        public Material m_SkyMaterial;
        [Tooltip("JSON écrit par l'outil qui peint le dôme : {\"sun\": [azimut, élévation, rayon]} en degrés, dans le repère ci-dessus.")]
        public TextAsset m_PaintInfo;
        [Tooltip("Écart toléré entre le soleil peint et la lumière (degrés).")]
        public float m_Tolerance = 1f;

        [Header("Relevé (écrit par les outils, lu par le script de peinture)")]
        [Tooltip("Direction d'où vient la lumière, relevée par « Relever le soleil » : azimut (0 = +Z, 90 = +X).")]
        public float m_SunAzimuth;
        [Tooltip("Élévation de la lumière (degrés au-dessus de l'horizon).")]
        public float m_SunElevation;
        public string m_BakedDate;
        [Tooltip("Ce que la cuisson a vu (scène, dôme, valeurs des matériaux, textures, shaders), pour nommer ce qui change ensuite.")]
        public BakedSkyInputs.Entry[] m_BakedInputs = Array.Empty<BakedSkyInputs.Entry>();
    }

    /// <summary>Outils du ciel cuit (appelables en CLI : <c>BakedSkies.Survey/Bake/Status("&lt;chemin de la fiche&gt;")</c>).</summary>
    public static class BakedSkies
    {
        /// <summary>Direction d'où vient la lumière (azimut, élévation en degrés) dans le repère du plateau ; null si introuvable.</summary>
        public static (float az, float el)? LightDirection(BakedSky sky, out string error)
        {
            error = null;
            if (sky.m_Board == null) { error = "pas de plateau"; return null; }
            var frame = string.IsNullOrEmpty(sky.m_FramePath) ? sky.m_Board.transform : sky.m_Board.transform.Find(sky.m_FramePath);
            var light = string.IsNullOrEmpty(sky.m_LightPath) ? null : sky.m_Board.transform.Find(sky.m_LightPath);
            if (frame == null) { error = $"repère {sky.m_FramePath} introuvable sous {sky.m_Board.name}"; return null; }
            if (light == null) { error = $"lumière {sky.m_LightPath} introuvable sous {sky.m_Board.name}"; return null; }
            return ToAngles(frame.InverseTransformDirection(-light.forward));
        }

        public static (float az, float el) ToAngles(Vector3 d)
        {
            d.Normalize();
            var az = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            if (az < 0f) az += 360f;
            return (az, Mathf.Asin(Mathf.Clamp(d.y, -1f, 1f)) * Mathf.Rad2Deg);
        }

        public static Vector3 FromAngles(float az, float el)
        {
            float a = az * Mathf.Deg2Rad, e = el * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(a) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Cos(a) * Mathf.Cos(e));
        }

        /// <summary>Angle (degrés) entre deux directions données en azimut / élévation.</summary>
        public static float Gap(float az0, float el0, float az1, float el1) =>
            Vector3.Angle(FromAngles(az0, el0), FromAngles(az1, el1));

        /// <summary>Soleil peint (azimut, élévation) lu dans <see cref="BakedSky.m_PaintInfo"/> ; null si absent.</summary>
        public static (float az, float el)? PaintedSun(BakedSky sky)
        {
            if (sky.m_PaintInfo == null) return null;
            var info = JsonUtility.FromJson<PaintInfo>(sky.m_PaintInfo.text);
            return info?.sun != null && info.sun.Length >= 2 ? (info.sun[0], info.sun[1]) : null;
        }

        [Serializable] class PaintInfo { public float[] sun; }

        /// <summary>Relevé de ce que voit la cuisson aujourd'hui (<see cref="BakedSkyInputs"/>).</summary>
        static List<BakedSkyInputs.Entry> Inputs(BakedSky sky) => BakedSkyInputs.Collect(
            AssetDatabase.GetAssetPath(sky.m_BakeScene), sky.m_Cubemap != null ? AssetDatabase.GetAssetPath(sky.m_Cubemap) : null);

        /// <summary>Relève la direction de la lumière dans la fiche (le script de peinture du dôme la lit).</summary>
        public static string Survey(string skyPath)
        {
            var sky = AssetDatabase.LoadAssetAtPath<BakedSky>(skyPath);
            if (sky == null) return "ERREUR fiche de ciel introuvable : " + skyPath;
            var dir = LightDirection(sky, out var error);
            if (dir == null) return "ERREUR " + error;
            Undo.RecordObject(sky, "Relever le soleil");
            sky.m_SunAzimuth = Mathf.Round(dir.Value.az * 10f) / 10f;
            sky.m_SunElevation = Mathf.Round(dir.Value.el * 10f) / 10f;
            EditorUtility.SetDirty(sky);
            AssetDatabase.SaveAssetIfDirty(sky);
            return $"OK soleil relevé : azimut {sky.m_SunAzimuth:0.#}, élévation {sky.m_SunElevation:0.#}";
        }

        /// <summary>
        /// Cuit le cubemap : ouvre la scène de cuisson en additif si besoin (refermée ensuite), cuit sa reflection probe,
        /// note ce qu'elle a vu. Refuse si le soleil peint n'est pas sur la lumière.
        /// </summary>
        public static string Bake(string skyPath)
        {
            var sky = AssetDatabase.LoadAssetAtPath<BakedSky>(skyPath);
            if (sky == null) return "ERREUR fiche de ciel introuvable : " + skyPath;
            if (sky.m_BakeScene == null) return "ERREUR scène de cuisson non renseignée";
            var sunProblem = SunProblem(sky);
            if (sunProblem != null) return "ERREUR " + sunProblem;
            var cubePath = sky.m_Cubemap != null ? AssetDatabase.GetAssetPath(sky.m_Cubemap) : DefaultCubemapPath(skyPath, sky);
            var scenePath = AssetDatabase.GetAssetPath(sky.m_BakeScene);
            var scene = EditorSceneManager.GetSceneByPath(scenePath);
            var opened = false;
            if (!scene.isLoaded)
            {
                scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
                opened = true;
            }
            try
            {
                var probe = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<ReflectionProbe>(true)).FirstOrDefault();
                if (probe == null) return "ERREUR pas de reflection probe dans " + scenePath;
                var fixedDomes = PrepareDomes(scene, probe);
                if (fixedDomes > 0 && !EditorSceneManager.SaveScene(scene))
                    return "ERREUR scène de cuisson non enregistrée : " + scenePath;
                var asyncShaders = ShaderUtil.allowAsyncCompilation;
                ShaderUtil.allowAsyncCompilation = false;   // sinon un matériau neuf manque à la capture
                bool ok;
                // Deux captures : à froid (après un import), la première face est prise avant que le shader et les textures du
                // dôme soient prêts (face vide, ou sans ses traits de crayon). La première chauffe, la seconde est gardée.
                try { ok = Lightmapping.BakeReflectionProbe(probe, cubePath) && Lightmapping.BakeReflectionProbe(probe, cubePath); }
                finally { ShaderUtil.allowAsyncCompilation = asyncShaders; }
                if (!ok) return "ERREUR cuisson refusée par Unity";
                ConfigureCubemapImport(cubePath);
                sky.m_Cubemap = AssetDatabase.LoadAssetAtPath<Cubemap>(cubePath);
                if (sky.m_SkyMaterial != null && sky.m_SkyMaterial.HasProperty("_Tex") && sky.m_SkyMaterial.GetTexture("_Tex") != sky.m_Cubemap)
                {
                    sky.m_SkyMaterial.SetTexture("_Tex", sky.m_Cubemap);
                    EditorUtility.SetDirty(sky.m_SkyMaterial);
                    AssetDatabase.SaveAssetIfDirty(sky.m_SkyMaterial);
                }
                sky.m_BakedInputs = Inputs(sky).ToArray();
                sky.m_BakedDate = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                EditorUtility.SetDirty(sky);
                AssetDatabase.SaveAssetIfDirty(sky);
                return "OK ciel cuit : " + cubePath + (fixedDomes > 0 ? $" ({fixedDomes} renderer(s) passés en Reflection Probe Static)" : "");
            }
            finally
            {
                if (opened && !scene.isDirty) EditorSceneManager.CloseScene(scene, true);
            }
        }

        static string DefaultCubemapPath(string skyPath, BakedSky sky) =>
            System.IO.Path.GetDirectoryName(skyPath).Replace('\\', '/') + "/TX_Sky_" + ShortName(sky) + ".exr";

        static string ShortName(BakedSky sky) => sky.name.StartsWith("BakedSky_") ? sky.name.Substring(9) : sky.name;

        /// <summary>
        /// Ce que la probe doit voir : tout renderer de la scène (le dôme) en Reflection Probe Static, sur un calque que la
        /// probe capture (sinon cubemap uni, de la couleur de fond). Renvoie le nombre de renderers corrigés.
        /// </summary>
        static int PrepareDomes(UnityEngine.SceneManagement.Scene scene, ReflectionProbe probe)
        {
            var count = 0;
            foreach (var r in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(true)))
            {
                var go = r.gameObject;
                var flags = GameObjectUtility.GetStaticEditorFlags(go);
                var inMask = (probe.cullingMask & (1 << go.layer)) != 0;
                if ((flags & StaticEditorFlags.ReflectionProbeStatic) != 0 && inMask) continue;
                GameObjectUtility.SetStaticEditorFlags(go, flags | StaticEditorFlags.ReflectionProbeStatic);
                if (!inMask) probe.cullingMask |= 1 << go.layer;
                count++;
            }
            return count;
        }

        /// <summary>Cubemap net : ni convolution (flou spéculaire) ni mips ; ASTC 6x6 sur Android.</summary>
        static void ConfigureCubemapImport(string cubePath)
        {
            if (AssetImporter.GetAtPath(cubePath) is not TextureImporter ti) return;
            var settings = new TextureImporterSettings();
            ti.ReadTextureSettings(settings);
            var android = ti.GetPlatformTextureSettings("Android");
            var wanted = settings.textureShape == TextureImporterShape.TextureCube
                         && settings.cubemapConvolution == TextureImporterCubemapConvolution.None
                         && !settings.mipmapEnabled && settings.filterMode == FilterMode.Bilinear
                         && android.overridden && android.format == TextureImporterFormat.ASTC_6x6;
            if (wanted) return;
            settings.textureShape = TextureImporterShape.TextureCube;
            settings.generateCubemap = TextureImporterGenerateCubemap.AutoCubemap;
            settings.cubemapConvolution = TextureImporterCubemapConvolution.None;
            settings.seamlessCubemap = true;
            settings.mipmapEnabled = false;
            settings.filterMode = FilterMode.Bilinear;
            ti.SetTextureSettings(settings);
            ti.maxTextureSize = 2048;
            android.overridden = true;
            android.maxTextureSize = 2048;
            android.format = TextureImporterFormat.ASTC_6x6;
            ti.SetPlatformTextureSettings(android);
            ti.SaveAndReimport();
        }

        /// <summary>
        /// Crée un ciel cuit pour le plateau d'une XP, dans <paramref name="folder"/> : la fiche <c>BakedSky_&lt;nom&gt;</c>
        /// (repère = contenu de la plongée, lumière = première lumière directionnelle du plateau, relevée), la scène de
        /// cuisson <c>SkyBake_&lt;nom&gt;</c> (une reflection probe ; le dôme <paramref name="dome"/> s'il est donné) et le
        /// matériau Skybox/Cubemap <c>M_Sky_&lt;nom&gt;</c>. La scène ouverte n'est pas touchée.
        /// </summary>
        public static string Create(string xpId, string folder, string name, GameObject dome = null)
        {
            var boardPath = XpExtensions.BakePrefabOf(xpId);
            var board = string.IsNullOrEmpty(boardPath) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(boardPath);
            if (board == null) return $"ERREUR aucun plateau pour {xpId}";
            if (string.IsNullOrEmpty(folder) || !AssetDatabase.IsValidFolder(folder)) return "ERREUR dossier introuvable : " + folder;
            if (string.IsNullOrEmpty(name) || name.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0 || name.Contains(' '))
                return "ERREUR nom invalide (sans espace) : " + name;
            var skyPath = $"{folder}/BakedSky_{name}.asset";
            var scenePath = $"{folder}/SkyBake_{name}.unity";
            var matPath = $"{folder}/M_Sky_{name}.mat";
            foreach (var p in new[] { skyPath, scenePath, matPath })
                if (AssetDatabase.LoadMainAssetAtPath(p) != null) return "ERREUR existe déjà : " + p;
            var light = board.GetComponentsInChildren<Light>(true).FirstOrDefault(l => l.type == LightType.Directional);
            if (light == null) return $"ERREUR pas de lumière directionnelle sous {board.name} : le soleil peint la suit";

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                const int layer = 31;
                var probeGo = new GameObject("SkyProbe");
                EditorSceneManager.MoveGameObjectToScene(probeGo, scene);
                var probe = probeGo.AddComponent<ReflectionProbe>();
                probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Custom;
                probe.resolution = 2048;
                probe.hdr = true;
                probe.nearClipPlane = 0.05f;
                probe.farClipPlane = 10f;
                probe.size = Vector3.one * 10f;
                probe.clearFlags = UnityEngine.Rendering.ReflectionProbeClearFlags.SolidColor;
                probe.backgroundColor = new Color(0.887f, 0.829f, 0.679f);   // papier
                probe.cullingMask = 1 << layer;
                if (dome != null)
                {
                    var d = (GameObject)PrefabUtility.InstantiatePrefab(dome, scene);
                    d.name = "SkyDome";
                    foreach (var t in d.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
                    foreach (var r in d.GetComponentsInChildren<Renderer>(true))
                    {
                        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        r.receiveShadows = false;
                        r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                        r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                        GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.ReflectionProbeStatic);
                    }
                }
                if (!EditorSceneManager.SaveScene(scene, scenePath)) return "ERREUR scène non enregistrée : " + scenePath;
            }
            finally { EditorSceneManager.CloseScene(scene, true); }

            var shader = Shader.Find("Skybox/Cubemap");
            var mat = new Material(shader) { name = "M_Sky_" + name };
            mat.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f, 0.5f));
            AssetDatabase.CreateAsset(mat, matPath);

            var sky = ScriptableObject.CreateInstance<BakedSky>();
            sky.m_Board = board;
            var dive = board.GetComponentsInChildren<MonoBehaviour>(true).FirstOrDefault(m => m != null && m.GetType().Name == "BoardDive");
            var content = dive != null ? new SerializedObject(dive).FindProperty("m_Content")?.objectReferenceValue as Transform : null;
            sky.m_FramePath = content != null ? AnimationUtility.CalculateTransformPath(content, board.transform) : "";
            sky.m_LightPath = AnimationUtility.CalculateTransformPath(light.transform, board.transform);
            sky.m_BakeScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath);
            sky.m_SkyMaterial = mat;
            AssetDatabase.CreateAsset(sky, skyPath);
            var survey = Survey(skyPath);
            return $"OK ciel créé : {skyPath} (scène {scenePath}, matériau {matPath}) ; {survey}";
        }

        /// <summary>Le composant BoardDive du plateau (module Table), sans en dépendre : lu par sérialisation.</summary>
        static MonoBehaviour DiveOf(BakedSky sky) => sky.m_Board == null ? null
            : sky.m_Board.GetComponentsInChildren<MonoBehaviour>(true).FirstOrDefault(m => m != null && m.GetType().Name == "BoardDive");

        /// <summary>Le ciel de la plongée du plateau est-il ce matériau ? null = pas de BoardDive sur le plateau.</summary>
        public static bool? IsHooked(BakedSky sky)
        {
            var dive = DiveOf(sky);
            if (dive == null) return null;
            return sky.m_SkyMaterial != null && new SerializedObject(dive).FindProperty("m_Sky")?.objectReferenceValue == sky.m_SkyMaterial;
        }

        /// <summary>Pose le matériau du ciel dans le champ « ciel » du BoardDive du prefab plateau.</summary>
        public static string Hook(string skyPath)
        {
            var sky = AssetDatabase.LoadAssetAtPath<BakedSky>(skyPath);
            if (sky == null) return "ERREUR fiche de ciel introuvable : " + skyPath;
            if (sky.m_SkyMaterial == null) return "ERREUR pas de matériau de ciel dans la fiche";
            var dive = DiveOf(sky);
            if (dive == null) return $"ERREUR pas de BoardDive sous {(sky.m_Board != null ? sky.m_Board.name : "le plateau")}";
            var so = new SerializedObject(dive);
            so.FindProperty("m_Sky").objectReferenceValue = sky.m_SkyMaterial;
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SavePrefabAsset(dive.transform.root.gameObject);
            return $"OK ciel de la plongée : {sky.m_SkyMaterial.name} sur {sky.m_Board.name}";
        }

        /// <summary>Ouvre la scène de cuisson en additif (la scène ouverte reste), pour retoucher le dôme.</summary>
        public static string OpenBakeScene(string skyPath)
        {
            var sky = AssetDatabase.LoadAssetAtPath<BakedSky>(skyPath);
            if (sky == null || sky.m_BakeScene == null) return "ERREUR fiche ou scène de cuisson introuvable";
            var path = AssetDatabase.GetAssetPath(sky.m_BakeScene);
            if (!EditorSceneManager.GetSceneByPath(path).isLoaded) EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            return "OK scène ouverte en additif : " + path;
        }

        /// <summary>Ce qui ne va pas et bloque le build (vide = ciel juste).</summary>
        public static List<string> Problems(BakedSky sky)
        {
            var list = new List<string>();
            if (sky.m_BakeScene == null) { list.Add("pas de scène de cuisson"); return list; }
            var sun = SunProblem(sky);
            if (sun != null) list.Add(sun);
            if (sky.m_Cubemap == null || string.IsNullOrEmpty(sky.m_BakedDate)) list.Add("jamais cuit par l'outil (BakedSkies.Bake)");
            else if (Changes(sky).blocking is { Count: > 0 } changed)
                list.Add("modifié depuis la cuisson du " + sky.m_BakedDate + " : " + Names(changed) + " ; recuire");
            return list;
        }

        /// <summary>
        /// Ce qui mérite une nouvelle cuisson sans bloquer le build : shader ou réglages d'import changés depuis (le shader de
        /// la DA vit dans le Kit et évolue sans que le ciel change), ou fiche cuite avant le relevé par entrée.
        /// </summary>
        public static List<string> Warnings(BakedSky sky)
        {
            var list = new List<string>();
            if (sky.m_BakeScene == null || sky.m_Cubemap == null || string.IsNullOrEmpty(sky.m_BakedDate)) return list;
            if (sky.m_BakedInputs == null || sky.m_BakedInputs.Length == 0)
                list.Add("cuit le " + sky.m_BakedDate + " sans relevé des entrées : recuire pour suivre les changements");
            else if (Changes(sky).warnings is { Count: > 0 } changed)
                list.Add("a évolué depuis la cuisson du " + sky.m_BakedDate + " : " + Names(changed) + " ; recuire si le rendu du dôme a changé");
            return list;
        }

        static (List<string> blocking, List<string> warnings) Changes(BakedSky sky) =>
            BakedSkyInputs.Compare(sky.m_BakedInputs ?? Array.Empty<BakedSkyInputs.Entry>(), Inputs(sky));

        static string Names(List<string> names) =>
            string.Join(", ", names.Take(5)) + (names.Count > 5 ? $" et {names.Count - 5} autre(s)" : "");

        public static string SunProblem(BakedSky sky)
        {
            var light = LightDirection(sky, out var error);
            if (light == null) return error;
            if (BakedSkies.Gap(light.Value.az, light.Value.el, sky.m_SunAzimuth, sky.m_SunElevation) > sky.m_Tolerance)
                return $"la lumière vient maintenant de ({light.Value.az:0.#}°, {light.Value.el:0.#}°), relevé ({sky.m_SunAzimuth:0.#}°, {sky.m_SunElevation:0.#}°) : relever le soleil, repeindre le dôme, recuire";
            var painted = PaintedSun(sky);
            if (painted == null) return null;   // ciel sans soleil peint : rien à aligner
            if (Gap(light.Value.az, light.Value.el, painted.Value.az, painted.Value.el) > sky.m_Tolerance)
                return $"soleil peint à ({painted.Value.az:0.#}°, {painted.Value.el:0.#}°), lumière à ({light.Value.az:0.#}°, {light.Value.el:0.#}°) : repeindre le dôme, recuire";
            return null;
        }

        public static string Status(string skyPath)
        {
            var sky = AssetDatabase.LoadAssetAtPath<BakedSky>(skyPath);
            if (sky == null) return "ERREUR fiche de ciel introuvable : " + skyPath;
            var problems = Problems(sky);
            if (problems.Count > 0) return "ERREUR " + string.Join(" ; ", problems);
            var warnings = Warnings(sky);
            return warnings.Count == 0 ? "OK ciel à jour (cuit le " + sky.m_BakedDate + ")" : "OK ATTENTION " + string.Join(" ; ", warnings);
        }

        /// <summary>Fiches de ciel dont le plateau est celui donné.</summary>
        public static IEnumerable<BakedSky> ForBoard(string boardPath) =>
            AssetDatabase.FindAssets("t:" + nameof(BakedSky))
                .Select(g => AssetDatabase.LoadAssetAtPath<BakedSky>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(s => s != null && s.m_Board != null && AssetDatabase.GetAssetPath(s.m_Board) == boardPath);
    }

    /// <summary>Contrôle avant build : un ciel cuit pour le plateau de l'XP doit être juste, sinon le build est bloqué.</summary>
    public sealed class BakedSkyBuildCheck : IXpBuildCheck
    {
        public IEnumerable<Check> Run(string xpId)
        {
            var board = XpExtensions.BakePrefabOf(xpId);
            if (string.IsNullOrEmpty(board)) yield break;
            foreach (var sky in BakedSkies.ForBoard(board))
            {
                var problems = BakedSkies.Problems(sky);
                if (problems.Count > 0)
                {
                    yield return new Check("Ciel cuit", CheckLevel.Block, sky.name + " : " + string.Join(" ; ", problems));
                    continue;
                }
                var warnings = BakedSkies.Warnings(sky);
                yield return warnings.Count == 0
                    ? new Check("Ciel cuit", CheckLevel.Ok, sky.name + " à jour (" + sky.m_BakedDate + ")")
                    : new Check("Ciel cuit", CheckLevel.Warn, sky.name + " : " + string.Join(" ; ", warnings));
            }
        }
    }
}
