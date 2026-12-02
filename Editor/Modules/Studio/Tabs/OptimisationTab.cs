using System;
using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Optimisation tab: « Analyser » the board (on click only), each finding coloured against the XP's budgets, an
    /// « Appliquer » where the kit can fix it, and the journal of what was applied, each with its « Revenir ».
    /// </summary>
    public sealed class OptimisationTab : IXpTab, IXpSectionHost
    {
        public string Tab => XpToolSections.Optimisation;

        /// <summary>Between the report and the journal: modules' sections (Evabox…) go here.</summary>
        public VisualElement SectionHost { get; private set; }

        static readonly List<int> k_Sizes = new() { 256, 512, 1024 };

        VisualElement m_Report;
        VisualElement m_Journal;
        Label m_Header;
        Action<string> m_Say;
        ExperienceDefinition m_Xp;

        public void Build(VisualElement root, Action<string> say)
        {
            m_Say = say;
            var row = new VisualElement();
            row.AddToClassList("xp-row");
            var analyse = new Button(Analyse) { text = "Analyser le plateau" };
            analyse.AddToClassList("xp-primary");
            row.Add(analyse);
            m_Header = new Label("Analyse au clic : elle parcourt tout le plateau (quelques secondes).") { style = { marginLeft = 8, opacity = 0.7f } };
            row.Add(m_Header);
            root.Add(row);
            m_Report = new VisualElement();
            root.Add(m_Report);
            SectionHost = new VisualElement();
            root.Add(SectionHost);
            var title = new Label("Journal des actions (Revenir = remettre la valeur d'avant)");
            title.AddToClassList("xp-title");
            title.style.marginTop = 10;
            root.Add(title);
            m_Journal = new VisualElement();
            root.Add(m_Journal);
        }

        public void Show(ExperienceDefinition xp)
        {
            if (xp != m_Xp)
                m_Report?.Clear();
            m_Xp = xp;
            ShowJournal();
        }

        void Analyse()
        {
            if (m_Xp == null)
            {
                m_Say("ERREUR sélectionner une XP.");
                return;
            }
            var busy = XpEditorExtensions.BusyReason();
            if (busy != null)
            {
                m_Say(busy);
                return;
            }
            var report = BoardAnalyzer.Analyze(m_Xp.Id);
            m_Report.Clear();
            m_Header.text = $"Analyse de {report.Xp} — {report.Date}";
            foreach (var section in report.Sections)
            {
                var title = new Label(section.Title);
                title.AddToClassList("xp-title");
                title.style.marginTop = 8;
                m_Report.Add(title);
                foreach (var f in section.Rows)
                    m_Report.Add(Row(f));
            }
            m_Say($"OK analyse de {report.Xp} terminée.");
        }

        VisualElement Row(Finding f)
        {
            var row = new VisualElement();
            row.AddToClassList("xp-row");
            var text = new Label(f.Text) { style = { flexGrow = 1, flexShrink = 1, whiteSpace = WhiteSpace.Normal } };
            if (f.Level != null)
                text.AddToClassList(f.Level switch { BudgetLevel.Red => "xp-check-block", BudgetLevel.Orange => "xp-check-warn", _ => "xp-check-ok" });
            row.Add(text);
            if (f.Action == null)
                return row;
            PopupField<int> size = null;
            if (f.Action == OptimiseActions.CapTexturesAction)
            {
                size = new PopupField<int>(k_Sizes, 1, s => $"{s} px", s => $"{s} px") { style = { width = 80 } };
                row.Add(size);
            }
            var label = f.ActionLabel + (f.Shared ? " (Kit — toutes les XP)" : "");
            row.Add(new Button(() =>
            {
                m_Say(OptimiseActions.Apply(m_Xp.Id, f.Action, f.Arg, f.Arg2, size?.value ?? 0));
                ShowJournal();
            }) { text = label });
            return row;
        }

        void ShowJournal()
        {
            if (m_Journal == null)
                return;
            m_Journal.Clear();
            var entries = OptimisationJournal.Load().Entries.Where(e => !e.Reverted && (m_Xp == null || e.Xp == m_Xp.Id)).Reverse().ToList();
            if (entries.Count == 0)
            {
                m_Journal.Add(new Label("Aucune action en cours pour cette XP."));
                return;
            }
            foreach (var e in entries.Take(30))
            {
                var row = new VisualElement();
                row.AddToClassList("xp-row");
                row.Add(new Label($"{e.Date}  {e.Action}  {Short(e.Target)}") { style = { flexGrow = 1, whiteSpace = WhiteSpace.Normal } });
                row.Add(new Button(() =>
                {
                    m_Say(OptimiseActions.Revert(e.Id));
                    ShowJournal();
                }) { text = "Revenir" });
                m_Journal.Add(row);
            }
        }

        static string Short(string target)
        {
            var i = target.IndexOf(':');
            return i > 0 && target.Length > i + 1 ? target.Substring(i + 1) : target;
        }
    }
}
