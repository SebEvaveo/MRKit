using System.Collections.Generic;
namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Clés d'état d'une XP en données (spec §6). Les mêmes en partagé (Présentation) et en local (mode Libre).
    /// Vide = « rien » (pas de pas actif, pas de zoom, pas de fiche…).
    /// </summary>
    public static class ContentKeys
    {
        public const string Step = "xp.step";
        /// <summary>Dernier pas ouvert (reste après fermeture) : visite séquencée.</summary>
        public const string LastStep = "xp.last";
        public const string Focus = "xp.focus";
        public const string Zoom = "xp.zoom";
        public const string Panel = "xp.panel";
        /// <summary>Horodatage du dernier <c>closePanel</c> : chaque casque ferme aussi le point ouvert (fenêtre, zoom de la visite).</summary>
        public const string Closed = "xp.closed";
        public const string Media = "xp.media";
        /// <summary>Début du média sur l'horloge partagée (ms) ; 0 ou vide = inconnu.</summary>
        public const string MediaStart = "xp.mstart";
        /// <summary>En pause : position atteinte (ms depuis le début du média).</summary>
        public const string MediaPos = "xp.mpos";
        /// <summary>« 1 » en lecture, « 0 » en pause.</summary>
        public const string Playing = "xp.playing";
        public const string Filter = "xp.filter";
        public const string Quiz = "xp.quiz";
        /// <summary>Entité dont la carte est ouverte (accueil, fin), vide = aucune.</summary>
        public const string Card = "xp.card";
        /// <summary><see cref="ModePresentation"/> (défaut, clé absente) ou <see cref="ModeFree"/>.</summary>
        public const string Mode = "xp.mode";
        /// <summary>« 1 » une fois les actions de départ jouées : une reprise d'hôte ne les rejoue pas.</summary>
        public const string Started = "xp.started";
        /// <summary>Guide qui parle (entité), vide = personne.</summary>
        public const string Speaker = "xp.speaker";
        /// <summary>Réplique en cours (identifiant de la piste du guide).</summary>
        public const string Line = "xp.line";
        /// <summary>Répliques suivantes, séparées par des virgules.</summary>
        public const string LineQueue = "xp.lineq";
        /// <summary>Début de la réplique sur l'horloge partagée (ms) : un casque qui arrive en cours la reprend au bon endroit.</summary>
        public const string LineStart = "xp.lstart";

        /// <summary>
        /// « 1 » quand un présentateur mène la session (il a choisi ce rôle et il est l'hôte), « 0 » sinon : casque seul
        /// sans présentateur, groupe de participants, rôle unique. Écrite par l'hôte ; condition <c>lead</c>.
        /// </summary>
        public const string Lead = "xp.lead";
        /// <summary>Pas autonome : instant (horloge partagée, ms) où le pas suivant part ; vide = rien de prévu.</summary>
        public const string AutoNext = "xp.anext";
        /// <summary>Relance (<c>remind</c>) : instant (horloge partagée, ms) où elle part ; vide = compte pas encore armé.</summary>
        public const string RemindNext = "xp.rnext";
        /// <summary>
        /// Répliques en attente d'un autre guide (<c>say</c> avec <c>queue</c>) : « guide|réplique » séparés par « ; ». Elles
        /// partent quand la voix en cours est finie ; vidées par <c>stopSay</c>.
        /// </summary>
        public const string SayQueue = "xp.sayq";

        public const string ModePresentation = "presentation";
        public const string ModeFree = "free";

        const string StatePrefix = "s.";
        const string GlobalPrefix = "g.";
        const string VisiblePrefix = "v.";
        const string PointPrefix = "p.";

        /// <summary>Points vus pendant le pas (sélectionnés), séparés par des virgules ; vidé à chaque pas.</summary>
        public const string Seen = "xp.seen";
        /// <summary>« 1 » quand tous les <c>points</c> du pas en cours sont vus (« 0 » sinon, vide sans points) ; condition <c>done</c>.</summary>
        public const string Done = "xp.done";

        /// <summary>Ce que désigne un guide (entité), vide = rien (action <c>point</c>).</summary>
        public static string Pointing(string guide) => PointPrefix + guide;
        internal static bool TryPointingGuide(string key, out string guide) => TryEntityOf(key, PointPrefix, out guide);

        /// <summary>État d'une entité (composant <c>states</c>).</summary>
        public static string State(string entity) => StatePrefix + entity;

        /// <summary>État global.</summary>
        public static string Global(string name) => GlobalPrefix + name;

        /// <summary>
        /// Global <c>points</c> (liste « D02, D03 ») : quand il est posé, ce sont les points montrés et à voir maintenant, à la
        /// place des <c>points</c> du pas — le contenu les dévoile un par un (ex. à la fin de la voix off du précédent).
        /// Vide = ceux du pas. À remettre à vide en entrant dans un pas.
        /// </summary>
        public static readonly string ShownPoints = Global("points");

        /// <summary>Points du pas montrés maintenant : le global <see cref="ShownPoints"/> s'il est posé, sinon ceux du pas.</summary>
        public static IReadOnlyList<string> PointsNow(ContentStep step, IContentState state)
        {
            var over = state.Get(ShownPoints);
            if (!string.IsNullOrWhiteSpace(over)) return GuideSpec.Lines(over);
            return step?.Points;
        }

        /// <summary>Visibilité forcée d'une entité (<c>show</c> / <c>hide</c>) : « 1 », « 0 », vide = règle du composant.</summary>
        public static string Visible(string entity) => VisiblePrefix + entity;

        /// <summary>Clé propre aux XP en données (toutes celles ci-dessus).</summary>
        public static bool IsContentKey(string key) =>
            key != null && (key.StartsWith("xp.") || key.StartsWith(StatePrefix) || key.StartsWith(GlobalPrefix) || key.StartsWith(VisiblePrefix) || key.StartsWith(PointPrefix));

        internal static bool TryEntityOf(string key, string prefix, out string entity)
        {
            entity = key != null && key.StartsWith(prefix) ? key.Substring(prefix.Length) : null;
            return !string.IsNullOrEmpty(entity);
        }

        internal static bool TryStateEntity(string key, out string entity) => TryEntityOf(key, StatePrefix, out entity);
        internal static bool TryGlobal(string key, out string name) => TryEntityOf(key, GlobalPrefix, out name);
        internal static bool TryVisibleEntity(string key, out string entity) => TryEntityOf(key, VisiblePrefix, out entity);
    }
}
