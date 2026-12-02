using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Fills an empty panel layout (<c>MRPanel.uxml</c>) from data: title, body and one button per action.
    /// The prefab only carries the structure; what it shows comes from here, so every XP reuses the same panel.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class MRPanel : MonoBehaviour
    {
        [Serializable]
        public struct Entry
        {
            public string Label;
            [Tooltip("Main action: raised and in the accent colour. One per panel.")]
            public bool Primary;
            public bool Disabled;
        }

        [SerializeField]
        string m_Title = "Pôle 3 · Réception";

        [SerializeField, TextArea(2, 6)]
        string m_Body = "Les camions arrivent ici, la marchandise est contrôlée.";

        [SerializeField]
        List<Entry> m_Actions = new()
        {
            new Entry { Label = "Vidéo", Primary = true },
            new Entry { Label = "Images" },
            new Entry { Label = "Verrouillé", Disabled = true },
        };

        /// <summary>Raised with the action's index when one of the panel's buttons is clicked.</summary>
        public event Action<int> Clicked;

        UIDocument m_Document;

        void OnEnable()
        {
            m_Document = GetComponent<UIDocument>();
            Refresh();
        }

        /// <summary>Replaces the panel's content and redraws it.</summary>
        public void Show(string title, string body, IList<Entry> actions)
        {
            m_Title = title;
            m_Body = body;
            m_Actions = new List<Entry>(actions);
            Refresh();
        }

        void Refresh()
        {
            var root = m_Document != null ? m_Document.rootVisualElement : null;
            if (root == null)
                return;

            root.Q<Label>("title").text = m_Title;
            root.Q<Label>("body").text = m_Body;

            var row = root.Q<VisualElement>("actions");
            row.Clear();
            for (var i = 0; i < m_Actions.Count; i++)
            {
                var action = m_Actions[i];
                var index = i;
                var button = new Button(() => OnClicked(index)) { text = action.Label };
                button.AddToClassList("mr-button");
                if (action.Primary)
                    button.AddToClassList("mr-button--primary");
                button.SetEnabled(!action.Disabled);
                row.Add(button);
            }
        }

        void OnClicked(int index)
        {
            Debug.Log($"[MRPanel] {name}: '{m_Actions[index].Label}' clicked", this);
            Clicked?.Invoke(index);
        }
    }
}
