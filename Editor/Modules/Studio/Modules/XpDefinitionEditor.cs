using System.IO;
using Evaveo.MRKit.Core;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// The sheet by modules: its own fields, then one foldout per enabled module with its settings and a link to its
    /// documentation, a greyed line per disabled module (« Réactiver »), and the start-up exit rules. Adding / removing
    /// modules comes later (plan 4). Also drawn in the XP manager's sheet tab (<c>InspectorElement</c>).
    /// </summary>
    [CustomEditor(typeof(ExperienceDefinition))]
    public sealed class XpDefinitionEditor : UnityEditor.Editor
    {
        VisualElement m_Root;

        public override VisualElement CreateInspectorGUI()
        {
            m_Root = new VisualElement();
            Rebuild();
            Undo.undoRedoPerformed -= OnUndo;
            Undo.undoRedoPerformed += OnUndo;
            return m_Root;
        }

        void OnDisable() => Undo.undoRedoPerformed -= OnUndo;

        // A module re-enabled then Ctrl+Z: its section moves back to the greyed lines.
        void OnUndo()
        {
            if (m_Root != null && target != null)
                Rebuild();
        }

        void Rebuild()
        {
            m_Root.Clear();
            serializedObject.Update();
            var def = (ExperienceDefinition)target;

            foreach (var name in ModuleInspectorModel.CoreFields)
            {
                var property = serializedObject.FindProperty(name);
                if (property != null)
                    m_Root.Add(new PropertyField(property));
            }

            m_Root.Add(new Label("Modules") { style = { unityFontStyleAndWeight = FontStyle.Bold, marginTop = 8 } });
            var modules = serializedObject.FindProperty("m_Modules");
            foreach (var section in ModuleInspectorModel.Sections(def))
            {
                var element = modules.GetArrayElementAtIndex(section.Index);
                m_Root.Add(section.ShowSettings ? Settings(section, element) : DisabledLine(section, element));
            }

            m_Root.Add(new PropertyField(serializedObject.FindProperty("m_ExitRules")) { style = { marginTop = 8 } });
            m_Root.Bind(serializedObject);
        }

        VisualElement Settings(ModuleSection section, SerializedProperty element)
        {
            var foldout = new Foldout { text = section.Title, value = true };
            var end = element.GetEndProperty();
            var child = element.Copy();
            if (child.NextVisible(true))
            {
                do
                {
                    if (SerializedProperty.EqualContents(child, end))
                        break;
                    if (child.name == "m_ConfigVersion" || child.name == "m_Enabled")
                        continue;
                    foldout.Add(new PropertyField(child.Copy()));
                } while (child.NextVisible(false));
            }
            var doc = ModuleCatalog.Find(section.ModuleId)?.DocPath;
            if (!string.IsNullOrEmpty(doc))
            {
                var link = new Button(() => EditorUtility.OpenWithDefaultApp(Path.GetFullPath(doc))) { text = "Documentation" };
                link.style.alignSelf = Align.FlexStart;
                foldout.Add(link);
            }
            return foldout;
        }

        VisualElement DisabledLine(ModuleSection section, SerializedProperty element)
        {
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, opacity = 0.6f } };
            row.Add(new Label(section.Title) { style = { flexGrow = 1 } });
            var path = element.propertyPath;
            row.Add(new Button(() =>
            {
                serializedObject.Update();
                var enabled = serializedObject.FindProperty(path + ".m_Enabled");
                if (enabled == null)
                    return;
                enabled.boolValue = true;
                serializedObject.ApplyModifiedProperties();   // With undo (Ctrl+Z gives the line back).
                Rebuild();
            }) { text = "Réactiver" });
            return row;
        }
    }
}
