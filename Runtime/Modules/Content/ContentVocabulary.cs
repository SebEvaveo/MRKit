using System.Collections.Generic;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Le vocabulaire fermé du contenu (spec §4.6) : déclencheurs, actions, composants connus. Un mot absent est un
    /// problème de chargement ; un besoin nouveau = un mot ajouté ici et son système dans le Kit.
    /// </summary>
    public static class ContentVocabulary
    {
        public const string Start = "start";
        public const string Select = "select";
        public const string Button = "button";
        public const string StepEnter = "stepEnter";
        public const string StepExit = "stepExit";
        public const string MediaEnd = "mediaEnd";
        public const string StateChanged = "stateChanged";
        public const string QuizAnswered = "quizAnswered";
        public const string FilterChanged = "filterChanged";
        public const string RoleChanged = "roleChanged";
        /// <summary>Une réplique d'un guide est finie (arguments : entity, line, last = « true » pour la dernière de la file).</summary>
        public const string LineEnd = "lineEnd";

        public static readonly IReadOnlyCollection<string> Triggers = new HashSet<string>
        {
            Start, Select, Button, StepEnter, StepExit, MediaEnd, StateChanged, QuizAnswered, FilterChanged, RoleChanged, LineEnd,
        };

        public const string GoToStep = "goToStep";
        public const string Next = "next";
        public const string Previous = "previous";
        public const string EndTour = "endTour";
        public const string OpenPanel = "openPanel";
        public const string ClosePanel = "closePanel";
        public const string PlayMedia = "playMedia";
        public const string PauseMedia = "pauseMedia";
        public const string ResumeMedia = "resumeMedia";
        /// <summary>Lecture / pause du média en cours ; sans média, lance celui de l'entité.</summary>
        public const string TogglePlay = "togglePlay";
        public const string StopMedia = "stopMedia";
        public const string Focus = "focus";
        public const string Unfocus = "unfocus";
        public const string Zoom = "zoom";
        public const string SetState = "setState";
        public const string ToggleState = "toggleState";
        public const string Show = "show";
        public const string Hide = "hide";
        public const string SetFilter = "setFilter";
        public const string OpenQuiz = "openQuiz";
        public const string CloseQuiz = "closeQuiz";
        public const string SetMode = "setMode";
        public const string OpenCard = "openCard";
        public const string CloseCard = "closeCard";
        /// <summary>Nouveau parcours : fin de visite et visite séquencée remise à son premier point.</summary>
        public const string ResetTour = "resetTour";
        /// <summary>Un guide (composant <c>guide</c>) dit une réplique (<c>line</c>) ou une file (<c>lines</c>, séparées par des virgules).</summary>
        public const string Say = "say";
        /// <summary>Le guide qui parle se tait et sa file est vidée.</summary>
        public const string StopSay = "stopSay";
        /// <summary>
        /// Un guide désigne un élément du plateau (<c>target</c> = entité ; vide = il baisse le bras) : il se tourne, tend
        /// le bras et regarde. Relâché à chaque changement de pas. Clé <c>p.&lt;guide&gt;</c>.
        /// </summary>
        public const string Point = "point";
        /// <summary>Réservée à l'interpréteur Lua / JS (spec §9) : refusée tant qu'il n'existe pas.</summary>
        public const string Script = "script";

        public static readonly IReadOnlyCollection<string> Actions = new HashSet<string>
        {
            GoToStep, Next, Previous, EndTour, OpenPanel, ClosePanel, PlayMedia, PauseMedia, ResumeMedia, TogglePlay, StopMedia, Focus, Unfocus,
            Zoom, SetState, ToggleState, Show, Hide, SetFilter, OpenQuiz, CloseQuiz, SetMode, OpenCard, CloseCard, ResetTour, Say, StopSay, Point, Script,
        };

        public static readonly IReadOnlyCollection<string> Components = new HashSet<string>
        {
            "poi", "panel", "media", "focus", "states", "quiz", "card", "guide", "touch",
        };

        /// <summary>Variables utilisables dans les arguments d'une action.</summary>
        public const string VarEntity = "$entity";
        public const string VarStep = "$step";
        public const string VarFocus = "$focus";
        public const string VarPanel = "$panel";
    }
}
