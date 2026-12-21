using System.Collections.Generic;
using System.IO;
using System.Linq;
using Evaveo.MRKit.Core;
using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour.Editor
{
    /// <summary>
    /// Inspecteur de <see cref="AnimationPreview"/> : animation courante, tête de lecture 0-1, précédente / lecture /
    /// suivante, boucle, vitesse ; « Animations du build » remplit la liste avec celles du controller du personnage, « Toute la bibliothèque » y ajoute son dossier et le Kit ;
    /// « Même animation pour tous » aligne tous les aperçus de la scène sur l'animation et l'instant de celui-ci.
    /// </summary>
    [CustomEditor(typeof(AnimationPreview)), CanEditMultipleObjects]
    public sealed class AnimationPreviewEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var p = (AnimationPreview)target;
            var clip = p.Current;

            EditorGUILayout.LabelField(p.Label, EditorStyles.boldLabel);
            if (p.Clips.Count == 0)
            {
                EditorGUILayout.HelpBox("Aucune animation : cliquer sur « Animations du build ».", MessageType.Info);
            }
            else
            {
                var names = p.Clips.Select((c, i) => $"{i + 1}. {(c != null ? c.name.Replace('/', '∕') : "(vide)")}").ToArray();
                var pick = EditorGUILayout.Popup("Animation", p.Index, names);
                if (pick != p.Index) Each(x => x.Select(pick));

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("◀ Précédente")) Each(x => x.Previous());
                    if (GUILayout.Button(p.Playing ? "❚❚ Pause" : "▶ Lecture")) { var play = !p.Playing; Each(x => x.Playing = play); }
                    if (GUILayout.Button("Suivante ▶")) Each(x => x.Next());
                }

                var length = clip != null ? clip.length : 0f;
                var t = EditorGUILayout.Slider("Tête de lecture", p.NormalizedTime, 0f, 1f);
                if (!Mathf.Approximately(t, p.NormalizedTime)) Each(x => { x.Playing = false; x.NormalizedTime = t; });
                EditorGUILayout.LabelField(" ", $"{p.NormalizedTime * length:0.00} s / {length:0.00} s" +
                                                (clip != null ? (clip.isLooping ? "  (cyclique)" : "  (une fois)") : ""));

                var loop = EditorGUILayout.Toggle(new GUIContent("En boucle", "Rejoue l'animation courante ; sinon passe à la suivante à la fin."), p.Loop);
                if (loop != p.Loop) Each(x => x.Loop = loop);
                var speed = EditorGUILayout.Slider("Vitesse", p.Speed, 0f, 3f);
                if (!Mathf.Approximately(speed, p.Speed)) Each(x => x.Speed = speed);
            }

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Animations du build", "Celles du controller du personnage : ce qu'il joue dans l'XP.")))
                    Each(x => x.SetClips(AnimationPreviewLibrary.Collect(x, library: false)));
                if (GUILayout.Button(new GUIContent("Toute la bibliothèque", "Controller, dossier du personnage et bibliothèque du Kit.")))
                    Each(x => x.SetClips(AnimationPreviewLibrary.Collect(x, library: true)));
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(clip == null))
                    if (GUILayout.Button("Même animation pour tous")) SyncAll(p);
            }

            EditorGUILayout.Space();
            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Label"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Clips"), true);
            serializedObject.ApplyModifiedProperties();
        }

        void Each(System.Action<AnimationPreview> action)
        {
            foreach (var o in targets)
            {
                var x = (AnimationPreview)o;
                Undo.RecordObject(x, "Aperçu des animations");
                action(x);
                EditorUtility.SetDirty(x);
            }
            SceneView.RepaintAll();
        }

        static void SyncAll(AnimationPreview from)
        {
            var name = from.Current.name;
            var missing = new List<string>();
            foreach (var x in AnimationPreview.All)
            {
                if (x == from) continue;
                Undo.RecordObject(x, "Même animation pour tous");
                if (x.Select(name)) { x.Playing = from.Playing; x.Loop = from.Loop; x.Speed = from.Speed; x.NormalizedTime = from.NormalizedTime; }
                else missing.Add(x.Label);
                EditorUtility.SetDirty(x);
            }
            if (missing.Count > 0) Debug.Log($"[Aperçu des animations] « {name} » absente chez : {string.Join(", ", missing)}");
            SceneView.RepaintAll();
        }
    }

    /// <summary>
    /// Animations proposées à un personnage : celles de son controller en tête, puis celles de son dossier (et
    /// sous-dossiers) et de la bibliothèque du Kit.
    /// </summary>
    public static class AnimationPreviewLibrary
    {
        /// <summary>Bibliothèque d'animations humanoïdes du Kit.</summary>
        public const string KitFolder = MRKitPaths.Root + "/Runtime/Modules/Behaviour/Characters/Animations";

        public static List<AnimationClip> Collect(AnimationPreview preview, bool library)
        {
            var folders = new List<string>();
            var own = OwnFolder(preview.gameObject);
            if (own != null) folders.Add(own);
            if (AssetDatabase.IsValidFolder(KitFolder)) folders.Add(KitFolder);
            var human = preview.TryGetComponent<Animator>(out var a) && a.isHuman;
            var clips = new List<AnimationClip>();
            // un aperçu en Play porte un controller de substitution : on lit celui d'origine
            // d'abord celles que le personnage joue vraiment (son controller), puis toute la bibliothèque
            var controller = a != null ? a.runtimeAnimatorController : null;
            if (controller is AnimatorOverrideController ov && ov.name == "AnimationPreview") controller = ov.runtimeAnimatorController;
            if (controller != null)
                foreach (var c in controller.animationClips)
                    if (c != null && !clips.Contains(c)) clips.Add(c);
            if (!library) return clips;
            foreach (var guid in AssetDatabase.FindAssets("t:AnimationClip", folders.ToArray()))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
                    if (o is AnimationClip c && !c.name.StartsWith("__preview__") && (!human || c.humanMotion) && !clips.Contains(c))
                        clips.Add(c);
            }
            return clips;
        }

        /// <summary>Dossier du prefab d'origine du personnage (celui du guide pour un figurant, variante comprise).</summary>
        static string OwnFolder(GameObject go)
        {
            var src = PrefabUtility.GetCorrespondingObjectFromOriginalSource(go);
            var path = src != null ? AssetDatabase.GetAssetPath(src) : null;
            return string.IsNullOrEmpty(path) || path.StartsWith(MRKitPaths.Root) ? null : Path.GetDirectoryName(path)?.Replace('\\', '/');
        }
    }

    /// <summary>Fait avancer les aperçus hors Play (l'Editor n'appelle pas Update à chaque image).</summary>
    [InitializeOnLoad]
    static class AnimationPreviewTicker
    {
        static double s_Last;

        static AnimationPreviewTicker() => EditorApplication.update += Tick;

        static void Tick()
        {
            var now = EditorApplication.timeSinceStartup;
            var dt = (float)(now - s_Last);
            s_Last = now;
            if (Application.isPlaying || AnimationPreview.All.Count == 0) return;
            dt = Mathf.Min(dt, 0.1f);
            var any = false;
            foreach (var p in AnimationPreview.All.ToArray())
            {
                if (p == null) continue;
                p.Tick(p.Playing ? dt : 0f);
                any |= p.Playing;
            }
            if (any) SceneView.RepaintAll();
        }
    }
}
