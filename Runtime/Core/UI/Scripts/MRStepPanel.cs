using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Remplit la fiche d'étape (<c>MRStepPanel.uxml</c>) : titre, texte, image ou vidéo avec les chiffres clés à côté,
    /// ou les réponses du quiz à leur place, un encadré (titre + texte), une légende, une rangée de boutons. Repris de
    /// la fiche d'Experis pour les XP en données (module Content). Ne décide rien : on la pilote, on écoute
    /// <see cref="ActionClicked"/> et <see cref="AnswerClicked"/>.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class MRStepPanel : MonoBehaviour
    {
        /// <summary>Un chiffre clé : valeur en grand, légende dessous.</summary>
        public struct Figure
        {
            public string Value;
            public string Label;
            public Texture Icon;
            public bool IsEmpty => string.IsNullOrWhiteSpace(Value);
        }

        /// <summary>Texte de la fiche pendant un quiz : c'est la question, à lire en premier (plus grande que les réponses).</summary>
        public const string QuestionClass = "mr-step-question";

        /// <summary>Un bouton de la rangée, par indice.</summary>
        public event Action<int> ActionClicked;
        /// <summary>Une réponse du quiz, par indice.</summary>
        public event Action<int> AnswerClicked;

        Label m_Subtitle;
        Image m_HeaderIcon;
        Texture m_HeaderTexture;
        string m_SubtitleText = "";
        Label m_Title, m_Body, m_Caption, m_Result, m_NoteTitle, m_NoteText;
        Image m_Picture;
        VisualElement m_Card, m_Main, m_Frame, m_Figures, m_Quiz, m_Answers, m_Actions, m_Note;
        readonly List<Button> m_ActionButtons = new();
        List<MRPanel.Entry> m_Entries = new();
        IList<Figure> m_FigureData = Array.Empty<Figure>();
        IList<string> m_AnswerTexts = Array.Empty<string>();
        string m_TitleText = "", m_BodyText = "", m_CaptionText = "", m_ResultText = "", m_NoteTitleText = "", m_NoteBody = "";
        Texture m_PictureTexture;
        int m_Answered = -1, m_Correct = -1;
        bool m_QuizShown;

        void OnEnable()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            if (root == null)
                return;
            m_Title = root.Q<Label>("title");
            m_Subtitle = root.Q<Label>("subtitle");
            m_HeaderIcon = root.Q<Image>("header-icon");
            if (m_HeaderIcon != null) m_HeaderIcon.scaleMode = ScaleMode.ScaleToFit;
            m_Body = root.Q<Label>("body");
            m_Caption = root.Q<Label>("caption");
            m_Result = root.Q<Label>("result");
            m_Picture = root.Q<Image>("picture");
            if (m_Picture != null)
                m_Picture.scaleMode = ScaleMode.ScaleToFit;
            m_Card = root.Q<VisualElement>("panel");
            m_Main = root.Q<VisualElement>("main");
            m_Frame = root.Q<VisualElement>("frame");
            m_Figures = root.Q<VisualElement>("figures");
            m_Quiz = root.Q<VisualElement>("quiz");
            m_Answers = root.Q<VisualElement>("answers");
            m_Actions = root.Q<VisualElement>("actions");
            m_Note = root.Q<VisualElement>("note");
            m_NoteTitle = root.Q<Label>("note-title");
            m_NoteText = root.Q<Label>("note-text");
            // Le document est reconstruit à chaque réaffichage : tout remettre.
            Refresh();
        }

        public void SetContent(string title, string body)
        {
            m_TitleText = title ?? "";
            m_BodyText = body ?? "";
            if (m_Title != null) m_Title.text = m_TitleText;
            if (m_Body != null)
            {
                m_Body.text = m_BodyText;
                m_Body.style.display = string.IsNullOrEmpty(m_BodyText) ? DisplayStyle.None : DisplayStyle.Flex;
            }
        }

        /// <summary>Sous-titre sous le titre ; vide = caché.</summary>
        public void SetSubtitle(string subtitle)
        {
            m_SubtitleText = subtitle ?? "";
            if (m_Subtitle == null) return;
            m_Subtitle.text = m_SubtitleText;
            m_Subtitle.style.display = string.IsNullOrEmpty(m_SubtitleText) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        /// <summary>Icône d'en-tête ; null = cachée.</summary>
        public void SetHeaderIcon(Texture icon)
        {
            m_HeaderTexture = icon;
            if (m_HeaderIcon == null) return;
            m_HeaderIcon.image = icon;
            m_HeaderIcon.style.display = icon != null ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>Image ou rendu de vidéo ; null = pas de cadre (les chiffres prennent la largeur).</summary>
        public void SetPicture(Texture texture)
        {
            m_PictureTexture = texture;
            if (m_Picture != null) m_Picture.image = texture;
            if (m_Frame != null) m_Frame.style.display = texture != null ? DisplayStyle.Flex : DisplayStyle.None;
            UpdateMain();
        }

        public void SetCaption(string caption)
        {
            m_CaptionText = caption ?? "";
            if (m_Caption != null) m_Caption.text = m_CaptionText;
        }

        /// <summary>L'encadré sous le contenu ; texte vide = caché.</summary>
        public void SetNote(string title, string text)
        {
            m_NoteTitleText = title ?? "";
            m_NoteBody = text ?? "";
            ShowAreas();
        }

        /// <summary>L'écran de l'étape : image / vidéo et chiffres clés (les vides sont sautés).</summary>
        public void ShowStep(IList<Figure> figures)
        {
            m_FigureData = figures ?? Array.Empty<Figure>();
            m_QuizShown = false;
            BuildFigures();
            ShowAreas();
        }

        /// <summary>
        /// L'écran du quiz : un bouton par réponse, à la place du contenu. Une fois <paramref name="answered"/> posé,
        /// la bonne réponse passe au vert, un mauvais choix au rouge, et <paramref name="result"/> explique.
        /// </summary>
        public void ShowQuiz(IList<string> answers, int answered, int correct, string result)
        {
            m_AnswerTexts = answers ?? Array.Empty<string>();
            m_Answered = answered;
            m_Correct = correct;
            m_ResultText = answered >= 0 ? result ?? "" : "";
            m_QuizShown = true;
            BuildAnswers();
            ShowAreas();
        }

        public void SetActions(IList<MRPanel.Entry> actions)
        {
            m_Entries = new List<MRPanel.Entry>(actions ?? Array.Empty<MRPanel.Entry>());
            BuildActions();
        }

        void Refresh()
        {
            SetContent(m_TitleText, m_BodyText);
            SetSubtitle(m_SubtitleText);
            SetHeaderIcon(m_HeaderTexture);
            SetPicture(m_PictureTexture);
            SetCaption(m_CaptionText);
            BuildActions();
            BuildFigures();
            BuildAnswers();
            ShowAreas();
        }

        void ShowAreas()
        {
            if (m_Quiz != null) m_Quiz.style.display = m_QuizShown ? DisplayStyle.Flex : DisplayStyle.None;
            m_Body?.EnableInClassList(QuestionClass, m_QuizShown);
            if (m_NoteTitle != null) m_NoteTitle.text = m_NoteTitleText;
            if (m_NoteText != null) m_NoteText.text = m_NoteBody.Trim();
            if (m_Note != null)
                m_Note.style.display = !m_QuizShown && !string.IsNullOrWhiteSpace(m_NoteBody) ? DisplayStyle.Flex : DisplayStyle.None;
            if (m_Result != null) m_Result.text = m_ResultText;
            UpdateMain();
        }

        void UpdateMain()
        {
            if (m_Main == null) return;
            var hasContent = m_PictureTexture != null || (m_Figures != null && m_Figures.childCount > 0);
            m_Main.style.display = !m_QuizShown && hasContent ? DisplayStyle.Flex : DisplayStyle.None;
            // Texte seul ou quiz (ni image, ni chiffres) : la fiche prend la hauteur de son contenu (MRPanelColliders),
            // au lieu de garder la place vide d'une image absente (vide en haut et en bas d'un quiz court).
            m_Card?.EnableInClassList(MRPanelColliders.FitClass, m_QuizShown || !hasContent);
        }

        void BuildFigures()
        {
            if (m_Figures == null) return;
            m_Figures.Clear();
            foreach (var f in m_FigureData)
            {
                if (f.IsEmpty) continue;
                var item = new VisualElement();
                item.AddToClassList("mr-step-figure");
                if (f.Icon != null)
                {
                    var icon = new Image { image = f.Icon, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
                    icon.AddToClassList("mr-step-figure-icon");
                    item.Add(icon);
                }
                var value = new Label(f.Value.Trim());
                value.AddToClassList("mr-step-figure-value");
                var label = new Label(f.Label ?? "");
                label.AddToClassList("mr-step-figure-label");
                item.Add(value);
                item.Add(label);
                m_Figures.Add(item);
            }
            m_Figures.style.display = m_Figures.childCount > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            UpdateMain();
        }

        void BuildAnswers()
        {
            if (m_Answers == null) return;
            m_Answers.Clear();
            for (var i = 0; i < m_AnswerTexts.Count; i++)
            {
                var index = i;
                var button = new Button(() =>
                {
                    if (m_Answered < 0) AnswerClicked?.Invoke(index);
                }) { text = $"{(char)('A' + i)}. {m_AnswerTexts[i]}" };
                button.AddToClassList("mr-button");
                button.AddToClassList("mr-step-answer");
                if (m_Answered >= 0 && i == m_Correct) button.AddToClassList("mr-step-answer--right");
                else if (i == m_Answered) button.AddToClassList("mr-step-answer--wrong");
                m_Answers.Add(button);
            }
        }

        void BuildActions()
        {
            if (m_Actions == null) return;
            m_Actions.Clear();
            m_ActionButtons.Clear();
            for (var i = 0; i < m_Entries.Count; i++)
            {
                var index = i;
                var entry = m_Entries[i];
                var button = new Button(() => ActionClicked?.Invoke(index)) { text = entry.Label };
                button.AddToClassList("mr-button");
                if (entry.Primary) button.AddToClassList("mr-button--primary");
                button.SetEnabled(!entry.Disabled);
                m_Actions.Add(button);
                m_ActionButtons.Add(button);
            }
        }
    }
}
