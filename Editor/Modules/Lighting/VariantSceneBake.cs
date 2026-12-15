using System.Collections.Generic;
using System.IO;
using Evaveo.MRKit.Core.Modules;
using Evaveo.MRKit.Editor.Package;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Evaveo.MRKit.Lighting.Editor
{
    /// <summary>
    /// Cuisson d'une variante par clé <b>dans la scène ouverte</b> (2026-12-10, repris de <c>EpochLightmapBake</c> de la
    /// branche art), derrière les boutons de l'inspecteur de <see cref="LightmapVariantDriver"/>. Pour la scène de travail
    /// de l'artiste, avec son soleil et ses réglages d'éclairage (<see cref="PrefabLightmapBaker"/> cuit, lui, le prefab
    /// seul dans une scène temporaire). Pour chaque clé demandée : aperçu de la clé (<see cref="ILightmapKeyEditorPreview"/>
    /// de la source, ex. les époques de Plateau3D) → cuisson asynchrone de la scène → <see cref="LightmapVariantCapture.Capture"/>
    /// tant que la clé est montrée. À la fin (ou à l'arrêt) : scène remise, données d'éclairage propres à la scène
    /// retirées, variantes reportées dans le prefab, scène enregistrée. Résultat en console, « OK … » / « ERREUR … ».
    /// </summary>
    public static class VariantSceneBake
    {
        /// <summary>Taille max des lightmaps sur Android.</summary>
        public const int AndroidMaxSize = 2048;

        static LightmapVariantDriver s_Target;
        static MonoBehaviour s_Source;
        static ILightmapKeyEditorPreview s_Preview;
        static Transform s_Root;
        static string s_Folder;
        static readonly Queue<string> s_Pending = new();
        static string s_Key;
        static int s_Total, s_Done;
        static readonly List<string> s_Log = new();

        public static bool Running => s_Target != null;
        /// <summary>« apogee (2/5) » pendant une cuisson, sinon null.</summary>
        public static string Status => Running ? $"{s_Key} ({s_Done + 1}/{s_Total})" : null;

        /// <summary>La source de clé du pilote : son champ Source, sinon la première de lui ou d'un parent.</summary>
        public static MonoBehaviour SourceOf(LightmapVariantDriver driver)
        {
            if (driver == null) return null;
            var set = new SerializedObject(driver).FindProperty("m_Source")?.objectReferenceValue as MonoBehaviour;
            if (set is ILightmapKeySource) return set;
            foreach (var c in driver.GetComponentsInParent<MonoBehaviour>(true))
                if (c is ILightmapKeySource) return c;
            return null;
        }

        /// <summary>Les clés à cuire, dans l'ordre de la source.</summary>
        public static IReadOnlyList<string> KeysOf(LightmapVariantDriver driver) =>
            (SourceOf(driver) as ILightmapKeySource)?.LightmapKeyOrder ?? new List<string>();

        static PrefabLightmaps StoreOf(LightmapVariantDriver driver) =>
            driver.Lightmaps != null ? driver.Lightmaps : driver.GetComponentInParent<PrefabLightmaps>(true);

        /// <summary>Raison pour laquelle on ne peut pas cuire maintenant (null = possible).</summary>
        public static string Blocker(LightmapVariantDriver driver)
        {
            if (driver == null) return "Pas de composant.";
            if (Application.isPlaying) return "Sortir du mode Play.";
            if (Running) return "Une cuisson par clé est en cours.";
            if (Lightmapping.isRunning || PrefabLightmapBaker.Busy) return "Une cuisson est déjà en cours.";
            if (EditorUtility.IsPersistent(driver) || PrefabStageUtility.GetPrefabStage(driver.gameObject) != null)
                return "Cuire depuis une scène qui contient le prefab (pas depuis le prefab).";
            var scene = driver.gameObject.scene;
            if (string.IsNullOrEmpty(scene.path)) return "Enregistrer la scène d'abord.";
            if (SceneManager.sceneCount != 1) return "Une seule scène ouverte : la cuisson prend toutes les scènes ouvertes.";
            if (scene.isDirty) return "Scène modifiée : l'enregistrer d'abord (elle est enregistrée à la fin de la cuisson).";
            if (!Lightmapping.TryGetLightingSettings(out _)) return "La scène n'a pas de réglages d'éclairage (fenêtre Lighting).";
            var source = SourceOf(driver);
            if (source == null) return "Pas de source de clé (ex. CarteBoard) sur cet objet ni ses parents.";
            if (LightmapKeyEditorPreview.For(source) == null) return "Aucun aperçu Editor pour " + source.GetType().Name + ".";
            if (KeysOf(driver).Count == 0) return "La source n'a pas de clé.";
            if (StoreOf(driver) == null) return "Pas de PrefabLightmaps sur cet objet ni ses parents.";
            return null;
        }

        /// <summary>Dossier des lightmaps : « &lt;scène&gt;_Variantes » à côté de la scène de cuisson.</summary>
        public static string FolderOf(LightmapVariantDriver driver)
        {
            var path = driver.gameObject.scene.path;
            if (string.IsNullOrEmpty(path)) return null;
            return Path.GetDirectoryName(path)!.Replace('\\', '/') + "/" + Path.GetFileNameWithoutExtension(path) + "_Variantes";
        }

        /// <summary>Lance la cuisson des clés <paramref name="keys"/>, l'une après l'autre.</summary>
        public static string Start(LightmapVariantDriver driver, IEnumerable<string> keys)
        {
            var blocker = Blocker(driver);
            if (blocker != null) return "ERREUR " + blocker;
            s_Pending.Clear();
            foreach (var k in keys) if (!string.IsNullOrEmpty(k) && !s_Pending.Contains(k)) s_Pending.Enqueue(k);
            if (s_Pending.Count == 0) return "ERREUR aucune clé à cuire";

            s_Target = driver;
            s_Source = SourceOf(driver);
            s_Preview = LightmapKeyEditorPreview.For(s_Source);
            s_Root = StoreOf(driver).transform;
            s_Folder = FolderOf(driver);
            s_Total = s_Pending.Count;
            s_Done = 0;
            s_Log.Clear();

            // avant le premier aperçu : il relève l'état de la scène et le remet à la fin
            PrepareRenderers(s_Root, s_Log);

            Next();
            return Running ? $"OK cuisson de {s_Total} variante(s) lancée" : "ERREUR " + string.Join(" ; ", s_Log);
        }

        /// <summary>
        /// Fixe : contribue à la GI et porte une ombre, il doit être dans la cuisson. Un renderer cuit perd son ombre temps
        /// réel au runtime (<see cref="PrefabLightmaps"/>, son ombre est dans le shadowmask) ; si cet état restait dans la
        /// scène, la cuisson suivante le cuisait sans ombre portée (bâtiments de la ville neuve, 2026-12-08).
        /// Mobile (<see cref="BakeExclude"/>, Animator : personnages, bateaux) : ni GI ni lightmap, ombre temps réel.
        /// Jamais de batching statique : le prefab bouge sur la table.
        /// </summary>
        static void PrepareRenderers(Transform root, List<string> log)
        {
            int baked = 0, mobile = 0, shadows = 0;
            foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if ((mr.gameObject.hideFlags & HideFlags.DontSave) != 0) continue;   // objets d'aperçu (oiseaux…) : mobiles
                var moving = BakeExclude.IsMobile(mr);
                var f = GameObjectUtility.GetStaticEditorFlags(mr.gameObject);
                var want = (moving ? f & ~StaticEditorFlags.ContributeGI : f | StaticEditorFlags.ContributeGI)
                           & ~StaticEditorFlags.BatchingStatic;
                if (want != f)
                {
                    GameObjectUtility.SetStaticEditorFlags(mr.gameObject, want);
                    if (moving) mobile++; else baked++;
                }
                if (mr.shadowCastingMode == ShadowCastingMode.Off) { mr.shadowCastingMode = ShadowCastingMode.On; shadows++; }
            }
            if (log == null) return;
            if (baked > 0) log.Add($"{baked} objet(s) passés en Contribute GI");
            if (mobile > 0) log.Add($"{mobile} objet(s) mobiles sortis de la cuisson");
            if (shadows > 0) log.Add($"{shadows} objet(s) : ombre portée remise");
        }

        /// <summary>Arrête après la clé en cours de cuisson (abandonnée) ; ce qui est déjà capturé est gardé.</summary>
        public static void Stop()
        {
            if (!Running) return;
            s_Pending.Clear();
            if (Lightmapping.isRunning) Lightmapping.Cancel(); // → OnCancelled → Finish
            else Finish("arrêtée");
        }

        static void Next()
        {
            if (s_Pending.Count == 0) { Finish(null); return; }
            s_Key = s_Pending.Dequeue();
            if (!s_Preview.Show(s_Source, s_Key)) { Finish("« " + s_Key + " » impossible à montrer"); return; }
            PrepareRenderers(s_Root, null);
            Lightmapping.bakeCompleted += OnCompleted;
            Lightmapping.bakeCancelled += OnCancelled;
            if (!Lightmapping.BakeAsync()) { Unhook(); Finish("la cuisson de " + s_Key + " n'a pas démarré"); }
        }

        static void Unhook()
        {
            Lightmapping.bakeCompleted -= OnCompleted;
            Lightmapping.bakeCancelled -= OnCancelled;
        }

        static void OnCancelled()
        {
            Unhook();
            EditorApplication.delayCall += () => Finish("cuisson annulée pendant " + s_Key);
        }

        static void OnCompleted()
        {
            Unhook();
            // hors de l'évènement de fin de cuisson : la capture copie des assets
            EditorApplication.delayCall += Captured;
        }

        static void Captured()
        {
            if (!Running) return;
            var res = LightmapVariantCapture.Capture(s_Root, s_Key, s_Folder, AndroidMaxSize);
            s_Log.Add(s_Key + " : " + res);
            if (res.StartsWith("ERREUR")) { Finish("capture de " + s_Key + " ratée"); return; }
            s_Done++;
            Next();
        }

        static void Finish(string error)
        {
            var driver = s_Target;
            var preview = s_Preview;
            s_Target = null;
            s_Source = null;
            s_Preview = null;
            Unhook();
            s_Pending.Clear();
            preview?.Restore();
            if (driver == null) return;
            var scene = driver.gameObject.scene;

            // la dernière cuisson resterait chargée en double avec les variantes
            Lightmapping.lightingDataAsset = null;

            // les variantes vivent dans le prefab (instancié au runtime)
            var store = s_Root != null ? s_Root.GetComponent<PrefabLightmaps>() : null;
            if (s_Done > 0 && store != null && PrefabUtility.IsPartOfPrefabInstance(store))
            {
                var prefab = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(store);
                if (PrefabUtility.IsAddedComponentOverride(store)) PrefabUtility.ApplyAddedComponent(store, prefab, InteractionMode.AutomatedAction);
                else PrefabUtility.ApplyObjectOverride(store, prefab, InteractionMode.AutomatedAction);
                // posé par la capture quand la scène a des light probes : il doit vivre dans le prefab, comme elles
                if (store.TryGetComponent<BoardLightProbes>(out var probes) && PrefabUtility.IsAddedComponentOverride(probes))
                    PrefabUtility.ApplyAddedComponent(probes, prefab, InteractionMode.AutomatedAction);
                s_Log.Add("variantes reportées dans " + prefab);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            var saved = EditorSceneManager.SaveScene(scene);
            if (!saved) s_Log.Add("scène NON enregistrée");

            var head = error == null && saved
                ? $"OK lumière par variante : {s_Done}/{s_Total} cuite(s)"
                : $"ERREUR lumière par variante ({error ?? "enregistrement"}) : {s_Done}/{s_Total} cuite(s)";
            var msg = head + "\n" + string.Join("\n", s_Log);
            if (head.StartsWith("OK")) Debug.Log(msg, driver);
            else Debug.LogError(msg, driver);
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }
    }

    /// <summary>
    /// Inspecteur de <see cref="LightmapVariantDriver"/> : quand sa source sait montrer ses clés dans l'Editor (ex. les
    /// époques d'un <c>CarteBoard</c>), état de chaque clé, « Cuire » par clé et pour toutes, dans la scène ouverte.
    /// </summary>
    [CustomEditor(typeof(LightmapVariantDriver))]
    sealed class LightmapVariantDriverEditor : UnityEditor.Editor
    {
        public override bool RequiresConstantRepaint() => VariantSceneBake.Running;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var driver = (LightmapVariantDriver)target;
            var source = VariantSceneBake.SourceOf(driver);
            if (source == null || LightmapKeyEditorPreview.For(source) == null) return;   // rien à cuire d'ici

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Cuisson par variante (scène ouverte)", EditorStyles.boldLabel);

            if (VariantSceneBake.Running)
            {
                EditorGUILayout.HelpBox("Cuisson en cours : " + VariantSceneBake.Status, MessageType.Info);
                if (GUILayout.Button("Arrêter (garde les variantes déjà cuites)")) VariantSceneBake.Stop();
                return;
            }

            var store = driver.Lightmaps != null ? driver.Lightmaps : driver.GetComponentInParent<PrefabLightmaps>(true);
            var blocker = VariantSceneBake.Blocker(driver);
            var keys = VariantSceneBake.KeysOf(driver);

            foreach (var k in keys)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(k, GUILayout.Width(110));
                    EditorGUILayout.LabelField(StateOf(driver, store, k), EditorStyles.miniLabel);
                    using (new EditorGUI.DisabledScope(blocker != null))
                        if (GUILayout.Button("Cuire", GUILayout.Width(60)))
                            Report(VariantSceneBake.Start(driver, new[] { k }));
                }
            }
            using (new EditorGUI.DisabledScope(blocker != null))
                if (GUILayout.Button($"Cuire toutes ({keys.Count})"))
                    Report(VariantSceneBake.Start(driver, keys));

            if (blocker != null) EditorGUILayout.HelpBox(blocker, MessageType.None);
            else EditorGUILayout.HelpBox(
                "Cuit dans cette scène, avec son soleil et ses réglages d'éclairage. Lightmaps dans "
                + VariantSceneBake.FolderOf(driver) + ". À la fin, les variantes vont dans le prefab et la scène est enregistrée.",
                MessageType.None);
        }

        static string StateOf(LightmapVariantDriver driver, PrefabLightmaps store, string key)
        {
            if (store != null)
                foreach (var v in store.Variants)
                    if (v.Key == key) return "cuite " + (string.IsNullOrEmpty(v.BakedAt) ? "(date inconnue)" : "le " + v.BakedAt);
            var from = driver.Pick(key);
            return from != null ? "reprend « " + from + " »" : "non cuite";
        }

        static void Report(string result)
        {
            if (result.StartsWith("ERREUR")) Debug.LogError(result);
        }
    }
}
