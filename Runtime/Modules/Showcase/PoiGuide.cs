using System;
using System.Collections.Generic;
using Evaveo.MRKit.Media;
using Evaveo.MRKit.Poi;
using Evaveo.MRKit.Table;
using Evaveo.MRKit.UI;
using UnityEngine;
using UnityEngine.Video;

namespace Evaveo.MRKit.Showcase
{
    /// <summary>
    /// Les points d'intérêt de la maquette (2026-11-24, scène de présentation Giza_Cinematic) :
    /// <list type="bullet">
    /// <item>une seule fiche pour tous (<c>PF_EgypteInfoCard</c>) : toucher un POI la remplit avec son contenu et y relie
    /// le trait ; toucher le même POI, ou un POI qui disparaît, la referme — un seul POI affiché à la fois ;</item>
    /// <item>les onglets (Sites, Paysage, Histoire, Accès) filtrent les POI par thème, via le filtre d'épingles du zoom
    /// (<see cref="BoardZoomPan.PinFilter"/>) ; l'onglet « Visite » (<see cref="m_TourTab"/>) lance la visite guidée ;</item>
    /// <item>vrai ou faux : une affirmation par fiche (idées reçues de Histoire.md §12), réponse et explication ;</item>
    /// <item>visite guidée : les POI de <see cref="m_Tour"/> dans l'ordre, la carte zoome sur chacun, Suivant / Quitter.</item>
    /// </list>
    /// Textes : <c>Art/Documentation/Histoire.md</c> (source unique des textes d'interface), saisis ici en données.
    /// </summary>
    public sealed class PoiGuide : MonoBehaviour
#if MRKIT_EVABOX
        , Evabox.IEvaboxTakeChannel
#endif

