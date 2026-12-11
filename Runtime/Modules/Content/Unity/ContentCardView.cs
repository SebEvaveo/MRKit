using System;
using System.Collections.Generic;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using Evaveo.MRKit.Media;
using Evaveo.MRKit.UI;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.UIElements;
using UnityEngine.Video;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Système Card : la carte (<see cref="MRStoryCard"/> du Kit) de l'entité désignée par <c>xp.card</c> — accueil, fin.
    /// Une carte <c>local</c> se ferme sur chaque casque par son bouton <c>dismiss</c> (sans toucher l'état partagé) ;
    /// les autres boutons lancent le déclencheur <c>button</c> (seulement pour qui peut agir, comme toute fiche).
    /// Bouton <c>replay</c> : voix et vidéo de la carte reprennent au début, sur ce casque.
    /// </summary>
    public sealed class ContentCardView : IDisposable
    {
        readonly ContentRuntime m_Runtime;
        readonly ContentTexts m_Texts;
        readonly MRStoryCard m_Card;
        readonly List<string> m_Buttons = new List<string>();
        readonly HashSet<string> m_Dismissed = new HashSet<string>();
        string m_Shown;
        int m_Load;
        AsyncOperationHandle<AudioClip> m_Voice;
        AsyncOperationHandle<VideoClip> m_Video;

        /// <summary>La carte du Kit montrée (null si le contenu n'a aucune carte).</summary>
        public MRStoryCard Card => m_Card;

        public ContentCardView(ContentRuntime runtime, ContentTexts texts, Transform parent, ThemeStyleSheet theme)
        {
            m_Runtime = runtime;
            m_Texts = texts;
            var any = false;
            foreach (var e in runtime.Document.AllEntities)
                if (e.Has("card")) any = true;
            if (!any) return;
            m_Card = MRStoryCard.Create(parent, "Carte (XP en données)");
            if (m_Card == null) return;
            if (theme != null) m_Card.SetTheme(theme);
            m_Card.ActionClicked += OnAction;
            m_Runtime.Changed += OnChanged;
            TextSources.Changed += Relabel;
            Apply();
        }

        // Table de langues chargée après l'ouverture (XP en données) : la carte reprend ses textes, plus ses clés.
        void Relabel()
        {
            m_Shown = null;
            Apply();
        }

        void OnChanged(string key, string value)
        {
            if (key == ContentKeys.Card)
            {
                // Une carte rouverte (nouveau parcours) se remontre sur ce casque même s'il l'avait fermée.
                if (string.IsNullOrEmpty(value)) m_Dismissed.Clear();
                Apply();
            }
            else if (key == ContentKeys.Mode || key == ContentKeys.Started) Apply();
        }

        void Apply()
        {
            if (m_Card == null) return;
            var id = m_Runtime.State.Get(ContentKeys.Card);
            var e = m_Runtime.Document.Find(id);
            var spec = CardSpec.Read(e);
            if (spec == null || m_Dismissed.Contains(id))
            {
                Hide();
                return;
            }
            if (id == m_Shown) return;
            m_Shown = id;
            var load = ++m_Load;
            var card = new StoryCard
            {
                Title = m_Texts.Get(spec.Title),
                Message = m_Texts.Get(spec.Message),
                Detail = m_Texts.Get(spec.Detail),
                VideoFile = MediaSpec.IsAddress(spec.Video) ? "" : spec.Video ?? "",
            };
            var pending = 0;
            void Ready()
            {
                if (load != m_Load || --pending > 0) return;
                m_Card.Show(card, Buttons(spec));
            }
            pending++;
            if (!string.IsNullOrEmpty(spec.Voice))
            {
                pending++;
                ContentVoice.Resolve(spec.Voice, key =>
                {
                    if (load != m_Load) { Ready(); return; }
                    m_Voice = Addressables.LoadAssetAsync<AudioClip>(key);
                    m_Voice.Completed += h =>
                    {
                        if (h.Status == AsyncOperationStatus.Succeeded) card.Narration = h.Result;
                        else MRKitLog.Warn($"Content : pas d'AudioClip « {key} » pour la carte {id}.");
                        Ready();
                    };
                });
            }
            if (MediaSpec.IsAddress(spec.Video))
            {
                pending++;
                m_Video = Addressables.LoadAssetAsync<VideoClip>(spec.Video);
                m_Video.Completed += h =>
                {
                    if (h.Status == AsyncOperationStatus.Succeeded) card.Video = h.Result;
                    else MRKitLog.Warn($"Content : pas de VideoClip « {spec.Video} » pour la carte {id}.");
                    Ready();
                };
            }
            Ready();
        }

        List<MRPanel.Entry> Buttons(CardSpec spec)
        {
            m_Buttons.Clear();
            var entries = new List<MRPanel.Entry>();
            foreach (var id in spec.Buttons)
            {
                // « dismiss » et « replay » restent à chacun ; le reste demande d'avoir la main.
                if (id != "dismiss" && id != "replay" && !m_Runtime.CanAct) continue;
                m_Buttons.Add(id);
                entries.Add(new MRPanel.Entry { Label = m_Texts.Get("btn." + id, id), Primary = id == spec.Primary });
            }
            return entries;
        }

        void OnAction(int index)
        {
            if (index < 0 || index >= m_Buttons.Count || m_Shown == null) return;
            var id = m_Buttons[index];
            if (id == "replay")
            {
                m_Card.Replay();
                return;
            }
            var spec = CardSpec.Read(m_Runtime.Document.Find(m_Shown));
            if (id == "dismiss" && spec != null && spec.Local)
            {
                m_Dismissed.Add(m_Shown);
                Hide();
                return;
            }
            m_Runtime.Button(id, m_Shown);
        }

        void Hide()
        {
            m_Load++;
            m_Shown = null;
            if (m_Card != null && m_Card.Showing) m_Card.Hide();
            Release();
        }

        void Release()
        {
            if (m_Voice.IsValid()) Addressables.Release(m_Voice);
            if (m_Video.IsValid()) Addressables.Release(m_Video);
            m_Voice = default;
            m_Video = default;
        }

        public void Dispose()
        {
            m_Runtime.Changed -= OnChanged;
            TextSources.Changed -= Relabel;
            if (m_Card == null) return;
            m_Card.ActionClicked -= OnAction;
            Release();
            UnityEngine.Object.Destroy(m_Card.gameObject);
        }
    }
}
