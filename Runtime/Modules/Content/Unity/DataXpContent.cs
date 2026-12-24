using System.Collections.Generic;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using Evaveo.MRKit.Flow;
using Evaveo.MRKit.UI;
using UnityEngine;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Point d'entrée d'une XP en données (spec <c>docs/kit/spec-xp-data.md</c>) : à brancher sur l'<c>XpBootstrap</c>
    /// à la place d'un contenu codé. Lit le <c>content.json</c> du module Content de la fiche, résout les ancrages dans
    /// la maquette, fait tourner le scénario sur le casque qui a la main et enregistre <see cref="ContentRuntime"/>
    /// pour les systèmes d'affichage. Hôte : refuse toute clé du contenu venant d'un participant.
    /// </summary>
    public sealed class DataXpContent : MonoBehaviour, IXpContent, IXpRequestValidator
    {
        [Header("Points")]
        [Tooltip("Point posé à l'ancrage d'une entité qui n'en a pas dans la maquette (PF_PoiPoint du Kit).")]
        [SerializeField] GameObject m_PointPrefab;

        [Header("Fiche")]
        [Tooltip("La fiche d'étape (PF_MRStepPanel du Kit, ou une variante thémée), posée dans la scène, cachée au départ.")]
        [SerializeField] MRStepPanel m_Panel;
        [Tooltip("Trait entre le point et la fiche (facultatif).")]
        [SerializeField] MRLeaderLine m_Leader;
        [Tooltip("Décalage de la fiche depuis le point (m) : x vers le côté libre, y vers le haut.")]
        [SerializeField] Vector2 m_PanelOffset = new Vector2(0.24f, 0.18f);
        [Tooltip("Zone zoomée : hauteur de la fiche au-dessus du centre du plateau (m).")]
        [SerializeField] float m_ZoomedPanelLift = 0.35f;
        [Tooltip("Zone zoomée : recul de la fiche vers le fond du plateau (m).")]
        [SerializeField] float m_ZoomedPanelBack = 0.45f;
        [Tooltip("Quiz : hauteur du centre du quiz au-dessus du centre du plateau (m) ; il flotte au milieu de la table.")]
        [SerializeField] float m_QuizLift = 0.42f;

        [Header("Carte (accueil, fin)")]
        [Tooltip("Place de la carte sur écran (PC, navigateur ; téléphone en paysage si « propre au téléphone »). La fiche " +
                 "d'étape et la barre de contrôle, posées dans la scène, portent la leur (composant MRPanelLayout).")]
        [SerializeField] MRPanelLayoutData m_CardOnScreen = new(MRScreenPlacement.At(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.55f, 0.7f)));

        [Header("Panneau de contrôle")]
        [Tooltip("Barre du panneau de contrôle (MRTabBar). Vide : celle que le contenu désigne dans la maquette (controlPanel.bar).")]
        [SerializeField] MRTabBar m_ControlBar;

        [Header("Zoom")]
        [Tooltip("Chaque niveau de zoom au-delà du premier multiplie l'échelle par ce pas.")]
        [SerializeField, Range(1.05f, 3f)] float m_ZoomStep = 1.5f;

        [Header("Médias")]
        [Tooltip("Lecteur de la vidéo d'étape (vide : ajouté sur cet objet).")]
        [SerializeField] UnityEngine.Video.VideoPlayer m_VideoPlayer;
        [Tooltip("Son de la vidéo d'étape (vide : ajouté sur cet objet).")]
        [SerializeField] AudioSource m_VideoAudio;
        [Tooltip("Voix off (vide : ajoutée sur un enfant de cet objet).")]
        [SerializeField] AudioSource m_VoiceSource;
        [Tooltip("Un pas qui liste ses « points » ne montre qu'eux (fil rouge). Décoché : tous les points restent affichés " +
                 "(les points du pas servent alors seulement à la mise en avant et à « done »).")]
        [SerializeField] bool m_StepPointsOnly = true;
        [Tooltip("Réplique sans voix enregistrée : ce son est joué à la place, à l'ancrage du guide (ex. « Cette voix off n'est pas " +
                 "disponible »). Vide : la réplique passe en silence.")]
        [SerializeField] AudioClip m_MissingLineClip;
        [Tooltip("Fondu d'apparition / d'effacement des guides (secondes, 0 = immédiat). Leurs matériaux doivent avoir _Fade (shader Aquarelle).")]
        [SerializeField, Min(0f)] float m_GuideFadeSeconds = 0.6f;
        [Tooltip("Bulle de dialogue au-dessus du guide qui parle : texte de la réplique (clé = identifiant de la réplique dans la table de textes du contenu), au rythme de la voix. Réglages : prefab Resources/PF_GuideBubble du Kit, ou un GuideBubble ici.")]
        [SerializeField] bool m_GuideBubbles = true;
        [Tooltip("Bulle à utiliser (vide : celle du Kit, Resources/PF_GuideBubble).")]
        [SerializeField] GuideBubble m_GuideBubble;
        [Tooltip("Consignes et réponses dans la bulle, au-dessus de la table, en plus de la barre (boutons « bubble » du contenu) ; toucher la bulle passe la fin d'une réplique.")]
        [SerializeField] bool m_BubblePrompts = true;
        [Tooltip("Une consigne sans réponse à toucher s'efface de la bulle après ce délai (s).")]
        [SerializeField, Min(2f)] float m_BubbleHintSeconds = 10f;
        [Tooltip("Lecteur 360 du Kit (objet « Video 360 » de la scène). Vide : pas de vidéo 360.")]
        [SerializeField] Evaveo.MRKit.Video360.MRVideo360Player m_Video360;
        [Tooltip("Cacher la maquette pendant une vidéo 360.")]
        [SerializeField] bool m_HideBoardDuring360 = true;
        [Tooltip("Écart (s) au-delà duquel un casque se recale sur la position partagée.")]
        [SerializeField, Range(0.1f, 3f)] float m_SyncTolerance = 0.6f;
        [Tooltip("Volume du son de la vidéo tant qu'il y a une voix off (fraction).")]
        [SerializeField, Range(0f, 1f)] float m_VideoDuck = 0.02f;
        [SerializeField, Range(0f, 1f)] float m_Volume = 1f;

        XpContext m_Ctx;
        ContentPoiView m_Points;
        ContentPanelView m_PanelView;
        ContentMediaView m_MediaView;
        ContentFocusView m_FocusView;
        ContentStateView m_StateView;
        ContentCardView m_CardView;
        ContentTouchView m_TouchView;
        ContentGuideView m_GuideView;
        GuideBubble m_OwnBubble;
        ContentPromptView m_PromptView;
        readonly List<ContentControlView> m_ControlViews = new List<ContentControlView>();
        XpContextContentState m_Shared;
        ScenarioRunner m_Runner;
        bool m_Begun;
        Evaveo.MRKit.Core.Modules.IPointSelection m_PointSource;
        readonly HashSet<string> m_Attention = new HashSet<string>();
        bool m_AttentionDirty = true;

        /// <summary>Le contenu en cours ; null avant <see cref="Begin"/> ou si le contenu est illisible.</summary>
        public ContentRuntime Runtime { get; private set; }

        public void Begin(XpContext ctx)
        {
            m_Ctx = ctx;
            var config = ctx.Definition != null ? ctx.Definition.GetModule<ContentConfig>() : null;
            if (config == null || config.Content == null)
            {
                MRKitLog.Error("Content : la fiche n'a pas de module Content avec un fichier de contenu.");
                return;
            }
            var load = ContentLoader.Load(config.Content.text);
            foreach (var p in load.Problems) MRKitLog.Warn("Content : " + p);
            if (load.Document == null) return;
            var doc = load.Document;

            var missing = new List<string>();
            var anchors = ContentRuntime.ResolveAnchors(doc, ctx.Board, missing);
            foreach (var m in missing) MRKitLog.Warn("Content : ancrage introuvable dans la maquette : " + m);

            m_Shared = new XpContextContentState(ctx);
            var router = new ContentStateRouter(m_Shared);
            router.Track(m_Shared.Keys);
            m_Runner = new ScenarioRunner(doc, router, Role);
            m_Runner.Problem += p => MRKitLog.Warn("Content : " + p);
            Runtime = new ContentRuntime(doc, router, m_Runner, () => ContentAuthority.CanAct(IsPresenter, router.IsFree), anchors);
            if (ctx.Services != null && !ctx.Services.TryGet<ContentRuntime>(out _)) ctx.Services.Register(Runtime);
            // Sans présentateur (ou participants qui agissent) : les gestes d'un participant partent à l'hôte.
            Runtime.Forward = line => ParticipantsAct && m_Ctx != null && m_Ctx.SendLine(line);
            ctx.RouteExtra((peer, line) =>
            {
                if (Runtime == null || !ContentGestures.TryDecode(line, out _, out _, out _)) return false;
                if (ParticipantsAct) Runtime.ApplyGesture(line);   // sinon : présentateur, le participant regarde
                return true;
            });
            HookPointSource();
            Runtime.Changed += OnRuntimeChanged;

            var texts = new ContentTexts(string.IsNullOrEmpty(doc.Texts) ? ctx.Definition.Id : doc.Texts);
            var viewProblems = new List<string>();
            m_Points = new ContentPoiView(Runtime, m_PointPrefab, ctx.Definition.Primary, texts, Role, viewProblems);
            if (m_Panel != null)
                m_PanelView = new ContentPanelView(Runtime, texts, m_Points, m_Panel, m_Leader,
                    new ContentPanelView.Layout
                    {
                        AnchorOffset = m_PanelOffset, Board = ctx.Board, ZoomedLift = m_ZoomedPanelLift, ZoomedBack = m_ZoomedPanelBack, QuizLift = m_QuizLift,
                    });
            m_StateView = new ContentStateView(Runtime, ctx.Board, viewProblems);
            m_TouchView = new ContentTouchView(Runtime);
            m_GuideView = new ContentGuideView(Runtime, viewProblems) { FadeSeconds = m_GuideFadeSeconds, Board = ctx.Board };
            if (m_MissingLineClip != null)
            {
                m_GuideView.Placeholder = PlayMissingLine;
                m_GuideView.StopPlaceholder = StopMissingLine;
            }
            if (m_GuideBubbles)
            {
                var bubble = m_GuideBubble;
                if (bubble == null)
                {
                    var prefab = Resources.Load<GuideBubble>("PF_GuideBubble");
                    if (prefab != null) bubble = m_OwnBubble = Instantiate(prefab, transform);
                    else MRKitLog.Warn("Content : prefab Resources/PF_GuideBubble absent du Kit, guides sans bulle.");
                }
                if (bubble != null) bubble.TableCenter = ctx.Board;
                m_GuideView.Bubble = bubble;
                m_GuideView.LineText = line => texts.Get(line, "");
                if (bubble != null && m_BubblePrompts && doc.ControlPanels.Count > 0)
                    m_PromptView = new ContentPromptView(Runtime, doc.ControlPanels[0], texts, bubble, () => IsPresenter || !Led,
                        () => Runtime.CanAct || ParticipantsAct, Role, () => m_GuideView != null && m_GuideView.WritesInBubble) { HintSeconds = m_BubbleHintSeconds };
            }
            m_CardView = new ContentCardView(Runtime, texts, transform, ctx.Definition != null ? ctx.Definition.Theme : null);
            if (m_CardView.Card != null) MRPanelLayout.Apply(m_CardView.Card, m_CardOnScreen);
            // Panneaux au thème de la fiche.
            var theme = ctx.Definition != null ? ctx.Definition.Theme : null;
            if (theme != null && m_Panel != null) MRThemes.Apply(MRGrabbablePanel.RootOf(m_Panel).gameObject, theme);
            for (var i = 0; i < doc.ControlPanels.Count; i++)
            {
                var controls = doc.ControlPanels[i];
                var bar = i == 0 ? m_ControlBar : null;
                if (bar == null && !string.IsNullOrEmpty(controls.Bar) && ctx.Board != null)
                {
                    var t = ctx.Board.Find(controls.Bar);
                    bar = t != null ? t.GetComponentInChildren<MRTabBar>(true) : null;
                    if (bar == null) viewProblems.Add($"controlPanel : barre « {controls.Bar} » introuvable dans la maquette.");
                }
                if (bar != null && theme != null) MRThemes.Apply(bar.gameObject, theme);
                m_ControlViews.Add(new ContentControlView(Runtime, controls, bar, texts, () => IsPresenter || !Led, Role));
            }
            foreach (var p in viewProblems) MRKitLog.Warn("Content : " + p);
            var zoom = ctx.Board != null ? ctx.Board.GetComponentInChildren<IBoardFocus>(true) : null;
            m_FocusView = new ContentFocusView(Runtime, zoom, m_ZoomStep, ctx.Board);
            if (m_PanelView != null) m_PanelView.HasZoom = m_FocusView.HasZoom;
            m_MediaView = new ContentMediaView(Runtime, m_PanelView, new ContentMediaView.Settings
            {
                Player = m_VideoPlayer != null ? m_VideoPlayer : GetOrAdd<UnityEngine.Video.VideoPlayer>(gameObject),
                VideoAudio = m_VideoAudio != null ? m_VideoAudio : GetOrAdd<AudioSource>(gameObject),
                VoiceSource = m_VoiceSource != null ? m_VoiceSource : GetOrAdd<AudioSource>(VoiceHolder()),
                Video360 = m_Video360,
                HideDuring360 = m_HideBoardDuring360 && ctx.Board != null ? ctx.Board.gameObject : null,
                Tolerance = m_SyncTolerance,
                Duck = m_VideoDuck,
                Volume = m_Volume,
            });
            foreach (var v in m_ControlViews)
            {
                // Couper le son = tout le son de ce casque (voix des guides, ambiance, vidéos), pas seulement les vidéos.
                v.Muted = () => AudioListener.volume <= 0f;
                v.SetMuted = muted =>
                {
                    AudioListener.volume = muted ? 0f : 1f;
                    if (m_MediaView != null) m_MediaView.Muted = muted;
                };
            }

            ctx.RoleChanged += OnRoleChanged;
            StartIfPresenter();
        }

        /// <summary>
        /// Rôle pour les conditions (<c>role</c>) et les boutons : sans présentateur, chaque casque est traité comme
        /// présentateur (boutons, points) ; ses gestes passent par l'hôte quand il n'a pas la main.
        /// </summary>
        string Role() => IsPresenter || !Led ? "presenter" : "guest";

        /// <summary>Un présentateur mène la séance (clé <see cref="ContentKeys.Lead"/>, écrite par l'hôte).</summary>
        bool Led => m_Shared != null && m_Shared.Get(ContentKeys.Lead) == "1";

        /// <summary>Les gestes des participants comptent : sans présentateur, ou contenu <c>"participants": "act"</c>.</summary>
        bool ParticipantsAct => !Led || (Runtime != null && Runtime.Document.ParticipantsAct);

        /// <summary>Hôte ou seul : publie si un présentateur mène (il a choisi ce rôle).</summary>
        void PublishLead()
        {
            if (m_Shared == null || m_Ctx == null || m_Ctx.IsParticipant) return;
            var lead = m_Ctx.ChosePresenter ? "1" : "0";
            if (m_Shared.Get(ContentKeys.Lead) != lead) m_Shared.Set(ContentKeys.Lead, lead);
        }

        /// <summary>Points d'un autre module (visite Plateau 3D) : un point ouvert = <c>select</c> de l'entité du même id.</summary>
        void HookPointSource()
        {
            if (m_PointSource != null || m_Ctx?.Services == null) return;
            if (!m_Ctx.Services.TryGet(out m_PointSource)) return;
            m_PointSource.PointSelected += OnPointSelected;
        }

        /// <summary>Maquette sans zoom à elle : celui d'un autre module (visite Plateau 3D) sert à l'action <c>focus</c>.</summary>
        void HookFocus()
        {
            if (m_FocusView == null || m_FocusView.HasZoom || m_Ctx?.Services == null) return;
            if (m_Ctx.Services.TryGet<IBoardFocus>(out var focus)) m_FocusView.Bind(focus);
        }

        /// <summary>
        /// Points qui attirent l'œil (à voir dans le pas, désignés par un guide) : effet posé sur les points du contenu
        /// et sur ceux d'un autre module (<c>IPointAttention</c>, la visite Plateau 3D).
        /// </summary>
        void UpdateAttention()
        {
            m_AttentionDirty = false;
            var now = ScenarioRunner.AttentionPoints(Runtime.Document, Runtime.State);
            // Fil rouge : un pas qui a des points à voir ne montre qu'eux (module qui sait filtrer, ex. la visite Plateau 3D).
            if (m_Ctx.Services.TryGet<Evaveo.MRKit.Core.Modules.IPointFilter>(out var filter))
            {
                var step = Runtime.Document.Scenario.FindStep(Runtime.State.Get(ContentKeys.Step));
                var shown = ContentKeys.PointsNow(step, Runtime.State);
                var revealed = !string.IsNullOrWhiteSpace(Runtime.State.Get(ContentKeys.ShownPoints));
                filter.ShowOnly((m_StepPointsOnly || revealed) && shown != null ? new List<string>(shown) : null);
            }
            m_Ctx.Services.TryGet<Evaveo.MRKit.Core.Modules.IPointAttention>(out var other);
            foreach (var id in m_Attention)
                if (!now.Contains(id)) { other?.SetAttention(id, false); m_Points?.SetAttention(id, false); }
            foreach (var id in now)
                if (!m_Attention.Contains(id)) { other?.SetAttention(id, true); m_Points?.SetAttention(id, true); }
            m_Attention.Clear();
            m_Attention.UnionWith(now);
            if (other == null) m_AttentionDirty = now.Count > 0;   // la visite n'est pas encore là : réessayer
        }

        void OnRuntimeChanged(string key, string value)
        {
            if (key == ContentKeys.Step || key == ContentKeys.Seen || key == ContentKeys.ShownPoints || key.StartsWith(ContentKeys.Pointing(string.Empty)))
                m_AttentionDirty = true;
            // Nouveau pas : le point resté ouvert (fenêtre, zoom) se ferme, on repart de la vue d'ensemble.
            // closePanel aussi : retour à la vue d'ensemble pour montrer le point suivant.
            if ((key == ContentKeys.Step || key == ContentKeys.Closed) && m_Ctx?.Services != null
                && m_Ctx.Services.TryGet<Evaveo.MRKit.Core.Modules.IPointFilter>(out var points))
                points.CloseOpen();
        }

        void OnPointSelected(string id)
        {
            if (Runtime != null && Runtime.Has(id)) Runtime.Select(id);
        }

        AudioSource m_MissingSource;
        System.Action m_MissingEnded;

        void PlayMissingLine(Transform at, System.Action ended)
        {
            if (m_MissingSource == null)
            {
                var holder = new GameObject("Voix manquante");
                holder.transform.SetParent(transform, false);
                m_MissingSource = holder.AddComponent<AudioSource>();
                m_MissingSource.playOnAwake = false;
                m_MissingSource.spatialBlend = 1f;
                m_MissingSource.dopplerLevel = 0f;
                m_MissingSource.minDistance = 0.5f;
            }
            m_MissingSource.transform.position = at != null ? at.position : transform.position;
            m_MissingSource.volume = m_Volume;
            m_MissingSource.clip = m_MissingLineClip;
            m_MissingSource.Play();
            m_MissingEnded = ended;
        }

        void StopMissingLine()
        {
            m_MissingEnded = null;
            if (m_MissingSource != null) m_MissingSource.Stop();
        }

        void Update()
        {
            if (Runtime == null) return;
            HookPointSource();
            HookFocus();
            Runtime.Tick();
            m_GuideView?.Tick();
            m_PromptView?.Tick();
            m_TouchView?.Tick();
            if (m_MissingEnded != null && m_MissingSource != null && !m_MissingSource.isPlaying)
            {
                var done = m_MissingEnded;
                m_MissingEnded = null;
                done();
            }
            if (m_AttentionDirty) UpdateAttention();
        }

        void LateUpdate()
        {
            m_MediaView?.Tick();
            m_PanelView?.Tick(Camera.main);
        }

        static T GetOrAdd<T>(GameObject go) where T : Component => go.TryGetComponent<T>(out var c) ? c : go.AddComponent<T>();

        /// <summary>La voix off a sa propre AudioSource (le son de la vidéo prend celle de cet objet).</summary>
        GameObject VoiceHolder()
        {
            var t = transform.Find("Voix off");
            if (t != null) return t.gameObject;
            var go = new GameObject("Voix off");
            go.transform.SetParent(transform, false);
            return go;
        }

        /// <summary>Hôte ou seul : c'est le présentateur.</summary>
        bool IsPresenter => m_Ctx != null && !m_Ctx.IsParticipant;

        void OnRoleChanged(NetRole role)
        {
            PublishLead();
            StartIfPresenter();
            m_Points?.Refresh();
            foreach (var v in m_ControlViews) v.Refresh();
        }

        /// <summary>Le présentateur pose les états de départ et joue le départ (une fois par session, cf. <see cref="ScenarioRunner.Begin"/>).</summary>
        void StartIfPresenter()
        {
            if (m_Begun || !IsPresenter) return;
            PublishLead();
            m_Begun = true;
            m_Runner.Begin();
        }

        public bool Validate(string key, string value) => ContentAuthority.AcceptFromParticipant(key, !ParticipantsAct);

        public void End()
        {
            if (m_Ctx != null) m_Ctx.RoleChanged -= OnRoleChanged;
            if (m_PointSource != null) m_PointSource.PointSelected -= OnPointSelected;
            m_PointSource = null;
            m_Ctx?.RouteExtra(null);
            AudioListener.volume = 1f;   // le son coupé ne survit pas à la sortie de l'XP (retour au Hub)
            foreach (var v in m_ControlViews) v.Dispose();
            m_ControlViews.Clear();
            m_StateView?.Dispose();
            m_StateView = null;
            m_CardView?.Dispose();
            m_CardView = null;
            m_TouchView?.Dispose();
            m_TouchView = null;
            m_PromptView?.Dispose();
            m_PromptView = null;
            m_GuideView?.Dispose();
            m_GuideView = null;
            if (m_OwnBubble != null) Destroy(m_OwnBubble.gameObject);
            m_OwnBubble = null;
            m_FocusView?.Dispose();
            m_FocusView = null;
            m_MediaView?.Dispose();
            m_MediaView = null;
            m_PanelView?.Dispose();
            m_PanelView = null;
            m_Points?.Dispose();
            m_Points = null;
            m_Shared?.Dispose();
            m_Shared = null;
            Runtime = null;
        }
    }
}
