using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour.Editor
{
    /// <summary>
    /// Numbered step list with a "+ Ajouter une étape" menu listing every BehaviourStep type,
    /// plus up / down / remove per step. The numbers are what Loop / IfHas / OnFail point to.
    /// </summary>
    [CustomEditor(typeof(BehaviourProfile))]
    public sealed class BehaviourProfileEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Assignable"));

            var steps = serializedObject.FindProperty("m_Steps");
            var interrupts = serializedObject.FindProperty("m_Interrupts");

            DrawList(steps, interrupts, isInterrupts: false);
            if (GUILayout.Button("+ Ajouter une étape"))
                ShowAddMenu("m_Steps");

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Interruptions", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Testées à chaque tick. La première qui se déclenche (ex. Flee quand une main approche) prend la main, puis l'étape interrompue recommence.", MessageType.None);
            DrawList(interrupts, interrupts, isInterrupts: true);
            if (GUILayout.Button("+ Ajouter une interruption"))
                ShowAddMenu("m_Interrupts");

            serializedObject.ApplyModifiedProperties();
        }

        void DrawList(SerializedProperty list, SerializedProperty interrupts, bool isInterrupts)
        {
            for (var i = 0; i < list.arraySize; i++)
            {
                var step = list.GetArrayElementAtIndex(i);
                var title = step.managedReferenceValue is BehaviourStep s ? $"{i}. {s.Describe()}" : $"{i}. (vide)";

                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        step.isExpanded = EditorGUILayout.Foldout(step.isExpanded, title, true);
                        using (new EditorGUI.DisabledScope(i == 0))
                            if (GUILayout.Button("▲", GUILayout.Width(24))) { Move(list, interrupts, isInterrupts, i, i - 1); Repaint(); break; }
                        using (new EditorGUI.DisabledScope(i == list.arraySize - 1))
                            if (GUILayout.Button("▼", GUILayout.Width(24))) { Move(list, interrupts, isInterrupts, i, i + 1); Repaint(); break; }
                        if (GUILayout.Button("✕", GUILayout.Width(24))) { Remove(list, interrupts, isInterrupts, i); Repaint(); break; }
                    }
                    if (step.isExpanded)
                        EditorGUILayout.PropertyField(step, GUIContent.none, true);
                }
            }
        }

        // Links always point to main steps: reordering an interrupt renumbers nothing.
        static void Move(SerializedProperty list, SerializedProperty interrupts, bool isInterrupts, int a, int b)
        {
            if (isInterrupts)
                list.MoveArrayElement(a, b);
            else
                Swap(list, a, b, interrupts);
        }

        static void Remove(SerializedProperty list, SerializedProperty interrupts, bool isInterrupts, int index)
        {
            if (isInterrupts)
                list.DeleteArrayElementAtIndex(index);
            else
                Delete(list, index, interrupts);
        }

        // Links hold step numbers: renumber them BEFORE the list changes, or every Loop / IfHas /
        // OnFail silently points to the wrong step. Public so it can be exercised from tooling.
        // `interrupts` (optional) is walked too, since interrupt steps can hold links to main steps.
        public static void Swap(SerializedProperty steps, int a, int b, SerializedProperty interrupts = null)
        {
            Func<int, int> map = k => k == a ? b : k == b ? a : k;
            RemapLinks(steps, map);
            if (interrupts != null)
                RemapLinks(interrupts, map);
            steps.MoveArrayElement(a, b);
        }

        public static void Delete(SerializedProperty steps, int removed, SerializedProperty interrupts = null)
        {
            Func<int, int> map = k => k == removed ? -1 : k > removed ? k - 1 : k;
            RemapLinks(steps, map);
            if (interrupts != null)
                RemapLinks(interrupts, map);
            steps.DeleteArrayElementAtIndex(removed);
        }

        // Walks every property of every step (all depths, incl. RandomBranch.Branches[].Step).
        public static void RemapLinks(SerializedProperty steps, Func<int, int> map)
        {
            for (var i = 0; i < steps.arraySize; i++)
            {
                var it = steps.GetArrayElementAtIndex(i).Copy();
                var end = it.GetEndProperty();
                while (it.Next(true) && !SerializedProperty.EqualContents(it, end))
                {
                    if (it.type != nameof(StepLink))
                        continue;
                    var index = it.FindPropertyRelative(nameof(StepLink.Index));
                    if (index.intValue >= 0)
                        index.intValue = map(index.intValue);
                }
            }
        }

        void ShowAddMenu(string listName)
        {
            var menu = new GenericMenu();
            var types = TypeCache.GetTypesDerivedFrom<BehaviourStep>()
                .Where(t => !t.IsAbstract && t.GetConstructor(Type.EmptyTypes) != null)
                .OrderBy(t => t.Name);
            foreach (var type in types)
            {
                menu.AddItem(new GUIContent(BehaviourStep.StepName(type)), false, () =>
                {
                    // The menu outlives the inspector: guard against a closed / retargeted editor.
                    if (this == null || serializedObject == null || serializedObject.targetObject == null)
                        return;
                    serializedObject.Update();
                    var steps = serializedObject.FindProperty(listName);
                    steps.arraySize++;
                    var added = steps.GetArrayElementAtIndex(steps.arraySize - 1);
                    added.managedReferenceValue = Activator.CreateInstance(type);
                    added.isExpanded = true;
                    serializedObject.ApplyModifiedProperties();
                    Repaint();
                });
            }
            menu.ShowAsContext();
        }
    }
}
