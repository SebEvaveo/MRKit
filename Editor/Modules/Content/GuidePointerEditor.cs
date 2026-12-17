using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Inspecteur de <see cref="GuidePointer"/> : réglages, puis un banc d'essai en Play — désigner une cible de la scène
    /// (par défaut l'objet « Cible_Pointage ») ou baisser le bras, pour ce guide ou tous ceux de la scène.
    /// </summary>
    [CustomEditor(typeof(GuidePointer)), CanEditMultipleObjects]
    public sealed class GuidePointerEditor : UnityEditor.Editor
    {
        const string DefaultTarget = "Cible_Pointage";
        static Transform s_Target;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Essai du geste", EditorStyles.boldLabel);
            if (s_Target == null && GameObject.Find(DefaultTarget) is { } found) s_Target = found.transform;
            s_Target = (Transform)EditorGUILayout.ObjectField("Cible", s_Target, typeof(Transform), true);
            if (!Application.isPlaying)
            {
                EditorGUILayout.HelpBox("Le geste (IK) ne tourne qu'en Play.", MessageType.Info);
                return;
            }
            var p = (GuidePointer)target;
            EditorGUILayout.LabelField("Désigne", p.Target != null ? p.Target.name : "rien");
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(s_Target == null))
                    if (GUILayout.Button("Désigner la cible")) foreach (var o in targets) ((GuidePointer)o).Aim(s_Target);
                if (GUILayout.Button("Baisser le bras")) foreach (var o in targets) ((GuidePointer)o).Aim(null);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(s_Target == null))
                    if (GUILayout.Button("Tous : désigner")) foreach (var g in FindObjectsByType<GuidePointer>(FindObjectsSortMode.None)) g.Aim(s_Target);
                if (GUILayout.Button("Tous : baisser")) foreach (var g in FindObjectsByType<GuidePointer>(FindObjectsSortMode.None)) g.Aim(null);
            }
        }
    }
}
