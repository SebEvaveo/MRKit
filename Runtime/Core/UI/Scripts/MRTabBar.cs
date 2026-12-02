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
        [Tooltip("Un bouton en tête de barre la replie (seul ce bouton reste) et la déplie.")]
        [SerializeField] bool m_Foldable;
        [Tooltip("Barre repliée au départ.")]
        [SerializeField] bool m_Folded;
        [SerializeField] string m_FoldLabel = "<";
        [SerializeField] string m_UnfoldLabel = ">";
        [Tooltip("Largeur du document repliée, en pixels de panneau : la barre se réduit à son bouton.")]
        [SerializeField, Min(60f)] float m_FoldedWidth = 170f;

        /// <summary>Levé avec l'index de l'onglet choisi (−1 = plus aucun, si <see cref="m_AllowNone"/>).</summary>
        public event Action<int> TabSelected;

        public int Active => m_Active;
        public int Count => m_Tabs.Length;

        /// <summary>Levé quand la barre est repliée (true) ou dépliée (false) par son bouton.</summary>
        public event Action<bool> FoldChanged;

        /// <summary>Le bouton de repli est proposé (sinon la barre est toujours dépliée, sans ce bouton).</summary>
        public bool Foldable
        {
            get => m_Foldable;
            set
            {
                if (m_Foldable == value)
                    return;
                m_Foldable = value;
                Build();
            }
        }

        /// <summary>Barre repliée : seul le bouton de repli est montré (si <see cref="m_Foldable"/>).</summary>
        public bool Folded
        {
            get => m_Foldable && m_Folded;
            set
            {
                if (m_Folded == value)
                    return;
                m_Folded = value;
                Build();
            }
        }

        UIDocument m_Document;
        readonly List<Button> m_Buttons = new();
        float m_OpenWidth = -1f;   // Largeur du document dépliée (celle du prefab / de l'XP).

        void OnEnable()
        {
            m_Document = GetComponent<UIDocument>();
            Build();
        }

        void OnValidate()
        {
            if (isActiveAndEnabled && m_Document != null)
                Build();
        }

        public void SetTabs(IList<Tab> tabs, int active = 0)
        {
            m_Tabs = new List<Tab>(tabs).ToArray();
            m_Active = active;
            Build();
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
            row.Clear();
            m_Buttons.Clear();
            FitWidth();
            if (m_Foldable)
            {
                // Text on the button itself: a 3D key (MRKeyLayer, not flat) takes its label from Button.text.
                var fold = new Button(ToggleFold) { text = Folded ? m_UnfoldLabel : m_FoldLabel };
                fold.AddToClassList("mr-tab");
                fold.AddToClassList("mr-tab--first");
                fold.AddToClassList("mr-tab--fold");
                row.Add(fold);
                if (Folded)
                    return;
            }
            for (int i = 0; i < m_Tabs.Length; i++)
            {
                int index = i;
                var tab = m_Tabs[i];
                var button = new Button(() => OnClicked(index)) { text = "" };
                button.AddToClassList("mr-tab");
                if (i == 0 && !m_Foldable)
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
                    // Text only: on the button itself, so that a 3D key (MRKeyLayer, not flat) shows it (Button.text).
                    button.text = tab.Label;
                    button.AddToClassList("mr-tab--text");
                }
                row.Add(button);
                m_Buttons.Add(button);
            }
            SetActive(m_Active);
        }

        void ToggleFold()
        {
            m_Folded = !m_Folded;
            Build();
            FoldChanged?.Invoke(m_Folded);
        }

        /// <summary>Repliée, le document se réduit au bouton de repli ; dépliée, il reprend sa largeur.</summary>
        void FitWidth()
        {
            // Play only: outside Play the bar is built for preview and must not write its size into the prefab / scene.
            if (!Application.isPlaying || m_Document == null || m_Document.worldSpaceSizeMode != UIDocument.WorldSpaceSizeMode.Fixed)
                return;
            var size = m_Document.worldSpaceSize;
            if (m_OpenWidth < 0f || (!Folded && Mathf.Abs(size.x - m_FoldedWidth) > 0.5f))
                m_OpenWidth = size.x;
            var width = Folded ? m_FoldedWidth : m_OpenWidth;
            if (Mathf.Abs(size.x - width) > 0.5f)
                m_Document.worldSpaceSize = new Vector2(width, size.y);
        }

        void OnClicked(int index)
        {
            SetActive(m_AllowNone && index == m_Active ? -1 : index, true);
        }
    }
}
