using System;
using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;
using Evaveo.MRKit.UI;
using UnityEngine;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Système Panel + Quiz (spec §5) : une fiche (<see cref="MRStepPanel"/>) pour l'entité de <c>xp.panel</c>,
    /// accrochée à son point par un trait, tournée vers le regard, du côté libre ; laissée où l'utilisateur l'a posée
    /// une fois attrapée. Le quiz s'y affiche quand <c>xp.quiz</c> désigne la même entité ; **la réponse reste sur ce
    /// casque**, c'est le seul geste d'un invité. Boutons → <see cref="ContentRuntime.Button"/>.
    /// </summary>
    public sealed class ContentPanelView : IDisposable
    {
        /// <summary>Réglages d'accrochage, lus sur <see cref="DataXpContent"/>.</summary>
        public struct Layout
        {
            public Vector2 AnchorOffset;
            public Transform Board;
            /// <summary>Zone zoomée : hauteur de la fiche au-dessus du centre du plateau (m) et recul vers le fond (m).</summary>
            public float ZoomedLift;
            public float ZoomedBack;
            /// <summary>Quiz seul : hauteur de son bas au-dessus du centre du plateau (m) ; il flotte au milieu de la table.</summary>
            public float QuizLift;
        }

        readonly ContentRuntime m_Runtime;
        readonly ContentTexts m_Texts;
        readonly ContentPoiView m_Points;
        readonly Layout m_Layout;
        readonly MRStepPanel m_Panel;
        readonly Transform m_Root;
        readonly MRLeaderLine m_Leader;
        readonly Vector3 m_BaseScale;
        readonly ContentAssets m_Assets = new ContentAssets();

        string m_Entity;
        PanelSpec m_Spec;
        QuizSpec m_Quiz;
        bool m_QuizShown;
        int m_Answer = -1;
        readonly List<string> m_ButtonIds = new List<string>();
        Texture m_MediaTexture;
        string m_PlacedFocus;
        bool m_Placed;
        bool m_PlacedCentered;
        Vector3 m_PlacedPosition;
        Quaternion m_PlacedRotation;
        Vector3 m_PlacedAnchor;

        public ContentPanelView(ContentRuntime runtime, ContentTexts texts, ContentPoiView points, MRStepPanel panel,
            MRLeaderLine leader, Layout layout)
        {
            m_Runtime = runtime;
            m_Texts = texts;
            m_Points = points;
            m_Panel = panel;
            m_Leader = leader;
            m_Layout = layout;
            m_Root = MRGrabbablePanel.RootOf(panel);
            m_BaseScale = m_Root.localScale;
            m_Panel.ActionClicked += OnAction;
            m_Panel.AnswerClicked += OnAnswer;
            m_Runtime.Changed += OnChanged;
            TextSources.Changed += Build;
            Apply();
        }

        /// <summary>Rendu du média de la fiche (vidéo d'étape), null = pas d'image.</summary>
        public void SetMediaTexture(Texture texture)
        {
            m_MediaTexture = texture;
            if (m_Spec != null && !m_QuizShown) Build();
        }

        /// <summary>La maquette sait zoomer (sinon les boutons Zoom sont retirés).</summary>
        public bool HasZoom { get; set; } = true;

        /// <summary>L'entité dont la fiche est ouverte, null sinon.</summary>
        public string Entity => m_Entity;

        void OnChanged(string key, string value)
        {
            if (key == ContentKeys.Panel || key == ContentKeys.Quiz || key == ContentKeys.Playing || key == ContentKeys.Mode ||
                key == ContentKeys.Media)
                Apply();
        }

        void Apply()
        {
            if (m_Panel == null || m_Root == null) return;
            var entity = m_Runtime.State.Get(ContentKeys.Panel);
            var e = m_Runtime.Document.Find(entity);
            var spec = PanelSpec.Read(e);
            // Quiz ouvert seul (openQuiz d'une entité sans fiche) : la fiche le montre, question et réponses.
            if (spec == null)
            {
                var quizId = m_Runtime.State.Get(ContentKeys.Quiz);
                var q = m_Runtime.Document.Find(quizId);
                if (q != null && QuizSpec.Read(q) != null)
                {
                    entity = quizId;
                    e = q;
                    spec = PanelSpec.Read(q) ?? new PanelSpec { Title = "" };
                }
            }
            // Pendant une vidéo 360, la fiche s'efface (on est dans la vidéo).
            var media = MediaSpec.Read(m_Runtime.Document.Find(m_Runtime.State.Get(ContentKeys.Media)));
            if (spec == null || (media != null && media.Is360))
            {
                Close();
                return;
            }
            if (entity != m_Entity)
            {
                m_Entity = entity;
                m_Spec = spec;
                m_Quiz = QuizSpec.Read(e);
                m_Answer = -1;
                m_Placed = false;
                if (m_Root.TryGetComponent<MRGrabbablePanel>(out var grabbable)) grabbable.ForgetMove();
            }
            var quizShown = m_Quiz != null && m_Runtime.State.Get(ContentKeys.Quiz) == m_Entity;
            if (quizShown && !m_QuizShown) m_Answer = -1;   // chaque ouverture du quiz repart à zéro
            m_QuizShown = quizShown;
            if (!m_Root.gameObject.activeSelf) m_Root.gameObject.SetActive(true);
            Build();
        }

        void Close()
        {
            m_Entity = null;
            m_Spec = null;
            m_Quiz = null;
            m_QuizShown = false;
            if (m_Root.gameObject.activeSelf) m_Root.gameObject.SetActive(false);
            if (m_Leader != null) m_Leader.SetEnds(null, null);
        }

        void Build()
        {
            if (m_Panel == null)
            {
                Dispose();   // fiche détruite (sortie du Play)
                return;
            }
            if (m_Spec == null) return;
            m_Panel.SetContent(m_Texts.Get(m_Spec.Title), m_QuizShown ? m_Texts.Get(m_Quiz.Question) : m_Texts.Get(m_Spec.Body));
            m_Panel.SetSubtitle(m_Texts.Get(m_Spec.Subtitle));
            m_Panel.SetHeaderIcon(m_Assets.Texture(m_Spec.Icon, Build));
            var media = MediaSpec.Read(m_Runtime.Document.Find(m_Spec.Media));
            var playingHere = media != null && m_Runtime.State.Get(ContentKeys.Media) == m_Spec.Media;
            m_Panel.SetCaption(playingHere ? m_Texts.Get(media.Caption) : "");
            m_Panel.SetNote(m_Texts.Get(m_Spec.NoteTitle), m_Texts.Get(m_Spec.Note));
            if (m_QuizShown)
            {
                m_Panel.SetPicture(null);
                m_Panel.ShowQuiz(Answers(), m_Answer, m_Quiz.IsPoll ? m_Answer : m_Quiz.Right, m_Answer >= 0 ? Result() : "");
            }
            else
            {
                // Vidéo de la fiche en cours, sinon l'image de la fiche.
                m_Panel.SetPicture(m_MediaTexture != null && playingHere ? m_MediaTexture : m_Assets.Texture(m_Spec.Image, Build));
                var figures = new List<MRStepPanel.Figure>();
                foreach (var f in m_Spec.Figures)
                    figures.Add(new MRStepPanel.Figure { Value = f.Value, Label = m_Texts.Get(f.Label), Icon = m_Assets.Texture(f.Icon, Build) });
                m_Panel.ShowStep(figures);
            }
            BuildButtons();
        }

        List<string> Answers()
        {
            var list = new List<string>();
            if (m_Quiz.Kind == "trueFalse")
            {
                list.Add(m_Texts.Get("quiz.true", "Vrai"));
                list.Add(m_Texts.Get("quiz.false", "Faux"));
            }
            else
                foreach (var a in m_Quiz.Answers) list.Add(m_Texts.Get(a));
            return list;
        }

        string Result()
        {
            if (m_Quiz.IsPoll) return m_Texts.Get(m_Quiz.Explanation);   // sondage : rien n'est jugé
            var verdict = m_Quiz.IsRight(m_Answer)
                ? m_Texts.Get("quiz.right", "Bonne réponse !")
                : m_Texts.Get("quiz.wrong", "Mauvaise réponse.");
            var why = m_Texts.Get(m_Quiz.Explanation);
            return string.IsNullOrEmpty(why) ? verdict : verdict + " " + why;
        }

        /// <summary>
        /// Les boutons de la fiche. Ceux qui ne servent à rien ici sont retirés : invité en Présentation (seule la
        /// réponse au quiz lui reste), « quiz » sans quiz, lecture sans média. « play » se lit « Pause » en lecture.
        /// </summary>
        void BuildButtons()
        {
            m_ButtonIds.Clear();
            var entries = new List<MRPanel.Entry>();
            if (m_Runtime.CanAct)
                foreach (var id in m_Spec.Buttons)
                {
                    if (id == "quiz" && m_Quiz == null) continue;
                    if ((id == "play" || id == "replay") && string.IsNullOrEmpty(m_Spec.Media)) continue;
                    if ((id == "zoomIn" || id == "zoomOut") && (!m_Runtime.Document.Find(m_Entity).Has("focus") || !HasZoom)) continue;
                    var key = id == "play" && m_Runtime.State.Get(ContentKeys.Playing) == "1" ? "btn.pause" : "btn." + id;
                    m_ButtonIds.Add(id);
                    entries.Add(new MRPanel.Entry { Label = m_Texts.Get(key, DefaultLabel(key)) });
                }
            m_Panel.SetActions(entries);
        }

        static string DefaultLabel(string key) => key switch
        {
            "btn.play" => "Lecture",
            "btn.pause" => "Pause",
            "btn.replay" => "Revoir",
            "btn.quiz" => "Quiz",
            "btn.zoomIn" => "Zoom +",
            "btn.zoomOut" => "Zoom −",
            "btn.close" => "Fermer",
            "btn.next" => "Suivant",
            "btn.previous" => "Précédent",
            "btn.v360" => "Vidéo 360",
            _ => key.StartsWith("btn.") ? key.Substring(4) : key,
        };

        void OnAction(int index)
        {
            if (index < 0 || index >= m_ButtonIds.Count) return;
            m_Runtime.Button(m_ButtonIds[index], m_Entity);
        }

        void OnAnswer(int answer)
        {
            if (!m_QuizShown || m_Answer >= 0) return;
            m_Answer = answer;
            Build();
            m_Runtime.QuizAnswered(m_Entity, m_Quiz.IsRight(answer), answer);
        }

        /// <summary>Chaque image : accroche la fiche au point (tant que personne ne l'a attrapée) et tend le trait.</summary>
        public void Tick(Camera camera)
        {
            if (m_Entity == null || camera == null) return;
            var point = m_Points?.PointOf(m_Entity);
            var anchor = point != null ? point.Anchor : m_Runtime.Anchor(m_Entity);
            if (anchor == null) return;
            var board = m_Layout.Board;
            // Zone zoomée : le point glisse avec le site ; la fiche se pose au-dessus du centre du plateau, sans trait.
            var focus = m_Runtime.State.Get(ContentKeys.Focus);
            if (focus != m_PlacedFocus)
            {
                m_PlacedFocus = focus;
                m_Placed = false;
            }
            var zoomed = !string.IsNullOrEmpty(focus) && board != null;
            // Quiz (seul ou depuis une fiche) : au milieu de la table, au-dessus du plateau, face au joueur, sans trait.
            var centered = m_QuizShown && board != null;
            // Le point a bougé sous la fiche (ex. fin de plongée : la maquette revient de ×133) : on la repose, sinon
            // elle reste là où le point était pendant l'agrandissement (des dizaines de mètres plus loin).
            if (centered != m_PlacedCentered)
            {
                m_PlacedCentered = centered;
                m_Placed = false;
            }
            if (m_Placed && !zoomed && !centered && board != null
                && (board.InverseTransformPoint(anchor.position) - m_PlacedAnchor).sqrMagnitude > 0.05f * 0.05f)
                m_Placed = false;
            if (m_Root.TryGetComponent<MRGrabbablePanel>(out var grabbable) && grabbable.Moved)
                m_Placed = false;
            else if (m_Placed)
                m_Root.SetPositionAndRotation(
                    board != null ? board.TransformPoint(m_PlacedPosition) : m_PlacedPosition,
                    board != null ? board.rotation * m_PlacedRotation : m_PlacedRotation);
            else
            {
                m_Root.localScale = m_BaseScale;
                Vector3 position;
                Quaternion rotation;
                if (centered)
                {
                    var flat = Vector3.ProjectOnPlane(board.position - camera.transform.position, board.up);
                    position = board.position + board.up * Mathf.Max(0.15f, m_Layout.QuizLift);
                    rotation = Quaternion.LookRotation(flat.sqrMagnitude > 1e-6f ? flat.normalized : board.forward, board.up);
                }
                else if (zoomed)
                {
                    var toBack = Vector3.ProjectOnPlane(board.position - camera.transform.position, board.up).normalized;
                    position = board.position + board.up * m_Layout.ZoomedLift + toBack * m_Layout.ZoomedBack;
                    rotation = Quaternion.LookRotation(position - camera.transform.position, Vector3.up);
                }
                else
                {
                    var at = anchor.position;
                    rotation = Quaternion.LookRotation(at - camera.transform.position, Vector3.up);
                    var side = camera.WorldToViewportPoint(at).x > 0.5f ? -1f : 1f;
                    position = at + rotation * new Vector3(side * m_Layout.AnchorOffset.x, m_Layout.AnchorOffset.y, 0f);
                }
                m_Root.SetPositionAndRotation(position, rotation);
                m_Placed = true;
                m_PlacedPosition = board != null ? board.InverseTransformPoint(position) : position;
                m_PlacedRotation = board != null ? Quaternion.Inverse(board.rotation) * rotation : rotation;
                m_PlacedAnchor = board != null ? board.InverseTransformPoint(anchor.position) : anchor.position;
            }
            if (m_Leader != null)
            {
                if (zoomed || centered) m_Leader.SetEnds(null, null);
                else m_Leader.SetEnds(anchor, m_Root);
            }
        }

        public void Dispose()
        {
            m_Assets.Dispose();
            TextSources.Changed -= Build;
            m_Runtime.Changed -= OnChanged;
            if (m_Panel != null)
            {
                m_Panel.ActionClicked -= OnAction;
                m_Panel.AnswerClicked -= OnAnswer;
            }
        }
    }
}
