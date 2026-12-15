using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Barre d'onglets (Kit, 2026-11-10) : une rangée d'onglets icône + libellé, un seul actif, dans le layout
    /// <c>MRTabBar.uxml</c> (conteneur <c>tabs</c>). Les onglets sont des données (Inspector ou <see cref="SetTabs"/>) ;
    /// l'XP écoute <see cref="TabSelected"/> et ne construit aucune UI. Visible en Editor (construite hors Play aussi)
    /// pour que l'artiste voie le rendu. Style : classes <c>mr-tabbar</c>, <c>mr-tab</c>, <c>mr-tab--active</c>,
    /// <c>mr-tab--first</c>, <c>mr-tab-icon</c>, <c>mr-tab-label</c> (Theme.uss, surchargées par le thème de l'XP).
    /// <para>
    /// <b>Repliable</b> (2026-11-26, façon menu « hamburger ») : avec <see cref="m_Collapsible"/>, la barre n'affiche
    /// qu'un bouton (<c>mr-tab--toggle</c>, icône et libellé de <see cref="m_ToggleIcon"/> / <see cref="m_ToggleLabel"/>) ;
    /// un appui la déplie, un second la replie, et elle se replie seule après <see cref="m_AutoCollapse"/> secondes sans
    /// appui. Repliée, le panneau porte <c>mr-tabbar--collapsed</c> et ne prend que la largeur du bouton.
    /// </para>
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(UIDocument))]
    public sealed class MRTabBar : MonoBehaviour
    {
        [Serializable]
        public struct Tab
        {
            public string Label;
            public Texture2D Icon;
            [Tooltip("Classe USS en plus sur ce bouton (vide = aucune) : l'XP règle sa largeur, sa couleur…")]
            public string Class;
        }

        [SerializeField] Tab[] m_Tabs = Array.Empty<Tab>();
        [Tooltip("Onglet actif au départ (−1 = aucun).")]
        [SerializeField] int m_Active;
        [Tooltip("Toucher l'onglet actif le désactive (aucun onglet actif).")]
        [SerializeField] bool m_AllowNone;

        [Header("Repli")]
        [Tooltip("La barre se replie sur un seul bouton ; un appui la déplie.")]
        [SerializeField] bool m_Collapsible;
        [SerializeField] Texture2D m_ToggleIcon;
        [SerializeField] string m_ToggleLabel = "Menu";
        [Tooltip("Repli automatique après ce délai sans appui (s). 0 = jamais.")]
        [SerializeField, Min(0f)] float m_AutoCollapse = 6f;

        /// <summary>Levé avec l'index de l'onglet choisi (−1 = plus aucun, si <see cref="m_AllowNone"/>).</summary>
        public event Action<int> TabSelected;

        public int Active => m_Active;
        public int Count => m_Tabs.Length;

        /// <summary>Barre dépliée (toujours vrai si elle n'est pas repliable).</summary>
        public bool Expanded => !m_Collapsible || m_Expanded;

        /// <summary>Levé quand la barre se déplie (true) ou se replie (false).</summary>
        public event Action<bool> ExpandedChanged;

        /// <summary>
        /// Alias de <see cref="m_Collapsible"/> pour le code écrit sur l'autre version de la barre repliable
        /// (Dev/BuildYouPlate, <c>Foldable</c> : ExperisContent). Les deux versions sont à unifier (merge cs:648).
        /// </summary>
        public bool Foldable
        {
            get => m_Collapsible;
            set
            {
                if (m_Collapsible == value)
                    return;
                m_Collapsible = value;
                if (m_Document != null)
                    Build();
            }
        }

        [Header("Consigne")]
        [Tooltip("Ligne de consigne au-dessus des onglets (vide = cachée). Remplie par le code (SetHint) ou ici.")]
        [SerializeField] string m_Hint = "";

        bool m_InClick;
        bool m_Traced;
        List<Tab> m_Pending;
        int m_PendingActive;
        UIDocument m_Document;
        Label m_HintLabel;
        readonly List<Button> m_Buttons = new();
        Button m_Toggle;
        VisualElement m_Panel;
        float m_LastUse;
        bool m_Expanded;

        void OnEnable()
        {
            m_Document = GetComponent<UIDocument>();
            Build();
        }

        void Update()
        {
            if (m_Pending != null && !m_InClick)
            {
                var pending = m_Pending;
                m_Pending = null;
                SetTabs(pending, m_PendingActive);
            }
            if (Application.isPlaying && m_Collapsible && m_Expanded && m_AutoCollapse > 0f
                && Time.unscaledTime - m_LastUse > m_AutoCollapse)
                SetExpanded(false);
        }

        /// <summary>Déplie ou replie la barre (sans effet si elle n'est pas repliable).</summary>
        public void SetExpanded(bool expanded)
        {
            m_LastUse = Time.unscaledTime;
            bool changed = m_Expanded != expanded;
            m_Expanded = expanded;
            ApplyExpanded();
            if (changed && m_Collapsible)
                ExpandedChanged?.Invoke(expanded);
        }

        void ApplyExpanded()
        {
            bool open = Expanded;
            foreach (var b in m_Buttons)
                b.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            if (m_Toggle != null)
            {
                m_Toggle.style.display = m_Collapsible ? DisplayStyle.Flex : DisplayStyle.None;
                m_Toggle.EnableInClassList("mr-tab--active", m_Collapsible && open);
            }
            m_Panel?.EnableInClassList("mr-tabbar--collapsed", !open);
        }

        void OnValidate()
        {
            if (isActiveAndEnabled && m_Document != null)
                Build();
        }

        public void SetTabs(IList<Tab> tabs, int active = 0)
        {
            // Pendant un clic (le contenu change la barre en réponse) : reconstruire maintenant détruirait le bouton qui
            // tient encore le pointeur, et UI Toolkit garderait la capture sur un bouton disparu (plus aucun clic ne
            // passe). On reconstruit à l'image suivante.
            if (m_InClick)
            {
                m_Pending = new List<Tab>(tabs);
                m_PendingActive = active;
                return;
            }
            // Mêmes onglets : on ne reconstruit pas les boutons (un bouton recréé entre l'appui et le relâchement perd
            // le clic) ; seul l'onglet allumé suit.
            if (m_Buttons.Count == tabs.Count && SameTabs(tabs))
            {
                SetActive(active);
                return;
            }
            m_Tabs = new List<Tab>(tabs).ToArray();
            m_Active = active;
            Build();
        }

        /// <summary>Ligne de consigne au-dessus des onglets (classe <c>mr-tabbar-hint</c>) ; vide ou null = cachée.</summary>
        public void SetHint(string hint)
        {
            m_Hint = hint ?? "";
            ApplyHint();
        }

        void ApplyHint()
        {
            if (m_HintLabel == null) return;
            m_HintLabel.text = m_Hint;
            m_HintLabel.style.display = string.IsNullOrEmpty(m_Hint) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        bool SameTabs(IList<Tab> tabs)
        {
            if (m_Tabs.Length != tabs.Count) return false;
            for (var i = 0; i < tabs.Count; i++)
                if (m_Tabs[i].Label != tabs[i].Label || m_Tabs[i].Icon != tabs[i].Icon || m_Tabs[i].Class != tabs[i].Class)
                    return false;
            return true;
        }

        /// <summary>Change l'onglet actif ; <paramref name="notify"/> lève aussi <see cref="TabSelected"/>.</summary>
        public void SetActive(int index, bool notify = false)
        {
            m_Active = index >= 0 && index < m_Tabs.Length ? index : -1;
            for (int i = 0; i < m_Buttons.Count; i++)
                m_Buttons[i].EnableInClassList("mr-tab--active", i == m_Active);
            if (notify)
                TabSelected?.Invoke(m_Active);
        }

        void Build()
        {
            var root = m_Document != null ? m_Document.rootVisualElement : null;
            var row = root?.Q<VisualElement>("tabs");
            if (row == null)
                return;
            if (Application.isPlaying && !m_Traced)
            {
                // DIAG temporaire (Pupitre WebGL) : qui reçoit l'appui, qui tient le pointeur.
                m_Traced = true;
                root.RegisterCallback<PointerDownEvent>(e => Debug.Log($"[MRTabBar] down {name} target={(e.target as VisualElement)?.name}/{(e.target as VisualElement)?.GetType().Name} '{(e.target as Button)?.text}' capture={root.panel?.GetCapturingElement(e.pointerId)} pid={e.pointerId}"), TrickleDown.TrickleDown);
                root.RegisterCallback<PointerUpEvent>(e => Debug.Log($"[MRTabBar] up {name} target={(e.target as VisualElement)?.GetType().Name} '{(e.target as Button)?.text}' capture={root.panel?.GetCapturingElement(e.pointerId)}"), TrickleDown.TrickleDown);
            }
            row.Clear();
            m_Buttons.Clear();
            m_Panel = root.Q<VisualElement>("panel");
            m_HintLabel = root.Q<Label>("hint");
            if (m_HintLabel == null && m_Panel != null)
            {
                m_HintLabel = new Label { name = "hint", pickingMode = PickingMode.Ignore };
                m_HintLabel.AddToClassList("mr-tabbar-hint");
                m_HintLabel.style.whiteSpace = WhiteSpace.Normal;
                m_HintLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
                m_Panel.Insert(0, m_HintLabel);
            }
            ApplyHint();
            m_Toggle = new Button(() => SetExpanded(!m_Expanded)) { text = "" };
            m_Toggle.AddToClassList("mr-tab");
            m_Toggle.AddToClassList("mr-tab--toggle");
            m_Toggle.AddToClassList("mr-tab--first");
            if (m_ToggleIcon != null)
            {
                var ti = new Image { image = m_ToggleIcon, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
                ti.AddToClassList("mr-tab-icon");
                m_Toggle.Add(ti);
            }
            var tl = new Label(m_ToggleLabel) { pickingMode = PickingMode.Ignore };
            tl.AddToClassList("mr-tab-label");
            m_Toggle.Add(tl);
            row.Add(m_Toggle);
            for (int i = 0; i < m_Tabs.Length; i++)
            {
                int index = i;
                var tab = m_Tabs[i];
                var button = new Button(() => OnClicked(index)) { text = "" };
                button.AddToClassList("mr-tab");
                if (i == 0 && !m_Collapsible)
                    button.AddToClassList("mr-tab--first");
                if (!string.IsNullOrEmpty(tab.Class))
                    button.AddToClassList(tab.Class);
                if (tab.Icon != null)
                {
                    var icon = new Image { image = tab.Icon, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
                    icon.AddToClassList("mr-tab-icon");
                    button.Add(icon);
                    var label = new Label(tab.Label) { pickingMode = PickingMode.Ignore };
                    label.AddToClassList("mr-tab-label");
                    button.Add(label);
                }
                else
                {
                    button.text = tab.Label ?? "";   // sans icône : le libellé sur Button.text, que les touches 3D (MRKeyLayer) affichent
                    button.AddToClassList("mr-tab--text");   // couleur et taille du thème (sinon noir, 14 px)
                }
                row.Add(button);
                m_Buttons.Add(button);
            }
            SetActive(m_Active);
            ApplyExpanded();
        }

        void OnClicked(int index)
        {
            m_LastUse = Time.unscaledTime;
            Debug.Log($"[MRTabBar] click {name} #{index}");
            m_InClick = true;
            try { SetActive(m_AllowNone && index == m_Active ? -1 : index, true); }
            finally { m_InClick = false; }
        }
    }
}
