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
            public Animator Animator;
            public bool HasTalk;
            public string Aimed;
            public bool Shown;          // voulu visible (l'objet reste actif pendant le fondu de sortie)
            public float Fade = -1f;    // 0 = effacé, 1 = visible ; -1 = pas encore posé
            public Renderer[] Renderers;
            public bool ClipSet;
            public bool PoseSaved;
            public Vector3 HomePosition;
            public Quaternion HomeRotation;
        }

        static readonly int FadeId = Shader.PropertyToID("_Fade");
        static readonly int IgnoreClipId = Shader.PropertyToID("_IgnoreBoardClip");
        readonly MaterialPropertyBlock m_Block = new MaterialPropertyBlock();

        /// <summary>
        /// Paramètre booléen de l'Animator du guide tenu vrai pendant qu'il dit une réplique (ex. « Talk » d'<c>AC_Figurant</c>
        /// → <c>IdleTalk</c>). Vide, ou absent du controller : aucun changement.
        /// </summary>
        public string TalkParameter = "Talk";

        /// <summary>Durée du fondu d'apparition / d'effacement d'un guide (secondes, 0 = immédiat).</summary>
        public float FadeSeconds = 0.6f;

        /// <summary>Un casque à moins de cette distance (m, au sol) du guide le rend légèrement transparent (0 = jamais).</summary>
        public float NearDistance = 0.7f;

        /// <summary>Opacité du guide quand un casque est trop près (il ne se fait pas traverser).</summary>
        public float NearFade = 0.45f;

        readonly ContentRuntime m_Runtime;

        /// <summary>
        /// Réplique sans voix (guide sans haut-parleur, ou piste absente) : joue un son de remplacement à l'ancrage du guide
        /// (« voix off pas encore disponible ») puis appelle la suite. Null : la réplique compte comme dite, en silence.
        /// </summary>
        public Action<Transform, Action> Placeholder;
        public Action StopPlaceholder;

        /// <summary>
        /// Bulle de dialogue (une seule : un guide parle à la fois) ; null = pas de bulle. Son texte est celui de la clé de
        /// la réplique dans la table de textes du contenu (<see cref="LineText"/>) ; une réplique sans texte n'en montre pas.
        /// </summary>
        public GuideBubble Bubble;

        /// <summary>Texte traduit d'une réplique (identifiant = clé), vide s'il n'y en a pas.</summary>
        public Func<string, string> LineText;

        /// <summary>
        /// Plateau (son centre). Posé : un guide qui apparaît du côté où se tient le casque, entre lui et la maquette, passe
        /// de l'autre côté de la table (symétrique par rapport au centre) ; il ne cache plus le plateau ni sa bulle.
        /// </summary>
        public Transform Board;

        /// <summary>Un guide parle et sa réplique est écrite dans la bulle.</summary>
        public bool WritesInBubble => m_Playing != null && m_Written;

        bool m_Written;
        IContentSpeakerClock m_Clock;
        bool m_HeardVoice;
        float m_Progress;
        float m_LineStartTime, m_SilentEnd = -1f;
        Action m_SilentEnded;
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
                m_Guides[e.Id] = new Guide { Entity = e, Anchor = anchor, Speaker = speaker, Pointer = anchor.GetComponentInChildren<GuidePointer>(true),
                                             Animator = anchor.GetComponentInChildren<Animator>(true) };
            }
            if (m_Guides.Count == 0) return;
            Refresh();
            m_Runtime.Changed += OnChanged;
        }

        bool m_Dirty, m_FromStart;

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
            // Une réplique demandée pendant que son guide était caché par autre chose (plongée) : elle part quand il revient.
            if (!m_Dirty && m_Playing == null && m_Guides.TryGetValue(m_Runtime.State.Get(ContentKeys.Speaker) ?? "", out var waiting)
                && waiting.Shown && waiting.Anchor.gameObject.activeInHierarchy && !string.IsNullOrEmpty(m_Runtime.State.Get(ContentKeys.Line)))
                m_Dirty = m_FromStart = true;   // de son début : personne ne l'a entendue
            if (m_Dirty)
            {
                m_Dirty = false;
                Refresh();
            }
            foreach (var g in m_Guides.Values) StepFade(g);
            StepBubble();
        }

        // Le texte de la bulle suit la voix (temps lu / durée) ; sans voix, la durée estimée d'après sa longueur.
        void StepBubble()
        {
            if (m_SilentEnd >= 0f && Time.time >= m_SilentEnd)
            {
                m_SilentEnd = -1f;
                var ended = m_SilentEnded;
                m_SilentEnded = null;
                ended?.Invoke();
            }
            if (Bubble == null || m_Playing == null) return;
            float progress;
            if (m_Clock != null && m_Clock.IsSpeaking && m_Clock.LineLength > 0f)
            {
                progress = m_Clock.LineTime / m_Clock.LineLength;
                m_HeardVoice = true;
            }
            else if (m_HeardVoice) progress = 1f;   // voix finie (pause avant la suite) : tout le texte
            else if (m_Clock != null && m_SilentEnd < 0f) progress = 0f;   // voix pas encore partie
            else progress = Bubble.SilentSeconds > 0f ? (Time.time - m_LineStartTime) / Bubble.SilentSeconds : 1f;
            m_Progress = Math.Max(m_Progress, progress);   // le texte n'efface jamais un mot déjà montré
            progress = m_Progress;
            Bubble.Show(progress);
        }

        bool Near(Guide g)
        {
            if (NearDistance <= 0f || !g.Anchor.gameObject.activeInHierarchy) return false;
            var cam = Camera.main;
            if (cam == null) return false;
            var d = cam.transform.position - g.Anchor.position;
            d.y = 0f;
            return d.sqrMagnitude < NearDistance * NearDistance;
        }

        // Fondu : le guide apparaît et s'efface (propriété _Fade du shader, tramage), puis l'objet est éteint.
        void StepFade(Guide g)
        {
            var goal = g.Shown ? (Near(g) ? NearFade : 1f) : 0f;
            if (g.Fade == goal && g.ClipSet) return;
            g.ClipSet = true;
            if (g.Fade < 0f) g.Fade = goal;   // premier passage : état posé sans fondu
            else g.Fade = FadeSeconds <= 0f ? goal : Mathf.MoveTowards(g.Fade, goal, Time.deltaTime / FadeSeconds);
            if (g.Shown && !g.Anchor.gameObject.activeSelf) g.Anchor.gameObject.SetActive(true);
            g.Renderers ??= g.Anchor.GetComponentsInChildren<Renderer>(true);
            foreach (var r in g.Renderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(m_Block);
                m_Block.SetFloat(FadeId, g.Fade);
                // Un guide se tient autour de la table : jamais découpé par la fenêtre du zoom (sinon son corps
                // disparaît et seule sa main tendue vers la zone reste). Par rendu, pas par matériau : les figurants de
                // la maquette partagent souvent ses matériaux et, eux, doivent rester découpés.
                m_Block.SetFloat(IgnoreClipId, 1f);
                r.SetPropertyBlock(m_Block);
            }
            if (!g.Shown && g.Fade <= 0f && g.Anchor.gameObject.activeSelf) g.Anchor.gameObject.SetActive(false);
        }

        // Le guide reprend sa place d'origine, ou la place symétrique de l'autre côté de la table si l'origine est entre le
        // casque et le plateau. Seulement à l'apparition : il ne saute jamais pendant qu'on le regarde.
        void PlaceAwayFromViewer(Guide g)
        {
            var cam = Camera.main;
            if (Board == null || cam == null || g.Anchor == null) return;

            if (!g.PoseSaved)
            {
                g.HomePosition = g.Anchor.localPosition;
                g.HomeRotation = g.Anchor.localRotation;
                g.PoseSaved = true;
            }
            g.Anchor.localPosition = g.HomePosition;
            g.Anchor.localRotation = g.HomeRotation;
            var center = Board.position;
            var toGuide = Vector3.ProjectOnPlane(g.Anchor.position - center, Board.up);
            var toViewer = Vector3.ProjectOnPlane(cam.transform.position - center, Board.up);
            if (toGuide.sqrMagnitude < 1e-4f || toViewer.sqrMagnitude < 1e-4f) return;
            var angle = Vector3.Angle(toGuide, toViewer);
            // Voix seule (aucun personnage) : son ancrage porte le sous-titre, qui se lit de près. C'est l'inverse d'un
            // guide : il vient du côté du casque.
            if (g.Anchor.GetComponentInChildren<Renderer>(true) == null)
            {
                if (angle <= 90f) return;
            }
            // Plus de 60° d'écart avec la direction du casque : il est déjà sur le côté ou en face.
            else if (angle > 60f) return;
            var mirrored = center - toGuide + Vector3.Project(g.Anchor.position - center, Board.up);
            g.Anchor.position = mirrored;
            g.Anchor.rotation = Quaternion.AngleAxis(180f, Board.up) * g.Anchor.rotation;
        }

        void Refresh()
        {
            var state = m_Runtime.State;
            foreach (var g in m_Guides.Values)
            {
                var show = GuideSpec.IsVisible(g.Entity, state);
                if (show && !g.Shown) PlaceAwayFromViewer(g);
                g.Shown = show;
                if (show && !g.Anchor.gameObject.activeSelf) g.Anchor.gameObject.SetActive(true);
                if (g.Fade < 0f) StepFade(g);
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
            if (speaker != null && (!speaker.Shown || !speaker.Anchor.gameObject.activeInHierarchy)) speaker = null;   // caché par hide : se tait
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
            var talking = speaker;
            SetTalking(talking, true);
            void Ended()
            {
                SetTalking(talking, false);
                Bubble?.Hide();
                m_Runtime.LineEnded(entity, line);
            }
            var offset = m_FromStart ? 0f : Math.Max(0, state.NowMs - ContentNumbers.Long(start)) / 1000f;
            m_FromStart = false;
            var text = Bubble != null && LineText != null && GuideSpec.HasBubble(speaker.Entity) ? LineText(line) : null;
            m_Written = !string.IsNullOrWhiteSpace(text);
            if (Bubble != null)
            {
                Bubble.Follow(speaker.Anchor);
                var name = GuideSpec.Name(speaker.Entity);
                if (!string.IsNullOrEmpty(name) && LineText != null)
                {
                    var translated = LineText(name);
                    if (!string.IsNullOrEmpty(translated)) name = translated;
                }
                Bubble.Say(text, name);
            }
            m_LineStartTime = Time.time - offset;
            m_HeardVoice = false;
            m_Progress = 0f;
            m_Clock = speaker.Speaker as IContentSpeakerClock;
            if (speaker.Speaker == null || !speaker.Speaker.HasLine(line))
            {
                if (speaker.Speaker != null) MRKitLog.Warn($"Content : le guide « {entity} » n'a pas la réplique « {line} ».");
                m_Clock = null;
                if (!string.IsNullOrWhiteSpace(text))
                {
                    // Réplique écrite mais pas encore enregistrée : la bulle la montre le temps de la lire.
                    m_SilentEnded = Ended;
                    m_SilentEnd = m_LineStartTime + Bubble.SilentSeconds + Bubble.HoldAfter;
                }
                else if (Placeholder != null) Placeholder(speaker.Anchor, Ended);   // voix de remplacement, puis la suite
                else Ended();   // rien à dire : le scénario passe à la suite
                return;
            }
            speaker.Speaker.Play(line, offset < 0.25f ? 0f : offset, Ended);
        }

        // Le guide joue l'animation de parole le temps de sa réplique (voix ou son de remplacement).
        void SetTalking(Guide g, bool on)
        {
            if (g?.Animator == null || string.IsNullOrEmpty(TalkParameter)) return;
            if (!g.Animator.isActiveAndEnabled || g.Animator.runtimeAnimatorController == null) return;
            if (!g.HasTalk)
            {
                foreach (var p in g.Animator.parameters)
                    if (p.name == TalkParameter && p.type == AnimatorControllerParameterType.Bool) g.HasTalk = true;
                if (!g.HasTalk) return;
            }
            g.Animator.SetBool(TalkParameter, on);
        }

        void StopPlaying()
        {
            SetTalking(m_Playing, false);
            m_Playing?.Speaker?.Stop();
            StopPlaceholder?.Invoke();
            Bubble?.Hide();
            m_SilentEnd = -1f;
            m_SilentEnded = null;
            m_Clock = null;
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
