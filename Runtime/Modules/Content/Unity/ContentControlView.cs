using System;
using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;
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
            var shown = m_Controls.Visible(m_Runtime.State, m_Presenter(), m_Runtime.CanAct, m_Role());
            var active = -1;
            for (var i = 0; i < shown.Count; i++)
                if (shown[i].Active != null && ContentConditions.Holds(shown[i].Active, m_Runtime.State, m_Role()))
                {
                    active = i;
                    break;
                }
            var signature = string.Join("|", shown.ConvertAll(b => b.Id + ":" + b.Label)) + "#" + active;
            if (signature == m_Signature) return;
            m_Signature = signature;
            m_Shown = shown;
            Rebuild(active);
        }

        void Rebuild() => Rebuild(m_Bar != null ? m_Bar.Active : -1);

        void Rebuild(int active)
        {
            if (m_Bar == null)
            {
                Dispose();   // barre détruite (sortie du Play) : plus rien à remplir
                return;
            }
            var tabs = new List<MRTabBar.Tab>();
            foreach (var b in m_Shown)
            {
                var label = b.Id == "mute" && Muted != null && Muted() ? m_Texts.Get("btn.unmute", "Son") : m_Texts.Get(b.Label, b.Id);
                tabs.Add(new MRTabBar.Tab { Label = label, Class = b.Class });
            }
            var show = tabs.Count > 0;
            if (m_Bar.gameObject.activeSelf != show) m_Bar.gameObject.SetActive(show);
            if (show) m_Bar.SetTabs(tabs, active);
        }

        void OnTab(int index)
        {
            if (index < 0 || index >= m_Shown.Count) return;
            var id = m_Shown[index].Id;
            if (id == "mute" && SetMuted != null && Muted != null)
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
            TextSources.Changed -= Rebuild;
            m_Runtime.Changed -= OnChanged;
            if ((object)m_Bar == null || m_Controls == null) return;
            if (m_Bar != null) m_Bar.TabSelected -= OnTab;
            m_Runtime.Changed -= OnChanged;
            TextSources.Changed -= Rebuild;
        }
    }
}
