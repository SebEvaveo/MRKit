using System;
using System.Linq;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Editor
{
    /// <summary>Catalogue d'ajout de l'onglet Modules : recherche, catégories, une carte par module ajoutable.</summary>
    internal sealed class ModuleCatalogPopup : PopupWindowContent
    {
        readonly ExperienceDefinition m_Xp;
        readonly Action<string, string> m_Added;   // (message, id du module)
        ModuleCategory? m_Category;
        string m_Query = "";
        VisualElement m_List, m_Chips;

        public ModuleCatalogPopup(ExperienceDefinition xp, Action<string, string> added)
        {
            m_Xp = xp;
            m_Added = added;
        }

        public override Vector2 GetWindowSize() => new(380, 440);

        public override void OnGUI(Rect rect) { }

        public override void OnOpen() => editorWindow.rootVisualElement.Add(Build());

        VisualElement Build()
        {
            var root = new VisualElement();
            root.AddToClassList("cat-popup");
            var style = AssetDatabase.LoadAssetAtPath<StyleSheet>(ModulesTab.StylePath);
            if (style != null) root.styleSheets.Add(style);
            var search = new TextField { tooltip = "Nom, description ou mot-clé (accents ignorés)." };
            search.RegisterValueChangedCallback(e => { m_Query = e.newValue; Fill(); });
            root.Add(search);
            m_Chips = new VisualElement();
            m_Chips.AddToClassList("cat-chips");
            root.Add(m_Chips);
            var scroll = new ScrollView { style = { flexGrow = 1 } };
            m_List = scroll.contentContainer;
            root.Add(scroll);
            Fill();
            search.schedule.Execute(() => search.Focus());
            return root;
        }

        void Fill()
        {
            m_Chips.Clear();
            Chip("Tout", null);
            foreach (ModuleCategory c in Enum.GetValues(typeof(ModuleCategory))) Chip(ModulesTab.CategoryLabel(c), c);
            m_List.Clear();
            var visible = CatalogFilter.Visible(XpModules.Descriptors(), m_Xp, m_Query, m_Category);
            if (visible.Count == 0) m_List.Add(new Label("Aucun module à ajouter.") { style = { marginTop = 8 } });
            foreach (var d in visible)
            {
                var card = new VisualElement();
                card.AddToClassList("cat-card");
                var row = new VisualElement();
                row.AddToClassList("mod-row");
                if (d.Icon != null)
                {
                    var icon = new Image { image = d.Icon };
                    icon.AddToClassList("mod-icon");
                    row.Add(icon);
                }
                var name = new Label(string.IsNullOrEmpty(d.DisplayName) ? d.Id : d.DisplayName);
                name.AddToClassList("mod-name");
                row.Add(name);
                var id = d.Id;
                row.Add(new Button(() =>
                {
                    var message = XpModules.Add(m_Xp, id);
                    editorWindow.Close();
                    m_Added?.Invoke(message, id);
                }) { text = "Ajouter" });
                card.Add(row);
                foreach (var text in new[]
                         {
                             (d.Description ?? "").Split('\n').FirstOrDefault(), CatalogFilter.WillAlsoAdd(d, m_Xp),
                             CatalogFilter.WillInstall(d),
                         }.Where(t => !string.IsNullOrEmpty(t)))
                {
                    var sub = new Label(text);
                    sub.AddToClassList("mod-sub");
                    sub.style.marginLeft = 0;
                    card.Add(sub);
                }
                m_List.Add(card);
            }
        }

        void Chip(string label, ModuleCategory? category)
        {
            var chip = new Button(() => { m_Category = category; Fill(); }) { text = label };
            chip.AddToClassList("cat-chip");
            chip.EnableInClassList("cat-chip--on", m_Category == category);
            m_Chips.Add(chip);
        }
    }
}
