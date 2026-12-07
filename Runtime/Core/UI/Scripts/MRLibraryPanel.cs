using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Themed library panel (<c>MRLibraryPanel.uxml</c>, styled by <c>Theme.uss</c> only): a list of items on the left
    /// (title + one line), the selected item in detail on the right (picture, title, badge, text, facts, progress bar,
    /// actions), a status and an « Actualiser » button in the header. The owner fills it from data
    /// (<see cref="SetItems"/>, <see cref="SetDetail"/>) and listens to <see cref="Selected"/> and <see cref="RefreshClicked"/>;
    /// it never builds UI. Never follows the head: the owner places it (e.g. on the table).
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class MRLibraryPanel : MonoBehaviour
    {
        /// <summary>An entry of the list.</summary>
        public sealed class Item
        {
            public string Id;
            public string Title;
            public string Subtitle;
        }

        /// <summary>A button of the detail area.</summary>
        public sealed class Command
        {
            public string Label;
            public bool Primary;
            public bool Enabled = true;
            public System.Action OnClick;
        }

        /// <summary>Badge colour of the detail area.</summary>
        public enum BadgeKind { Ok, Warning, Muted }

        /// <summary>What the detail area shows for the selected item.</summary>
        public sealed class Detail
        {
            public string Title;
            public string Badge;
            public BadgeKind BadgeKind;
            public string Text;
            public Texture2D Picture;
            /// <summary>(label, value) pairs, three per row.</summary>
            public List<(string Label, string Value)> Facts = new();
            /// <summary>0..1 shows the bar, negative hides it.</summary>
            public float Progress = -1f;
            public List<Command> Actions = new();
        }

        [SerializeField] string m_Title = "Expériences";
        [SerializeField] string m_Subtitle = "";
        [SerializeField, TextArea(1, 3), Tooltip("Shown in the list when it has no item.")]
        string m_EmptyText = "Aucune expérience.";

        [Header("Taille (fixée au placement)")]
        [SerializeField, Min(400f), Tooltip("Largeur du panneau, en pixels d'interface. La hauteur en découle (Hauteur / largeur) ; le contenu ne la change jamais.")]
        float m_Width = 1500f;
        [SerializeField, Min(400f), Tooltip("Largeur minimale acceptée par Width.")]
        float m_MinWidth = 900f;
        [SerializeField, Min(400f), Tooltip("Largeur maximale acceptée par Width.")]
        float m_MaxWidth = 2400f;
        [SerializeField, Range(0.3f, 1.5f), Tooltip("Hauteur du panneau en part de sa largeur (bornée ci-dessous).")]
        float m_HeightRatio = 0.55f;
        [SerializeField, Min(200f), Tooltip("Hauteur minimale, en pixels d'interface.")]
        float m_MinHeight = 900f;
        [SerializeField, Min(200f), Tooltip("Hauteur maximale, en pixels d'interface.")]
        float m_MaxHeight = 1500f;
        [SerializeField, Min(400f), Tooltip("En dessous de cette largeur, la liste passe au-dessus du détail au lieu d'à côté.")]
        float m_NarrowBelow = 1000f;

        /// <summary>
        /// Largeur du panneau en pixels d'interface (bornée par min / max). La hauteur en découle
        /// (<see cref="m_HeightRatio"/>) : la taille n'est posée qu'ici, jamais par le contenu (état, téléchargement,
        /// sélection) ; la liste et le détail défilent. Sous <see cref="m_NarrowBelow"/>, la liste passe au-dessus du détail.
        /// </summary>
        public float Width
        {
            get => m_Width;
            set
            {
                m_Width = Mathf.Clamp(value, m_MinWidth, Mathf.Max(m_MinWidth, m_MaxWidth));
                ApplyWidth();
            }
        }

        /// <summary>Hauteur du panneau, en pixels d'interface (fixée avec <see cref="Width"/>).</summary>
        public float HeightPixels => m_Document != null ? m_Document.worldSpaceSize.y : m_MinHeight;

        /// <summary>Mètres par pixel d'interface à l'échelle actuelle (pour régler <see cref="Width"/> en mètres).</summary>
        public float MetresPerPixel
        {
            get
            {
                var ppu = m_Document != null && m_Document.panelSettings != null ? m_Document.panelSettings.referenceSpritePixelsPerUnit : 100f;
                return transform.lossyScale.x / Mathf.Max(1f, ppu);
            }
        }

        void ApplyWidth()
        {
            if (m_Document == null) return;
            // Taille fixe : posée ici seulement (MRPanelColliders du prefab ne grandit pas avec le contenu).
            var height = Mathf.Clamp(m_Width * m_HeightRatio, m_MinHeight, Mathf.Max(m_MinHeight, m_MaxHeight));
            m_Document.worldSpaceSize = new Vector2(m_Width, height);
            Root?.Q("panel")?.EnableInClassList("mr-library--narrow", m_Width < m_NarrowBelow);
            m_Dirty = true;
        }

        /// <summary>The user picked an item of the list (its <see cref="Item.Id"/>).</summary>
        public event System.Action<string> Selected;

        /// <summary>The header's « Actualiser » button.</summary>
        public event System.Action RefreshClicked;

        UIDocument m_Document;
        readonly List<Item> m_Items = new();
        string m_Selected;
        Detail m_Detail;
        string m_Status = "";
        bool m_Dirty = true;

        VisualElement Root => m_Document != null ? m_Document.rootVisualElement : null;

        /// <summary>Id of the selected item (null when the list is empty).</summary>
        public string SelectedId => m_Selected;

        void Awake() => m_Document = GetComponent<UIDocument>();

        void OnEnable()
        {
            m_Dirty = true;
            ApplyWidth();
            var refresh = Root?.Q<Button>("refresh");
            if (refresh != null) refresh.clicked += OnRefresh;
        }

        void OnDisable()
        {
            var refresh = Root?.Q<Button>("refresh");
            if (refresh != null) refresh.clicked -= OnRefresh;
        }

        void OnRefresh() => RefreshClicked?.Invoke();

        public void SetTitle(string title, string subtitle = null)
        {
            m_Title = title ?? "";
            if (subtitle != null) m_Subtitle = subtitle;
            m_Dirty = true;
        }

        public void SetStatus(string status)
        {
            m_Status = status ?? "";
            var label = Root?.Q<Label>("status");
            if (label != null) label.text = m_Status;
        }

        /// <summary>Replaces the list; keeps the selection when its id is still there, else selects the first item.</summary>
        public void SetItems(IEnumerable<Item> items)
        {
            m_Items.Clear();
            if (items != null) m_Items.AddRange(items);
            if (m_Items.Find(i => i.Id == m_Selected) == null)
            {
                m_Selected = m_Items.Count > 0 ? m_Items[0].Id : null;
                if (m_Selected != null) Selected?.Invoke(m_Selected);
            }
            m_Dirty = true;
        }

        /// <summary>Selects an item from code (raises <see cref="Selected"/>).</summary>
        public void Select(string id)
        {
            if (m_Items.Find(i => i.Id == id) == null) return;
            m_Selected = id;
            m_Dirty = true;
            Selected?.Invoke(id);
        }

        /// <summary>Content of the detail area (null: empty).</summary>
        public void SetDetail(Detail detail)
        {
            m_Detail = detail;
            m_Dirty = true;
        }

        /// <summary>Moves only the progress bar (no rebuild), 0..1, negative hides it.</summary>
        public void SetProgress(float progress)
        {
            if (m_Detail != null) m_Detail.Progress = progress;
            ApplyProgress(Root, progress);
        }

        void LateUpdate()
        {
            if (!m_Dirty) return;
            var root = Root;
            if (root == null || root.Q("list") == null) return;
            m_Dirty = false;
            Rebuild(root);
        }

        void Rebuild(VisualElement root)
        {
            root.Q("panel")?.EnableInClassList("mr-library--narrow", m_Width < m_NarrowBelow);
            root.Q<Label>("title").text = m_Title;
            var subtitle = root.Q<Label>("subtitle");
            subtitle.text = m_Subtitle;
            subtitle.style.display = string.IsNullOrEmpty(m_Subtitle) ? DisplayStyle.None : DisplayStyle.Flex;
            root.Q<Label>("status").text = m_Status;

            var list = root.Q("list");
            list.Clear();
            if (m_Items.Count == 0)
                list.Add(new Label(m_EmptyText) { pickingMode = PickingMode.Ignore }.WithClass("mr-library-empty"));
            foreach (var item in m_Items)
            {
                var id = item.Id;
                // Une touche 3D (MRKeyLayer) ne recopie que le texte du bouton : titre et état dedans, sur deux lignes.
                var text = string.IsNullOrEmpty(item.Subtitle) ? item.Title : $"{item.Title}\n{item.Subtitle}";
                var button = new Button(() => Select(id)) { text = text };
                button.AddToClassList("mr-library-item");
                if (id == m_Selected) button.AddToClassList("mr-library-item--selected");
                list.Add(button);
            }

            var detail = root.Q("detail");
            detail.style.visibility = m_Detail == null ? Visibility.Hidden : Visibility.Visible;
            if (m_Detail == null) return;

            var picture = root.Q("picture");
            picture.style.backgroundImage = m_Detail.Picture != null ? new StyleBackground(m_Detail.Picture) : new StyleBackground(StyleKeyword.None);
            picture.style.display = m_Detail.Picture != null ? DisplayStyle.Flex : DisplayStyle.None;
            root.Q<Label>("detail-title").text = m_Detail.Title ?? "";
            var badge = root.Q<Label>("detail-badge");
            badge.text = m_Detail.Badge ?? "";
            badge.style.display = string.IsNullOrEmpty(m_Detail.Badge) ? DisplayStyle.None : DisplayStyle.Flex;
            badge.EnableInClassList("mr-library-badge--warning", m_Detail.BadgeKind == BadgeKind.Warning);
            badge.EnableInClassList("mr-library-badge--muted", m_Detail.BadgeKind == BadgeKind.Muted);
            root.Q<Label>("detail-text").text = m_Detail.Text ?? "";

            var facts = root.Q("facts");
            facts.Clear();
            foreach (var (label, value) in m_Detail.Facts)
            {
                var fact = new VisualElement { pickingMode = PickingMode.Ignore };
                fact.AddToClassList("mr-library-fact");
                fact.Add(new Label(label) { pickingMode = PickingMode.Ignore }.WithClass("mr-library-fact-label"));
                fact.Add(new Label(value) { pickingMode = PickingMode.Ignore }.WithClass("mr-library-fact-value"));
                facts.Add(fact);
            }
            ApplyProgress(root, m_Detail.Progress);

            var actions = root.Q("actions");
            actions.Clear();
            foreach (var action in m_Detail.Actions)
            {
                var a = action;
                var button = new Button(() => { if (a.Enabled) a.OnClick?.Invoke(); }) { text = a.Label };
                button.AddToClassList("mr-button");
                if (a.Primary) button.AddToClassList("mr-button--primary");
                button.SetEnabled(a.Enabled);
                actions.Add(button);
            }
        }

        static void ApplyProgress(VisualElement root, float progress)
        {
            var bar = root?.Q("progress");
            if (bar == null) return;
            // La barre garde sa place, cachée ou non : rien ne bouge au début ni à la fin d'un téléchargement.
            bar.style.visibility = progress < 0f ? Visibility.Hidden : Visibility.Visible;
            root.Q("progress-fill").style.width = Length.Percent(Mathf.Clamp01(progress) * 100f);
        }
    }

    static class MRLibraryPanelExtensions
    {
        public static T WithClass<T>(this T element, string className) where T : VisualElement
        {
            element.AddToClassList(className);
            return element;
        }
    }
}
