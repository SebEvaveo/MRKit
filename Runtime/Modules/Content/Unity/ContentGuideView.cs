using System;
using System.Collections.Generic;
using Evaveo.MRKit.Core;
using UnityEngine;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Système Guides : montre ou cache chaque entité <c>guide</c> (son ancrage) selon <see cref="GuideSpec.IsVisible"/>,
    /// et fait dire au guide en cours la réplique de l'état (<c>xp.speaker</c>, <c>xp.line</c>, <c>xp.lstart</c>), sur
    /// chaque casque. La fin d'une réplique est signalée au scénario (seul le casque qui a la main est écouté).
    /// </summary>
    public sealed class ContentGuideView : IDisposable
    {
        sealed class Guide
        {
            public ContentEntity Entity;
            public Transform Anchor;
            public IContentSpeaker Speaker;
            public GuidePointer Pointer;
            public string Aimed;
        }

        readonly ContentRuntime m_Runtime;

        /// <summary>
        /// Réplique sans voix (guide sans haut-parleur, ou piste absente) : joue un son de remplacement à l'ancrage du guide
        /// (« voix off pas encore disponible ») puis appelle la suite. Null : la réplique compte comme dite, en silence.
        /// </summary>
        public Action<Transform, Action> Placeholder;
        public Action StopPlaceholder;
        readonly Dictionary<string, Guide> m_Guides = new Dictionary<string, Guide>();
        Guide m_Playing;
        string m_PlayingLine, m_PlayingStart;

        public ContentGuideView(ContentRuntime runtime, List<string> problems)
        {
            m_Runtime = runtime;
            foreach (var e in runtime.Document.AllEntities)
            {
                if (!e.Has(GuideSpec.Component)) continue;
                var anchor = runtime.Anchor(e.Id);
                if (anchor == null) continue;   // ancrage manquant : déjà signalé au départ
                var speaker = anchor.GetComponentInChildren<IContentSpeaker>(true);
                if (speaker == null) problems.Add($"{e.Id} : guide sans IContentSpeaker sur l'ancrage (il ne parlera pas).");
                m_Guides[e.Id] = new Guide { Entity = e, Anchor = anchor, Speaker = speaker, Pointer = anchor.GetComponentInChildren<GuidePointer>(true) };
            }
            if (m_Guides.Count == 0) return;
            Refresh();
            m_Runtime.Changed += OnChanged;
        }

        bool m_Dirty;

        // Une réplique s'écrit en plusieurs clés (guide, réplique, file, début) : lue au milieu, elle mélange l'ancien et le
        // nouveau guide. On note le changement et on relit une fois par image (Tick), quand l'état est complet.
        void OnChanged(string key, string value)
        {
            if (key == ContentKeys.Speaker || key == ContentKeys.Line || key == ContentKeys.LineStart ||
                key.StartsWith(ContentKeys.Visible(string.Empty)) || key.StartsWith(ContentKeys.Pointing(string.Empty)))
                m_Dirty = true;
        }

        /// <summary>Une fois par image (<c>DataXpContent</c>) : applique ce qui a changé.</summary>
        public void Tick()
        {
            if (!m_Dirty) return;
            m_Dirty = false;
            Refresh();
        }

        void Refresh()
        {
            var state = m_Runtime.State;
            foreach (var g in m_Guides.Values)
            {
                var show = GuideSpec.IsVisible(g.Entity, state);
                if (g.Anchor.gameObject.activeSelf != show) g.Anchor.gameObject.SetActive(show);
                // Geste : le guide désigne l'ancrage de l'entité visée (action point).
                var aimed = state.Get(ContentKeys.Pointing(g.Entity.Id));
                if (g.Pointer != null && (aimed != g.Aimed || (show && aimed != null && g.Pointer.Target == null)))
                {
                    g.Aimed = aimed;
                    g.Pointer.Aim(string.IsNullOrEmpty(aimed) ? null : m_Runtime.Anchor(aimed));
                }
            }

            m_Guides.TryGetValue(state.Get(ContentKeys.Speaker) ?? "", out var speaker);
            var line = state.Get(ContentKeys.Line);
            var start = state.Get(ContentKeys.LineStart);
            if (speaker != null && !speaker.Anchor.gameObject.activeInHierarchy) speaker = null;   // caché par hide : se tait
            if (speaker == null || string.IsNullOrEmpty(line) || string.IsNullOrEmpty(start))
            {
                StopPlaying();
                return;
            }
            if (m_Playing == speaker && m_PlayingLine == line && m_PlayingStart == start) return;
            StopPlaying();
            m_Playing = speaker;
            m_PlayingLine = line;
            m_PlayingStart = start;

            var entity = speaker.Entity.Id;
            void Ended() => m_Runtime.LineEnded(entity, line);
            if (speaker.Speaker == null || !speaker.Speaker.HasLine(line))
            {
                if (speaker.Speaker != null) MRKitLog.Warn($"Content : le guide « {entity} » n'a pas la réplique « {line} ».");
                if (Placeholder != null) Placeholder(speaker.Anchor, Ended);   // voix de remplacement, puis la suite
                else Ended();   // rien à dire : le scénario passe à la suite
                return;
            }
            var offset = Math.Max(0, state.NowMs - ContentNumbers.Long(start)) / 1000f;
            speaker.Speaker.Play(line, offset < 0.25f ? 0f : offset, Ended);
        }

        void StopPlaying()
        {
            m_Playing?.Speaker?.Stop();
            StopPlaceholder?.Invoke();
            m_Playing = null;
            m_PlayingLine = m_PlayingStart = null;
        }

        public void Dispose()
        {
            m_Runtime.Changed -= OnChanged;
            StopPlaying();
        }
    }
}
