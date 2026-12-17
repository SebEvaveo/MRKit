using System;
using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;
using Evaveo.MRKit.Flow;
using Evaveo.MRKit.UI;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Système du panneau de contrôle (spec §4.7) : remplit la barre (<see cref="MRTabBar"/>) avec les boutons de
    /// <c>controlPanel</c> visibles pour ce casque ; un appui = déclencheur <c>button</c>. Barre cachée sans bouton.
    /// </summary>
    public sealed class ContentControlView : IDisposable
    {
        readonly ContentRuntime m_Runtime;
        readonly ContentControls m_Controls;
        readonly MRTabBar m_Bar;
        readonly ContentTexts m_Texts;
        readonly Func<bool> m_Presenter;
        readonly Func<string> m_Role;

        /// <summary>Bouton local « mute » : coupe ou remet le son sur ce casque (ni état partagé ni scénario).</summary>
        public Func<bool> Muted;
        public Action<bool> SetMuted;
        List<ContentControls.Button> m_Shown = new List<ContentControls.Button>();
        string m_Signature;
        string m_Hint;
        bool m_HubInBar;

        public ContentControlView(ContentRuntime runtime, ContentControls controls, MRTabBar bar, ContentTexts texts,
            Func<bool> presenter, Func<string> role)
        {
            m_Runtime = runtime;
            m_Controls = controls;
            m_Bar = bar;
            m_Texts = texts;
            m_Presenter = presenter;
            m_Role = role;
            if (m_Bar == null || m_Controls == null) return;
            m_Bar.TabSelected += OnTab;
            m_HubInBar = m_Controls.Has(ContentControls.HubId) && XpHub.CanReturn;
            if (m_HubInBar) XpHub.InBar = true;   // pas de panneau « Retour au Hub » séparé
            m_Runtime.Changed += OnChanged;
            TextSources.Changed += Rebuild;
            Refresh();
        }

        void OnChanged(string key, string value) => Refresh();

        /// <summary>Recalcule les boutons (état, rôle).</summary>
        public void Refresh()
        {
            if (m_Controls == null) return;
            if (m_Bar == null)
            {
                Dispose();
                return;
            }
            var hint = m_Controls.HintFor(m_Runtime.State, m_Role());
            if (hint != m_Hint)
            {
                m_Hint = hint;
                m_Bar.SetHint(string.IsNullOrEmpty(hint) ? null : m_Texts.Get(hint, hint));
            }
            var shown = m_Controls.Visible(m_Runtime.State, m_Presenter(), m_Runtime.CanAct, m_Role());
            shown.RemoveAll(b => b.Id == ContentControls.HubId && !XpHub.CanReturn);
            var active = -1;
            for (var i = 0; i < shown.Count; i++)
                if (shown[i].Active != null && ContentConditions.Holds(shown[i].Active, m_Runtime.State, m_Role()))
                {
                    active = i;
                    break;
                }
            var signature = string.Join("|", shown.ConvertAll(b => b.Id + ":" + b.Label + (Calls(b) ? "!" : ""))) + "#" + active;
            if (signature == m_Signature) return;
            m_Signature = signature;
            m_Shown = shown;
            Rebuild(active);
        }

        /// <summary>Vrai si le bouton est le geste attendu (condition <c>attention</c>) : il est mis en avant.</summary>
        bool Calls(ContentControls.Button b) =>
            b.Attention != null && ContentConditions.Holds(b.Attention, m_Runtime.State, m_Role());

        void Rebuild() => Rebuild(m_Bar != null ? m_Bar.Active : -1);

        void Rebuild(int active)
        {
            if (m_Bar == null)
            {
                Dispose();   // barre détruite (sortie du Play) : plus rien à remplir
                return;
            }
            m_Bar.SetHint(string.IsNullOrEmpty(m_Hint) ? null : m_Texts.Get(m_Hint, m_Hint));   // retraduite avec les boutons
            var tabs = new List<MRTabBar.Tab>();
            foreach (var b in m_Shown)
            {
                var label = b.Id == ContentControls.MuteId && Muted != null && Muted() ? m_Texts.Get("btn.unmute", "Son")
                    : b.Id == ContentControls.HubId ? m_Texts.Get(b.Label, XpHub.ReturnLabel)
                    : m_Texts.Get(b.Label, b.Id);
                var cls = Calls(b) ? (string.IsNullOrEmpty(b.Class) ? "" : b.Class + " ") + "mr-tab--attention" : b.Class;
                tabs.Add(new MRTabBar.Tab { Label = label, Class = cls });
            }
            var show = tabs.Count > 0 || !string.IsNullOrEmpty(m_Hint);
            if (m_Bar.gameObject.activeSelf != show) m_Bar.gameObject.SetActive(show);
            if (show) m_Bar.SetTabs(tabs, active);
        }

        void OnTab(int index)
        {
            if (index < 0 || index >= m_Shown.Count) return;
            var id = m_Shown[index].Id;
            if (id == ContentControls.HubId)
            {
                XpHub.Return();   // ce casque seul : chacun rentre quand il veut
                return;
            }
            if (id == ContentControls.MuteId && SetMuted != null && Muted != null)
            {
                SetMuted(!Muted());
                m_Signature = null;
                Rebuild(-1);
                return;
            }
            m_Runtime.Button(id);
            m_Signature = null;   // l'onglet allumé suit l'état, pas le dernier appui
            Refresh();
        }

        public void Dispose()
        {
            if (m_HubInBar)
            {
                XpHub.InBar = false;
                m_HubInBar = false;
            }
            TextSources.Changed -= Rebuild;
            m_Runtime.Changed -= OnChanged;
            if ((object)m_Bar == null || m_Controls == null) return;
            if (m_Bar != null) m_Bar.TabSelected -= OnTab;
            m_Runtime.Changed -= OnChanged;
            TextSources.Changed -= Rebuild;
        }
    }
}
