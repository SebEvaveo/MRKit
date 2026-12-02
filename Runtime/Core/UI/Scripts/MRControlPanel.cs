using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Fills the empty control panel layout (<c>MRControlPanel.uxml</c>) from data: a palette of tools (one
    /// active at a time, with its help line), a stepper (brush size…) and a row of actions (undo, redo…).
    /// The Inspector lists are the defaults; an XP can replace any of them from code (<see cref="SetTools"/>,
    /// <see cref="SetActions"/>…) and only listens to the events. It never builds UI.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class MRControlPanel : MonoBehaviour
    {
        [Serializable]
        public struct Tool
        {
            public string Label;
            [TextArea(1, 3)]
            public string Help;
        }

        [SerializeField]
        string m_Title = "Atelier";

        [SerializeField]
        string m_Status = "Seul · 1 joueur";

        [SerializeField]
        List<Tool> m_Tools = new()
        {
            new Tool { Label = "Mur", Help = "Appuyez sur un poteau ou dans l'herbe, tirez un segment droit." },
            new Tool { Label = "Tour", Help = "Touchez : une tour. Sur un mur elle s'y insère." },
            new Tool { Label = "Maison", Help = "Tirez un rectangle, ou touchez pour une maison standard." },
            new Tool { Label = "Chemin", Help = "Tirez depuis un bout de chemin ou depuis l'herbe." },
            new Tool { Label = "Eau", Help = "Tirez une rivière ; revenir au départ fait un étang." },
            new Tool { Label = "Arbres", Help = "Peignez une forêt, ou touchez pour un bosquet." },
            new Tool { Label = "Gomme", Help = "Frottez : seule la partie sous la gomme part." },
            new Tool { Label = "Modifier", Help = "Saisissez un élément pour le déplacer ou le courber." },
        };

        [SerializeField, Tooltip("Index of the tool active at start (-1: none).")]
        int m_ActiveTool;

        [SerializeField, TextArea(1, 3), Tooltip("Shown in the help line while no tool is active.")]
        string m_IdleHelp = "";

        [Header("Stepper")]
        [SerializeField, Tooltip("Empty: no stepper row.")]
        string m_StepperLabel = "Pinceau";

        [SerializeField, Range(1, 10)]
        int m_StepperValue = 3;

        [SerializeField]
        Vector2Int m_StepperRange = new(1, 10);

        [SerializeField]
        List<MRPanel.Entry> m_Actions = new()
        {
            new MRPanel.Entry { Label = "Annuler" },
            new MRPanel.Entry { Label = "Rétablir", Disabled = true },
            new MRPanel.Entry { Label = "Tout effacer" },
        };

        /// <summary>Raised with the tool's index when the user picks a tool.</summary>
        public event Action<int> ToolSelected;

        /// <summary>Raised with the new value when the stepper changes.</summary>
        public event Action<int> StepperChanged;

        /// <summary>Raised with the action's index when one of the action buttons is clicked.</summary>
        public event Action<int> ActionClicked;

        public int ActiveTool => m_ActiveTool;

        UIDocument m_Document;
        readonly List<Button> m_ToolButtons = new();
        readonly List<Button> m_ActionButtons = new();

        VisualElement Root => m_Document != null ? m_Document.rootVisualElement : null;

        void OnEnable()
        {
            m_Document = GetComponent<UIDocument>();
            var root = Root;
            if (root == null)
                return;

            root.Q<Button>("stepper-minus").clicked += () => Step(-1);
            root.Q<Button>("stepper-plus").clicked += () => Step(+1);
            SetTitle(m_Title);
            SetStatus(m_Status);
            BuildTools();
            BuildActions();
            root.Q<Label>("stepper-label").text = m_StepperLabel;
            root.Q<Label>("stepper-label").parent.style.display = string.IsNullOrEmpty(m_StepperLabel) ? DisplayStyle.None : DisplayStyle.Flex;
            Select(m_ActiveTool, notify: false);
            Step(0);
        }

        public void SetTitle(string title)
        {
            m_Title = title;
            if (Root != null)
                Root.Q<Label>("title").text = title;
        }

        public void SetStatus(string status)
        {
            m_Status = status;
            if (Root != null)
                Root.Q<Label>("status").text = status;
        }

        /// <summary>Text of the help line while no tool is active.</summary>
        public void SetIdleHelp(string help)
        {
            m_IdleHelp = help;
            if (m_ActiveTool < 0 && Root != null)
                Root.Q<Label>("help").text = help;
        }

        public void SetTools(IList<Tool> tools)
        {
            m_Tools = new List<Tool>(tools);
            BuildTools();
            Select(m_ActiveTool < m_Tools.Count ? m_ActiveTool : -1, notify: false);
        }

        public void SetActions(IList<MRPanel.Entry> actions)
        {
            m_Actions = new List<MRPanel.Entry>(actions);
            BuildActions();
        }

        public void SetActionLabel(int index, string label)
        {
            if (index >= 0 && index < m_ActionButtons.Count)
                m_ActionButtons[index].text = label;
        }

        /// <summary>Shows an action as switched on (accent colour), e.g. night or weather.</summary>
        public void SetActionOn(int index, bool on)
        {
            if (index >= 0 && index < m_ActionButtons.Count)
                m_ActionButtons[index].EnableInClassList("mr-button--primary", on);
        }

        /// <summary>Makes the tool active and shows its help line; -1 deselects every tool.</summary>
        public void Select(int index, bool notify = true)
        {
            if (index >= m_Tools.Count)
                return;
            m_ActiveTool = index;
            for (var i = 0; i < m_ToolButtons.Count; i++)
                m_ToolButtons[i].EnableInClassList("mr-tool--active", i == index);
            if (Root != null)
                Root.Q<Label>("help").text = index >= 0 ? m_Tools[index].Help : m_IdleHelp;
            if (notify && index >= 0)
                ToolSelected?.Invoke(index);
        }

        void BuildTools()
        {
            if (Root == null)
                return;
            var tools = Root.Q<VisualElement>("tools");
            tools.Clear();
            m_ToolButtons.Clear();
            for (var i = 0; i < m_Tools.Count; i++)
            {
                var index = i;
                var button = new Button(() => Select(index)) { text = m_Tools[i].Label };
                button.AddToClassList("mr-tool");
                tools.Add(button);
                m_ToolButtons.Add(button);
            }
        }

        void BuildActions()
        {
            if (Root == null)
                return;
            var actions = Root.Q<VisualElement>("actions");
            actions.Clear();
            m_ActionButtons.Clear();
            for (var i = 0; i < m_Actions.Count; i++)
            {
                var index = i;
                var action = m_Actions[i];
                var button = new Button(() => OnAction(index)) { text = action.Label };
                button.AddToClassList("mr-button");
                if (action.Primary)
                    button.AddToClassList("mr-button--primary");
                button.SetEnabled(!action.Disabled);
                actions.Add(button);
                m_ActionButtons.Add(button);
            }
        }

        void Step(int delta)
        {
            var value = Mathf.Clamp(m_StepperValue + delta, m_StepperRange.x, m_StepperRange.y);
            var changed = value != m_StepperValue;
            m_StepperValue = value;
            if (Root != null)
                Root.Q<Label>("stepper-value").text = value.ToString();
            if (changed)
                StepperChanged?.Invoke(value);
        }

        void OnAction(int index)
        {
            Debug.Log($"[MRControlPanel] {name}: '{m_Actions[index].Label}' clicked", this);
            ActionClicked?.Invoke(index);
        }
    }
}
