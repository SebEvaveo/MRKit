using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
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
    /// cuisson. Le contrôle de build (<see cref="BakedSkyBuildCheck"/>) refuse un ciel qui ne l'est plus.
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
        [Tooltip("Cubemap produit par la probe (texture de la skybox).")]
        public Cubemap m_Cubemap;
        [Tooltip("JSON écrit par l'outil qui peint le dôme : {\"sun\": [azimut, élévation, rayon]} en degrés, dans le repère ci-dessus.")]
        public TextAsset m_PaintInfo;
        [Tooltip("Écart toléré entre le soleil peint et la lumière (degrés).")]
        public float m_Tolerance = 1f;

        [Header("Relevé (écrit par les outils, lu par le script de peinture)")]
        [Tooltip("Direction d'où vient la lumière, relevée par « Relever le soleil » : azimut (0 = +Z, 90 = +X).")]
        public float m_SunAzimuth;
        [Tooltip("Élévation de la lumière (degrés au-dessus de l'horizon).")]
        public float m_SunElevation;
        [Tooltip("Empreinte de ce que la cuisson a vu (scène, dôme, matériaux, shaders, textures).")]
        public string m_BakedHash;
        public string m_BakedDate;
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

        /// <summary>Empreinte de ce que voit la cuisson : dépendances de la scène (hors cubemap produit et scripts).</summary>
        public static string InputsHash(BakedSky sky)
        {
            if (sky.m_BakeScene == null) return "";
            var scene = AssetDatabase.GetAssetPath(sky.m_BakeScene);
            var cube = sky.m_Cubemap != null ? AssetDatabase.GetAssetPath(sky.m_Cubemap) : null;
            var sb = new StringBuilder();
            foreach (var dep in AssetDatabase.GetDependencies(scene, true).OrderBy(p => p, StringComparer.Ordinal))
            {
                if (dep == cube || dep.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || dep.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) continue;
                sb.Append(dep).Append('=').Append(AssetDatabase.GetAssetDependencyHash(dep)).Append(';');
            }
            return Hash128.Compute(sb.ToString()).ToString();
        }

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
        /// note l'empreinte. Refuse si le soleil peint n'est pas sur la lumière.
        /// </summary>
        public static string Bake(string skyPath)
        {
            var sky = AssetDatabase.LoadAssetAtPath<BakedSky>(skyPath);
            if (sky == null) return "ERREUR fiche de ciel introuvable : " + skyPath;
            if (sky.m_BakeScene == null || sky.m_Cubemap == null) return "ERREUR scène de cuisson ou cubemap non renseigné";
            var sunProblem = SunProblem(sky);
            if (sunProblem != null) return "ERREUR " + sunProblem;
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
                var asyncShaders = ShaderUtil.allowAsyncCompilation;
                ShaderUtil.allowAsyncCompilation = false;   // sinon un matériau neuf manque à la capture
                bool ok;
                try { ok = Lightmapping.BakeReflectionProbe(probe, AssetDatabase.GetAssetPath(sky.m_Cubemap)); }
                finally { ShaderUtil.allowAsyncCompilation = asyncShaders; }
                if (!ok) return "ERREUR cuisson refusée par Unity";
                sky.m_BakedHash = InputsHash(sky);
                sky.m_BakedDate = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                EditorUtility.SetDirty(sky);
                AssetDatabase.SaveAssetIfDirty(sky);
                return "OK ciel cuit : " + AssetDatabase.GetAssetPath(sky.m_Cubemap);
            }
            finally
            {
                if (opened && !scene.isDirty) EditorSceneManager.CloseScene(scene, true);
            }
        }

        /// <summary>Ce qui ne va pas (vide = ciel à jour).</summary>
        public static List<string> Problems(BakedSky sky)
        {
            var list = new List<string>();
            if (sky.m_Cubemap == null) { list.Add("pas de cubemap"); return list; }
            var sun = SunProblem(sky);
            if (sun != null) list.Add(sun);
            if (string.IsNullOrEmpty(sky.m_BakedHash)) list.Add("jamais cuit par l'outil (BakedSkies.Bake)");
            else if (sky.m_BakedHash != InputsHash(sky)) list.Add("dôme, matériau ou scène modifiés depuis la cuisson du " + sky.m_BakedDate + " : recuire");
            return list;
        }

        static string SunProblem(BakedSky sky)
        {
            var light = LightDirection(sky, out var error);
            if (light == null) return error;
            if (BakedSkies.Gap(light.Value.az, light.Value.el, sky.m_SunAzimuth, sky.m_SunElevation) > sky.m_Tolerance)
                return $"la lumière vient maintenant de ({light.Value.az:0.#}°, {light.Value.el:0.#}°), relevé ({sky.m_SunAzimuth:0.#}°, {sky.m_SunElevation:0.#}°) : relever le soleil, repeindre le dôme, recuire";
            var painted = PaintedSun(sky);
            if (painted == null) return "soleil peint inconnu (m_PaintInfo)";
            if (Gap(light.Value.az, light.Value.el, painted.Value.az, painted.Value.el) > sky.m_Tolerance)
                return $"soleil peint à ({painted.Value.az:0.#}°, {painted.Value.el:0.#}°), lumière à ({light.Value.az:0.#}°, {light.Value.el:0.#}°) : repeindre le dôme, recuire";
            return null;
        }

        public static string Status(string skyPath)
        {
            var sky = AssetDatabase.LoadAssetAtPath<BakedSky>(skyPath);
            if (sky == null) return "ERREUR fiche de ciel introuvable : " + skyPath;
            var problems = Problems(sky);
            return problems.Count == 0 ? "OK ciel à jour (cuit le " + sky.m_BakedDate + ")" : "ERREUR " + string.Join(" ; ", problems);
        }

        /// <summary>Fiches de ciel dont le plateau est celui donné.</summary>
        public static IEnumerable<BakedSky> ForBoard(string boardPath) =>
            AssetDatabase.FindAssets("t:" + nameof(BakedSky))
                .Select(g => AssetDatabase.LoadAssetAtPath<BakedSky>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(s => s != null && s.m_Board != null && AssetDatabase.GetAssetPath(s.m_Board) == boardPath);
    }

    /// <summary>Contrôle avant build : un ciel cuit pour le plateau de l'XP doit être à jour, sinon le build est bloqué.</summary>
    public sealed class BakedSkyBuildCheck : IXpBuildCheck
    {
        public IEnumerable<Check> Run(string xpId)
        {
            var board = XpExtensions.BakePrefabOf(xpId);
            if (string.IsNullOrEmpty(board)) yield break;
            foreach (var sky in BakedSkies.ForBoard(board))
            {
                var problems = BakedSkies.Problems(sky);
                yield return problems.Count == 0
                    ? new Check("Ciel cuit", CheckLevel.Ok, sky.name + " à jour (" + sky.m_BakedDate + ")")
                    : new Check("Ciel cuit", CheckLevel.Block, sky.name + " : " + string.Join(" ; ", problems));
            }
        }
    }
}
