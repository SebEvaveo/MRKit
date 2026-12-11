using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.Content.Import
{
    /// <summary>Fenêtre <c>MRKit/Importer un paquet XP…</c> : choisir un paquet, voir ce qui changera, importer.</summary>
    public sealed class XpPackageWindow : EditorWindow
    {
        string m_Path;
        string m_ProjectId;   // paquet téléchargé du storyboard : l'import lui est renvoyé
        bool m_Adopt;
        XpPackagePlan m_Plan;
        string m_Report;
        Vector2 m_Scroll;

        [MenuItem("MRKit/Importer un paquet XP…", priority = 30)]
        static void Open() => GetWindow<XpPackageWindow>("Import XP").minSize = new Vector2(460, 360);

        void OnGUI()
        {
            EditorGUILayout.HelpBox("Paquet « .mrkit.zip » exporté par le Storyboard Plateau 3D (Export › Paquet MRKIT). " +
                                    "Rien n'est écrit avant « Importer ».", MessageType.None);
            var downloaded = StoryboardLink.DrawGUI(out var project);
            if (downloaded != null) { m_Path = downloaded; m_ProjectId = project; Replan(); }
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.TextField(m_Path ?? "(aucun paquet)");
                if (GUILayout.Button("Choisir…", GUILayout.Width(80)))
                {
                    var p = EditorUtility.OpenFilePanel("Paquet XP", "", "zip");
                    if (!string.IsNullOrEmpty(p)) { m_Path = p; m_ProjectId = null; Replan(); }
                }
            }
            var evt = Event.current;
            var drop = GUILayoutUtility.GetRect(0, 36, GUILayout.ExpandWidth(true));
            GUI.Box(drop, "ou glisser le paquet ici");
            if ((evt.type == EventType.DragUpdated || evt.type == EventType.DragPerform) && drop.Contains(evt.mousePosition))
            {
                var zip = DragAndDrop.paths.FirstOrDefault(p => p.EndsWith(".zip"));
                DragAndDrop.visualMode = zip != null ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
                if (evt.type == EventType.DragPerform && zip != null) { DragAndDrop.AcceptDrag(); m_Path = zip; m_ProjectId = null; Replan(); }
                evt.Use();
            }
            var adopt = EditorGUILayout.ToggleLeft("Reprendre l'XP existante (même id, jamais importée)", m_Adopt);
            if (adopt != m_Adopt) { m_Adopt = adopt; Replan(); }

            m_Scroll = EditorGUILayout.BeginScrollView(m_Scroll);
            if (m_Plan != null) DrawPlan();
            if (m_Report != null) EditorGUILayout.HelpBox(m_Report, m_Report.Contains("ATTENTION") || m_Report.StartsWith("ERREUR") ? MessageType.Warning : MessageType.Info);
            EditorGUILayout.EndScrollView();

            using (new EditorGUI.DisabledScope(m_Plan == null || !m_Plan.CanApply))
                if (GUILayout.Button("Importer", GUILayout.Height(28)))
                {
                    try
                    {
                        var ctx = XpPackageImporter.Apply(m_Plan);
                        m_Report = XpPackageImporter.Report(m_Plan, ctx);
                        if (m_ProjectId != null) StoryboardLink.Report(m_ProjectId, "import", true, StoryboardLink.Summary(m_Report), packageHash: m_Plan.PackageHash);
                    }
                    catch (System.Exception e) { m_Report = "ERREUR " + e.Message; }
                    m_Plan = null;
                }
        }

        void Replan()
        {
            m_Report = null;
            m_Plan = File.Exists(m_Path) ? XpPackagePlan.Make(m_Path, m_Adopt) : null;
        }

        void DrawPlan()
        {
            var p = m_Plan;
            if (!p.CanApply) { EditorGUILayout.HelpBox(p.Conflict, MessageType.Error); return; }
            EditorGUILayout.LabelField($"{p.Title} ({p.Code} {p.Version})", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(p.IsNew ? $"Nouvelle XP « {p.XpId} » → {p.XpFolder}" : $"Mise à jour de « {p.XpId} » ({p.PreviousVersion} → {p.Version})");
            EditorGUILayout.LabelField($"Langues : {string.Join(", ", p.Languages)}");
            if (p.SamePackage) EditorGUILayout.HelpBox("Paquet identique au dernier import.", MessageType.Info);
            EditorGUILayout.LabelField($"{p.Count(XpFileAction.Add)} ajout(s), {p.Count(XpFileAction.Update)} mise(s) à jour, " +
                                       $"{p.Count(XpFileAction.Remove)} retrait(s), {p.Count(XpFileAction.Same)} inchangé(s)");
            if (p.LocalEdits > 0) EditorGUILayout.HelpBox($"{p.LocalEdits} fichier(s) retouché(s) dans Unity seront sauvegardés avant d'être remplacés.", MessageType.Warning);
            foreach (var f in p.Files.Where(f => f.Action != XpFileAction.Same))
                EditorGUILayout.LabelField($"  {f.Action}{(f.LocalEdit ? " (retouché)" : "")}  {f.Path}");
            foreach (var e in p.Errors) EditorGUILayout.HelpBox("Storyboard : " + e, MessageType.Warning);
            foreach (var w in p.Warnings) EditorGUILayout.LabelField("• " + w, EditorStyles.wordWrappedMiniLabel);
            foreach (var n in p.Notes) EditorGUILayout.LabelField("• " + n, EditorStyles.wordWrappedMiniLabel);
            foreach (var c in p.ContentProblems) EditorGUILayout.HelpBox("Contenu : " + c, MessageType.Warning);
        }
    }
}
