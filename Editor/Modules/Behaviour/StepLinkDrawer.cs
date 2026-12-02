using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour.Editor
{
    /// <summary>Shows a StepLink as a popup of the profile's steps ("3. Aller à Zone 'marche'").</summary>
    [CustomPropertyDrawer(typeof(StepLink))]
    public sealed class StepLinkDrawer : PropertyDrawer
    {
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var index = property.FindPropertyRelative(nameof(StepLink.Index));
            if (property.serializedObject.targetObject is not BehaviourProfile)
            {
                EditorGUI.PropertyField(position, index, label);
                return;
            }

            // Read from the SerializedProperty, not profile.Steps: the latter is stale until
            // ApplyModifiedProperties (e.g. right after an add / swap in the same GUI pass).
            var steps = property.serializedObject.FindProperty("m_Steps");
            var count = steps.arraySize;
            var invalid = index.intValue >= count;   // Dangling link: shown, never silently clamped.
            var names = new GUIContent[count + 1 + (invalid ? 1 : 0)];
            names[0] = new GUIContent("— (aucune)");
            for (var i = 0; i < count; i++)
            {
                var step = steps.GetArrayElementAtIndex(i).managedReferenceValue as BehaviourStep;
                // '/' would create a submenu in a Popup: replace with a look-alike (U+2215).
                var text = step != null ? step.Describe().Replace('/', '\u2215') : "(vide)";
                names[i + 1] = new GUIContent($"{i}. {text}");
            }
            if (invalid)
                names[count + 1] = new GUIContent($"! {index.intValue} (invalide)");

            var current = invalid ? count + 1 : Mathf.Clamp(index.intValue + 1, 0, count);
            var previousColor = GUI.color;
            if (invalid)
                GUI.color = new Color(1f, 0.4f, 0.4f);
            using var scope = new EditorGUI.PropertyScope(position, label, property);
            var picked = EditorGUI.Popup(position, label, current, names);
            GUI.color = previousColor;
            if (picked != current)
                index.intValue = picked - 1;   // A real entry replaces the invalid one.
        }
    }
}