    {
        [Serializable]
        public sealed class Entry
        {
            public PoiPoint Poi;
            [Tooltip("Index de l'onglet du thème (0 Sites, 1 Paysage, 2 Histoire, 3 Accès).")]
            public int Theme;
            public string Title;
            public string Subtitle;
            [TextArea(3, 8)] public string Body;
            public Texture2D Picture;
            public Texture2D HeaderIcon;
            public Texture2D FigureIcon;
            public string FigureValue;
            public string FigureCaption;
            [Header("Vrai ou faux (optionnel)")]
            [TextArea(2, 4)] public string Statement;
            public bool StatementIsTrue;
            [TextArea(2, 6)] public string Explanation;
            [Header("Vidéo (optionnel)")]
            [Tooltip("Fichier dans StreamingAssets (ex. Egypte/Giza_Sphinx_01.mp4). Vide = pas de bouton vidéo.")]
            public string Video;
            [Tooltip("Légende sous la vidéo (source, crédit).")]
            public string VideoCredit;
        }

        [SerializeField] Entry[] m_Entries = Array.Empty<Entry>();

        [Header("Fiche")]
        [SerializeField, Tooltip("Racine de la fiche (montrée / cachée).")] GameObject m_Card;
        [SerializeField] MRMediaPanel m_Panel;
        [SerializeField, Tooltip("Trait de la fiche vers le POI (montré avec elle).")] MRLeaderLine m_Line;

        [Header("Filtres et zoom")]
        [SerializeField] MRTabBar m_Themes;
        [SerializeField, Tooltip("Thème au démarrage (−1 = tous).")] int m_StartTheme = 0;
        [SerializeField, Tooltip("Index de l'onglet qui lance la visite (−1 = aucun).")] int m_TourTab = 4;
        [SerializeField] BoardZoomPan m_Zoom;
        [SerializeField, Tooltip("Balayage holographique joué à chaque fiche, filtre et étape. Vide = aucun.")] ScanSweep m_Scan;

        [Header("Vidéo")]
        [SerializeField, Tooltip("Lecteur de la fiche (sur la fiche). Vide = pas de vidéo.")] VideoPlayer m_VideoPlayer;
        [SerializeField] AudioSource m_VideoAudio;
        [SerializeField, Range(0f, 1f)] float m_VideoVolume = 0.6f;

        [Header("Visite guidée")]
        [SerializeField, Tooltip("POI de la visite, dans l'ordre du récit.")] PoiPoint[] m_Tour = Array.Empty<PoiPoint>();
        [SerializeField, Min(1f)] float m_TourZoom = 2.5f;

        enum Mode { Info, Question, Answer }

        MediaScreen m_Media;
        bool m_ShowingVideo;

        int m_Theme;
        int m_ThemeBeforeTour;
        Entry m_Open;
        Mode m_Mode;
        bool m_AnsweredRight;
        int m_TourStep = -1;
        readonly List<MRPanel.Entry> m_Actions = new List<MRPanel.Entry>();
        readonly List<Action> m_ActionCalls = new List<Action>();

        bool Touring => m_TourStep >= 0;

        void Start()
        {
            foreach (var e in m_Entries)
                if (e.Poi != null) e.Poi.Activated += OnActivated;
            m_Theme = m_StartTheme;
            if (m_Themes != null)
            {
                m_Themes.SetActive(m_Theme);
                m_Themes.TabSelected += OnTab;
            }
            if (m_Panel != null) m_Panel.ActionClicked += OnAction;
            if (m_VideoPlayer != null && m_VideoAudio != null)
            {
                m_Media = new MediaScreen(m_VideoPlayer, m_VideoAudio, new Vector2Int(1280, 720), "Fiche POI");
                m_Media.Ended += () => { m_ShowingVideo = false; Show(); };
            }
            if (m_Zoom != null) m_Zoom.PinFilter = InTheme;
            Close();
        }

        // ------------------------------------------------------------------ prises (Take Recorder d'Evabox, 2026-11-26)
        // Etat rejoue : theme, fiche ouverte, page (infos / question / reponse), visite, video. Pas le geste qui l'a change.

#if MRKIT_EVABOX
        string m_TakeId;
        public string ChannelId => m_TakeId ??= Evabox.EvaboxTakeChannels.PathId(this);
#endif

#if MRKIT_EVABOX
        void OnEnable() => Evabox.EvaboxTakeChannels.Register(this);
        void OnDisable() => Evabox.EvaboxTakeChannels.Unregister(this);
#endif

        // fiche fermée : page, réponse et vidéo n'ont pas de sens, notées 0 (un seul texte pour un même état)
        public string CaptureState()
            => m_Open == null
                ? m_Theme + "|-1|0|0|" + m_TourStep + "|0"
                : m_Theme + "|" + Array.IndexOf(m_Entries, m_Open) + "|" + (int)m_Mode + "|" + (m_AnsweredRight ? 1 : 0) + "|"
                  + m_TourStep + "|" + (m_ShowingVideo ? 1 : 0);

        public void ApplyState(string state)
        {
            var v = state.Split('|');
            if (v.Length < 6) return;
            m_Theme = ParseI(v[0], m_Theme);
            int open = ParseI(v[1], -1);
            m_TourStep = ParseI(v[4], -1);
            if (open < 0 || open >= m_Entries.Length)
            {
                if (m_Open != null) Close();
                return;
            }
            if (m_Open != m_Entries[open]) Open(m_Entries[open]);
            m_Mode = (Mode)ParseI(v[2]);
            m_AnsweredRight = v[3] == "1";
            bool video = v[5] == "1";
            if (video != m_ShowingVideo && m_Media != null) ToggleVideo();   // remplit aussi la fiche
            else Show();
        }

        void OnDestroy()
        {
            foreach (var e in m_Entries)
                if (e.Poi != null) e.Poi.Activated -= OnActivated;
            if (m_Panel != null) m_Panel.ActionClicked -= OnAction;
            if (m_Zoom != null) m_Zoom.PinFilter = null;
            m_Media?.Dispose();
        }

        // ------------------------------------------------------------------ filtres

        void OnTab(int index)
        {
            if (index >= 0 && index == m_TourTab)
            {
                StartTour();
                return;
            }
            if (Touring) StopTour(false);
            m_Theme = index;
            if (m_Scan != null) m_Scan.Play();
        }

        bool InTheme(Transform pin)
        {
            if (Touring || m_Theme < 0) return true;
            foreach (var e in m_Entries)
                if (e.Poi != null && e.Poi.transform == pin) return e.Theme == m_Theme;
            return true;
        }

        // ------------------------------------------------------------------ fiche

        void OnActivated(PoiPoint poi)
        {
            var e = Find(poi);
            if (e == null) return;
            if (m_Open == e && !Touring) { Close(); return; }
            Open(e);
        }

        Entry Find(PoiPoint poi) => Array.Find(m_Entries, x => x.Poi == poi);

        void Open(Entry e)
        {
            bool changed = m_Open != e;
            if (changed) StopVideo();
            m_Open = e;
            m_Mode = Mode.Info;
            if (m_Card != null) m_Card.SetActive(true);
            Show();
            if (m_Line != null)
            {
                m_Line.gameObject.SetActive(true);
                m_Line.SetEnds(m_Panel != null ? m_Panel.transform : m_Card.transform, e.Poi.Anchor);
            }
            // pas pendant la visite : la carte glisse vers le POI, le balayage gênerait la vue
            if (changed && !Touring && m_Scan != null) m_Scan.Play();
        }

        /// <summary>Remplit la fiche selon le mode (infos, question, réponse) et ses boutons.</summary>
        void Show()
        {
            var e = m_Open;
            if (e == null || m_Panel == null) return;
            m_Actions.Clear();
            m_ActionCalls.Clear();
            switch (m_Mode)
            {
                case Mode.Info:
                    m_Panel.SetContent(e.Title, e.Body);
                    m_Panel.SetFigure(e.FigureIcon, e.FigureValue, e.FigureCaption);
                    if (!string.IsNullOrEmpty(e.Statement)) Add("Quiz", false, () => { m_Mode = Mode.Question; Show(); });
                    if (!string.IsNullOrEmpty(e.Video) && m_Media != null)
                        Add(m_ShowingVideo ? "Revoir la maquette" : "Gizeh aujourd'hui", false, ToggleVideo);
                    break;
                case Mode.Question:
                    m_Panel.SetContent("Quiz : vrai ou faux ?", "« " + e.Statement + " »");
                    m_Panel.SetFigure(null, "", "");
                    Add("Vrai", true, () => Answer(true));
                    Add("Faux", true, () => Answer(false));
                    break;
                case Mode.Answer:
                    m_Panel.SetContent(m_AnsweredRight ? "Bien vu !" : "Eh non…",
                        (e.StatementIsTrue ? "C'est vrai. " : "C'est faux. ") + e.Explanation);
                    m_Panel.SetFigure(null, "", "");
                    Add("Retour à la fiche", false, () => { m_Mode = Mode.Info; Show(); });
                    break;
            }
            m_Panel.SetSubtitle(e.Subtitle);
            if (e.HeaderIcon != null) m_Panel.SetHeaderIcon(e.HeaderIcon);
            if (m_ShowingVideo && m_Media != null)
            {
                m_Panel.SetPicture(m_Media.Texture);
                m_Panel.SetCaption(e.VideoCredit ?? "");
            }
            else
            {
                m_Panel.SetPicture(e.Picture);
                m_Panel.SetCaption(m_VideoMissing ? "Vidéo absente : StreamingAssets/" + e.Video : "");
            }
            if (Touring)
            {
                bool last = m_TourStep >= m_Tour.Length - 1;
                Add(last ? "Terminer" : "Suivant  ›", m_Mode == Mode.Info, () => { if (last) StopTour(true); else Step(m_TourStep + 1); });
                if (!last) Add("Quitter", false, () => StopTour(true));
            }
            m_Panel.SetActions(m_Actions);
        }

        void Add(string label, bool primary, Action call)
        {
            m_Actions.Add(new MRPanel.Entry { Label = label, Primary = primary });
            m_ActionCalls.Add(call);
        }

        void OnAction(int index)
        {
            if (index >= 0 && index < m_ActionCalls.Count) m_ActionCalls[index]?.Invoke();
        }

        void Answer(bool saidTrue)
        {
            m_AnsweredRight = saidTrue == m_Open.StatementIsTrue;
            m_Mode = Mode.Answer;
            Show();
        }

        bool m_VideoMissing;

        void ToggleVideo()
        {
            if (m_ShowingVideo) { StopVideo(); Show(); return; }
            m_VideoMissing = !m_Media.Load(null, m_Open.Video, 0);
            if (!m_VideoMissing)
            {
                m_ShowingVideo = true;
                m_Media.SetPlaying(true, m_VideoVolume);
            }
            Show();
        }

        void StopVideo()
        {
            m_ShowingVideo = false;
            m_VideoMissing = false;
            m_Media?.Stop();
        }

        void Close()
        {
            StopVideo();
            m_Open = null;
            if (m_Card != null) m_Card.SetActive(false);
            if (m_Line != null) m_Line.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ visite guidée

        void StartTour()
        {
            if (m_Tour.Length == 0) return;
            m_ThemeBeforeTour = Touring ? m_ThemeBeforeTour : m_Theme;
            m_Theme = -1;
            Step(0);
        }

        void Step(int i)
        {
            m_TourStep = i;
            var poi = m_Tour[i];
            if (m_Zoom != null) m_Zoom.FocusOnPin(poi.transform, m_TourZoom);
            var e = Find(poi);
            if (e != null) Open(e);
        }

        void StopTour(bool resetView)
        {
            m_TourStep = -1;
            m_Theme = m_ThemeBeforeTour;
            if (m_Themes != null) m_Themes.SetActive(m_Theme);
            if (resetView && m_Zoom != null) m_Zoom.ResetView();
            Close();
        }

        void LateUpdate()
        {
            // le POI de la fiche a disparu (filtre, ou sorti de la zone zoomée) : la fiche se ferme avec lui
            // (pendant la visite, la carte glisse vers le POI : on lui laisse le temps d'arriver)
            if (!Touring && m_Open != null && (m_Open.Poi == null || !m_Open.Poi.gameObject.activeInHierarchy)) Close();
        }

        static int ParseI(string s, int fallback = 0) => int.TryParse(s, out var v) ? v : fallback;
    }
}
