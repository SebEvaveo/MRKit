using System;
using System.Collections.Generic;
using Evabox;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.EvaboxBridge
{
    /// <summary>
    /// Evabox in the Optimisation tab (above the journal): licence, material merge of the board, QA of the board's
    /// assets, and the Evabox windows that have no API (opened, pre-filled with the board where Evabox allows it).
    /// </summary>
    public sealed class EvaboxOptimisationSection : IXpToolSection
    {
        const int k_MaxRows = 60;

        public string Tab => XpToolSections.Optimisation;
        public string Title => "Evabox";
        public int Order => 100;

        ExperienceDefinition m_Xp;
        Action<string> m_Say;
        Label m_Status;
        Button m_Licence;
        Label m_MergeInfo;
        VisualElement m_Audit;
        Button m_ReadWrite;

        public void Build(VisualElement root, Action<string> say)
        {
            m_Say = say;
            var status = Row(root);
            m_Status = new Label { style = { flexGrow = 1, whiteSpace = WhiteSpace.Normal } };
            status.Add(m_Status);
            m_Licence = new Button(() => { EvaboxLicenseUI.Open(); }) { text = "Activer la licence" };
            status.Add(m_Licence);

            Subtitle(root, "Fusion de matériaux — un mesh, un matériau ; hiérarchie, transforms et UV de lightmap gardés");
            var merge = Row(root);
            var slice = new PopupField<int>(EvaboxTools.TextureSizes, Math.Max(0, EvaboxTools.TextureSizes.IndexOf(EvaboxTools.DefaultTextureSize)),
                s => $"textures ≤ {s} px", s => $"textures ≤ {s} px") { style = { width = 140 } };
            merge.Add(slice);
            merge.Add(new Button(() => WithXp(id => m_MergeInfo.text = EvaboxTools.MergePreview(id, slice.value))) { text = "Estimer" });
            var apply = new Button(() => WithXp(id => m_Say(EvaboxTools.Merge(id, slice.value)))) { text = "Fusionner les matériaux du plateau" };
            apply.AddToClassList("xp-primary");
            merge.Add(apply);
            m_MergeInfo = new Label { style = { whiteSpace = WhiteSpace.Normal, opacity = 0.8f } };
            root.Add(m_MergeInfo);

            Subtitle(root, "Contrôle des assets du plateau — validateur Evabox, preset Mobile");
            var qa = Row(root);
            qa.Add(new Button(() => WithXp(ShowAudit)) { text = "Contrôler" });
            m_ReadWrite = new Button(() => WithXp(id => { m_Say(EvaboxTools.FixReadWrite(id)); ShowAudit(id); })) { text = "Couper Read/Write" };
            m_ReadWrite.SetEnabled(false);
            qa.Add(m_ReadWrite);
            qa.Add(new Button(() => WithXp(id => m_Say(EvaboxTools.ExportAudit(id)))) { text = "Exporter CSV" });
            m_Audit = new VisualElement();
            root.Add(m_Audit);

            Subtitle(root, "Fenêtres Evabox — LOD et impostors créent de la géométrie dérivée : à décider au cas par cas");
            var windows = Row(root);
            windows.style.flexWrap = Wrap.Wrap;
            windows.Add(new Button(() => WithXp(id => m_Say(EvaboxTools.OpenLodBuilder(id)))) { text = "LOD du plateau" });
            windows.Add(new Button(() => WithXp(id => m_Say(EvaboxTools.OpenImpostors(id)))) { text = "Impostors du plateau" });
            foreach (var (label, menu) in EvaboxTools.Windows)
                windows.Add(new Button(() => m_Say(EvaboxTools.OpenWindow(menu))) { text = label });
        }

        public void Show(ExperienceDefinition xp)
        {
            if (xp != m_Xp)
            {
                m_MergeInfo.text = "";
                m_Audit.Clear();
                m_ReadWrite.SetEnabled(false);
            }
            m_Xp = xp;
            var licensed = EvaboxTools.Licensed();
            m_Status.text = EvaboxTools.Status();
            m_Status.EnableInClassList("xp-check-warn", !licensed);
            m_Licence.style.display = licensed ? DisplayStyle.None : DisplayStyle.Flex;
        }

        void WithXp(Action<string> action)
        {
            if (m_Xp == null)
            {
                m_Say("ERREUR sélectionner une XP.");
                return;
            }
            action(m_Xp.Id);
        }

        void ShowAudit(string id)
        {
            var rows = EvaboxTools.Audit(id, out var error);
            m_Audit.Clear();
            if (error != null)
            {
                m_Say(error);
                return;
            }
            var readWrite = EvaboxTools.ReadWriteCount(rows);
            m_ReadWrite.text = $"Couper Read/Write ({readWrite})";
            m_ReadWrite.SetEnabled(readWrite > 0);
            var critical = rows.FindAll(r => r.severity == EvaboxSeverity.Critical).Count;
            m_Say($"OK contrôle Evabox : {rows.Count} remarques dont {critical} critiques.");
            if (rows.Count == 0)
            {
                var ok = new Label("Rien à signaler.");
                ok.AddToClassList("xp-check-ok");
                m_Audit.Add(ok);
            }
            foreach (var r in rows.GetRange(0, Math.Min(rows.Count, k_MaxRows)))
            {
                var path = r.assetPath;
                var line = new Label($"{r.assetName} — {r.message}") { tooltip = path + " (clic : le montrer)", style = { whiteSpace = WhiteSpace.Normal } };
                line.AddToClassList(r.severity == EvaboxSeverity.Critical ? "xp-check-block" : "xp-check-warn");
                line.RegisterCallback<ClickEvent>(_ => EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path)));
                m_Audit.Add(line);
            }
            if (rows.Count > k_MaxRows)
                m_Audit.Add(new Label($"… {rows.Count - k_MaxRows} de plus : Exporter CSV."));
        }

        internal static VisualElement Row(VisualElement parent)
        {
            var row = new VisualElement();
            row.AddToClassList("xp-row");
            parent.Add(row);
            return row;
        }

        internal static void Subtitle(VisualElement parent, string text) =>
            parent.Add(new Label(text) { style = { marginTop = 8, opacity = 0.75f, whiteSpace = WhiteSpace.Normal } });
    }

    /// <summary>Evabox in the Lighting tab: light probes. The lightmap bake stays the Kit's (Evabox has none).</summary>
    public sealed class EvaboxLightingSection : IXpToolSection
    {
        public string Tab => XpToolSections.Lighting;
        public string Title => "Evabox";
        public int Order => 100;

        public void Build(VisualElement root, Action<string> say)
        {
            EvaboxOptimisationSection.Subtitle(root, "Evabox n'a pas de bake de lightmaps : celui du Kit (ci-dessus) reste la référence.");
            var row = EvaboxOptimisationSection.Row(root);
            row.Add(new Button(() => say(EvaboxTools.OpenWindow(EvaboxTools.LightProbesMenu))) { text = "Light probes (Evabox)" });
        }

        public void Show(ExperienceDefinition xp) { }
    }
}
