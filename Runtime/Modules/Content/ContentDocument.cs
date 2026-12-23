using System.Collections.Generic;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Le contenu d'une XP en données (<c>content.json</c>, spec <c>docs/kit/spec-xp-data.md</c>) : maquette, entités,
    /// états globaux, scénario. Lu par <see cref="ContentLoader"/> ; logique pure.
    /// </summary>
    public sealed class ContentDocument
    {
        /// <summary>Version du format que ce code sait lire.</summary>
        public const int CurrentSchemaVersion = 1;

        public int SchemaVersion { get; internal set; }
        /// <summary>Adresse (ou nom) du prefab de maquette.</summary>
        public string Board { get; internal set; }
        /// <summary>Table de textes (module Localization) où vivent les clés du contenu ; défaut : l'id de l'XP.</summary>
        public string Texts { get; internal set; }
        /// <summary>
        /// <c>"participants": "act"</c> : même quand un présentateur mène, les gestes des participants (toucher un point,
        /// boutons <c>actors</c>, réponse au quiz, curseur) passent à l'hôte et comptent dans le scénario. Défaut
        /// (<c>"watch"</c>) : avec un présentateur, les participants regardent. Sans présentateur, ils agissent toujours.
        /// </summary>
        public bool ParticipantsAct { get; internal set; }
        public IReadOnlyList<string> Tags { get; internal set; } = new List<string>();
        /// <summary>États globaux et leur valeur de départ.</summary>
        public IReadOnlyDictionary<string, string> Globals { get; internal set; } = new Dictionary<string, string>();
        /// <summary>Entités de premier niveau (leurs enfants dans <see cref="ContentEntity.Children"/>).</summary>
        public IReadOnlyList<ContentEntity> Entities { get; internal set; } = new List<ContentEntity>();
        public ContentScenario Scenario { get; internal set; } = new ContentScenario();
        /// <summary>Panneaux de contrôle (spec §4.7) : <c>controlPanel</c> (un) et / ou <c>controlPanels</c> (plusieurs barres).</summary>
        public IReadOnlyList<ContentControls> ControlPanels { get; internal set; } = new List<ContentControls>();
        /// <summary>Le premier panneau de contrôle, null sans.</summary>
        public ContentControls Controls => ControlPanels.Count > 0 ? ControlPanels[0] : null;

        readonly Dictionary<string, ContentEntity> m_ById = new Dictionary<string, ContentEntity>();

        /// <summary>Toutes les entités, enfants compris, dans l'ordre du fichier.</summary>
        public IEnumerable<ContentEntity> AllEntities => m_ById.Values;

        public ContentEntity Find(string id) => id != null && m_ById.TryGetValue(id, out var e) ? e : null;

        internal bool Index(ContentEntity e)
        {
            if (m_ById.ContainsKey(e.Id)) return false;
            m_ById.Add(e.Id, e);
            return true;
        }
    }

    /// <summary>
    /// Une entité : un ancrage dans la maquette et des composants. Les composants restent en JSON brut
    /// (<see cref="Components"/>) : chaque système du Kit lit le sien.
    /// </summary>
    public sealed class ContentEntity
    {
        public string Id { get; internal set; }
        /// <summary>Chemin dans la maquette ; par défaut <c>Anchor_&lt;Id en PascalCase&gt;</c> (convention Plateau3D).</summary>
        public string Anchor { get; internal set; }
        public ContentEntity Parent { get; internal set; }
        public IReadOnlyList<string> Tags { get; internal set; } = new List<string>();
        public IReadOnlyList<ContentEntity> Children { get; internal set; } = new List<ContentEntity>();
        /// <summary>Composant → valeur JSON (objet, chaîne…), tel que lu.</summary>
        public IReadOnlyDictionary<string, object> Components { get; internal set; } = new Dictionary<string, object>();

        /// <summary>Valeurs possibles du composant <c>states</c> (vide sans ce composant).</summary>
        public IReadOnlyList<string> StateValues { get; internal set; } = new List<string>();
        /// <summary>Valeur de départ du composant <c>states</c> (la première si non précisée), null sans ce composant.</summary>
        public string InitialState { get; internal set; }
        /// <summary>Sélectionner l'entité fait passer son état à la valeur suivante (<c>states.selectToggles</c>).</summary>
        public bool SelectToggles { get; internal set; }

        public bool Has(string component) => Components.ContainsKey(component);

        public object Get(string component) => Components.TryGetValue(component, out var v) ? v : null;
    }

    /// <summary>Le scénario : actions de départ, pas ordonnés, règles déclencheur → actions.</summary>
    public sealed class ContentScenario
    {
        public IReadOnlyList<ContentAction> Start { get; internal set; } = new List<ContentAction>();
        public IReadOnlyList<ContentStep> Steps { get; internal set; } = new List<ContentStep>();
        public IReadOnlyList<ContentRule> Rules { get; internal set; } = new List<ContentRule>();

        public ContentStep FindStep(string id)
        {
            if (id == null) return null;
            foreach (var s in Steps)
                if (s.Id == id) return s;
            return null;
        }

        public int IndexOf(string id)
        {
            for (var i = 0; i < Steps.Count; i++)
                if (Steps[i].Id == id) return i;
            return -1;
        }
    }

    /// <summary>Un pas de la visite : son entité (facultative), ses actions d'entrée et de sortie.</summary>
    public sealed class ContentStep
    {
        public string Id { get; internal set; }
        public string Entity { get; internal set; }
        public IReadOnlyList<ContentAction> Enter { get; internal set; } = new List<ContentAction>();
        public IReadOnlyList<ContentAction> Exit { get; internal set; } = new List<ContentAction>();
        /// <summary>Enchaînement autonome (champ <c>auto</c>) ; null = le pas attend qu'on le fasse avancer.</summary>
        public ContentAuto Auto { get; internal set; }
        /// <summary>
        /// Points à voir dans ce pas (<c>"points": ["D01"]</c>) : seuls montrés par un module qui sait filtrer ses points
        /// (<c>IPointFilter</c>), mis en avant tant qu'ils ne sont pas vus, et clé <c>xp.done</c> (condition <c>done</c>)
        /// à « 1 » quand tous sont vus. Liste vide : aucun point montré (accueil, quiz). N'avance jamais le pas tout seul (c'est <c>auto</c> qui le ferait).
        /// </summary>
        public IReadOnlyList<string> Points { get; internal set; }   // null : pas de liste (tous les points) ; vide : aucun
        /// <summary>Relance (champ <c>remind</c>) : actions jouées après un silence sans geste ; null = aucune.</summary>
        public ContentRemind Remind { get; internal set; }
    }

    /// <summary>
    /// Relance d'un pas (<c>"remind": { "after": 30, "if": { "done": "!1" }, "do": [ … ] }</c>) : quand plus aucun guide
    /// ne parle, qu'aucun média ne joue et que personne n'a touché ni pressé quoi que ce soit depuis <see cref="After"/>
    /// secondes, les actions sont jouées (typiquement : le guide redit sa consigne), puis le compte repart. Ne change jamais
    /// de pas tout seul.
    /// </summary>
    public sealed class ContentRemind
    {
        public const float DefaultAfter = 30f;
        public float After { get; internal set; } = DefaultAfter;
        public ContentCondition If { get; internal set; }
        public IReadOnlyList<ContentAction> Do { get; internal set; } = new List<ContentAction>();
    }

    /// <summary>
    /// Enchaînement autonome d'un pas (<c>"auto": { "delay": 2, "after": "quizAnswered", "if": { … }, "when": "unled" }</c>) : quand
    /// plus aucun guide ne parle, qu'aucun média ne joue et que le déclencheur <see cref="After"/> (facultatif) a eu lieu
    /// pendant le pas, on passe au pas suivant après <see cref="Delay"/> secondes. Par défaut seulement **sans présentateur**
    /// (<c>xp.lead</c> ≠ « 1 ») : avec un présentateur, c'est lui qui fait avancer.
    /// </summary>
    public sealed class ContentAuto
    {
        public const float DefaultDelay = 1.5f;
        public float Delay { get; internal set; } = DefaultDelay;
        /// <summary>Déclencheur à attendre pendant le pas (ex. <c>quizAnswered</c>, <c>select</c>) ; null = aucun.</summary>
        public string After { get; internal set; }
        /// <summary>
        /// Points à voir pendant le pas avant de passer au suivant (<c>"points": ["D02", "D03"]</c>) : chacun doit avoir été
        /// sélectionné (touché, ou ouvert dans la visite). Vide = aucun.
        /// </summary>
        public IReadOnlyList<string> Points { get; internal set; } = new List<string>();
        /// <summary>Condition de plus (champ <c>if</c>, ex. personne n'est en plongée) ; null = aucune.</summary>
        public ContentCondition If { get; internal set; }
        /// <summary>Vrai : aussi quand un présentateur mène (<c>"when": "always"</c>).</summary>
        public bool Always { get; internal set; }
    }

    /// <summary>
    /// Une règle : un déclencheur (<see cref="On"/>), des filtres sur ses arguments (<c>"*"</c> = tout), une condition
    /// facultative, des actions.
    /// </summary>
    public sealed class ContentRule
    {
        public string On { get; internal set; }
        public IReadOnlyDictionary<string, string> Filters { get; internal set; } = new Dictionary<string, string>();
        public ContentCondition If { get; internal set; }
        public IReadOnlyList<ContentAction> Do { get; internal set; } = new List<ContentAction>();
    }

    /// <summary>Une action : son nom (<see cref="ContentVocabulary.Actions"/>), ses arguments, sa condition facultative.</summary>
    public sealed class ContentAction
    {
        public string Do { get; internal set; }
        /// <summary>Arguments en texte (null = valeur JSON null, ex. <c>"step": null</c>).</summary>
        public IReadOnlyDictionary<string, string> Args { get; internal set; } = new Dictionary<string, string>();
        public ContentCondition If { get; internal set; }

        public string Arg(string name) => Args.TryGetValue(name, out var v) ? v : null;

        public bool HasArg(string name) => Args.ContainsKey(name);
    }

    /// <summary>
    /// Condition simple : toutes les égalités doivent tenir. Clés : <c>step</c>, <c>focus</c>, <c>panel</c>, <c>mode</c>,
    /// <c>filter</c>, <c>quiz</c>, <c>role</c>, <c>state.&lt;entité&gt;</c>, <c>global.&lt;nom&gt;</c>. Valeur null ou
    /// vide = « rien » (pas de pas actif, pas de zoom…). Pas d'expressions : au-delà, c'est un cas pour <c>script</c>.
    /// </summary>
    public sealed class ContentCondition
    {
        public IReadOnlyDictionary<string, string> Checks { get; internal set; } = new Dictionary<string, string>();
    }
}
