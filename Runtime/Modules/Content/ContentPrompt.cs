using System.Collections.Generic;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Ce que la bulle propose quand c'est au visiteur de jouer : la consigne du moment et les réponses à toucher
    /// (boutons <c>bubble</c> du panneau de contrôle), à hauteur des yeux au lieu de la barre au bord de la table.
    /// Une instance par casque. Logique pure.
    /// </summary>
    public sealed class ContentPrompt
    {
        /// <summary>Un pas qui passe seul au suivant plus tôt que ça (ms) ne montre pas sa consigne : personne n'aurait le temps de la lire.</summary>
        public const long MinReadMs = 2500;

        string m_Auto;
        bool m_Leaving;

        /// <summary>Le pas attend un geste du visiteur (il a une relance) : sa consigne reste affichée tant qu'il cherche.</summary>
        public static bool Waits(ContentDocument doc, IContentState state) =>
            doc?.Scenario?.FindStep(state.Get(ContentKeys.Step))?.Remind != null;

        /// <summary>
        /// Clé de la consigne à montrer, null sinon : rien pendant un quiz ou une vidéo 360 (ils ont leur propre affichage),
        /// ni quand la suite part aussitôt. Une consigne déjà lue à l'écran (<paramref name="onScreen"/>) reste jusqu'au bout du compte à rebours.
        /// </summary>
        public string Hint(ContentControls controls, ContentDocument doc, IContentState state, string role, string onScreen = null)
        {
            var auto = state.Get(ContentKeys.AutoNext);
            if (auto != m_Auto)
            {
                m_Auto = auto;
                var due = ContentNumbers.Long(auto);
                m_Leaving = due > 0 && due - state.NowMs < MinReadMs;
            }
            var hint = Hidden(doc, state) ? null : controls?.HintFor(state, role);
            return m_Leaving && hint != onScreen ? null : hint;
        }

        /// <summary>Boutons à montrer dans la bulle, dans l'ordre de la barre.</summary>
        public static List<ContentControls.Button> Choices(ContentControls controls, IContentState state, bool presenter, bool canAct, string role)
        {
            var shown = controls != null ? controls.Visible(state, presenter, canAct, role) : new List<ContentControls.Button>();
            shown.RemoveAll(b => !b.InBubble || !ContentConditions.Holds(b.BubbleWhen, state, role));
            return shown;
        }

        static bool Hidden(ContentDocument doc, IContentState state)
        {
            if (!string.IsNullOrEmpty(state.Get(ContentKeys.Quiz)) || !string.IsNullOrEmpty(state.Get(ContentKeys.Card))) return true;
            var media = state.Get(ContentKeys.Media);
            return !string.IsNullOrEmpty(media) && MediaSpec.Read(doc?.Find(media)) is { Is360: true };
        }
    }
}
