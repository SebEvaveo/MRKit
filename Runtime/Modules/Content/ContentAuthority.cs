using System.Linq;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Qui a la main sur une XP en données (spec §6, repris d'Experis) : en **Présentation**, seul le présentateur (hôte
    /// ou seul) joue le scénario, l'invité regarde ; en **Libre**, chaque casque joue sa vue locale. Seul le présentateur
    /// change de mode. Logique pure.
    /// </summary>
    public static class ContentAuthority
    {
        /// <summary>Ce casque peut agir (toucher un point, presser un bouton) et faire tourner le scénario.</summary>
        public static bool CanAct(bool isPresenter, bool free) => free || isPresenter;

        /// <summary>
        /// Hôte : accepter la demande d'un participant ? Jamais pour une clé du contenu (en Libre rien ne part, en
        /// Présentation l'invité ne pilote pas) ; les autres clés ne regardent pas ce module.
        /// </summary>
        public static bool AcceptFromParticipant(string key) => !ContentKeys.IsContentKey(key);

        /// <summary>
        /// Idem, session menée ou non : **sans présentateur** (<paramref name="led"/> faux), un participant peut aussi
        /// changer un état global ou d'entité (curseur d'époques, interrupteur) ; ses gestes (toucher, bouton, réponse)
        /// passent par une ligne à l'hôte, qui joue le scénario.
        /// </summary>
        public static bool AcceptFromParticipant(string key, bool led) =>
            AcceptFromParticipant(key) || (!led && (ContentKeys.TryGlobal(key, out _) || ContentKeys.TryStateEntity(key, out _)));

        /// <summary>La valeur est-elle possible pour ce contenu (pas, entité, état connus) ? Vide est toujours possible.</summary>
        public static bool IsValid(ContentDocument doc, string key, string value)
        {
            if (string.IsNullOrEmpty(value)) return true;
            switch (key)
            {
                case ContentKeys.Step:
                case ContentKeys.LastStep: return doc.Scenario.FindStep(value) != null;
                case ContentKeys.Focus:
                case ContentKeys.Panel:
                case ContentKeys.Media:
                case ContentKeys.Quiz:
                case ContentKeys.Card: return doc.Find(value) != null;
                case ContentKeys.Mode: return value == ContentKeys.ModeFree || value == ContentKeys.ModePresentation;
                case ContentKeys.Playing:
                case ContentKeys.Started: return value == "0" || value == "1";
                case ContentKeys.Zoom:
                case ContentKeys.MediaStart:
                case ContentKeys.MediaPos: return long.TryParse(value, out var n) && n >= 0;
                case ContentKeys.Filter: return doc.Tags.Contains(value);
            }
            if (ContentKeys.TryStateEntity(key, out var entity))
            {
                var e = doc.Find(entity);
                return e != null && e.StateValues.Contains(value);
            }
            if (ContentKeys.TryVisibleEntity(key, out entity)) return doc.Find(entity) != null && (value == "0" || value == "1");
            if (ContentKeys.TryGlobal(key, out var name)) return doc.Globals.ContainsKey(name);
            if (ContentKeys.TryPointingGuide(key, out var guide)) return doc.Find(guide) != null && doc.Find(value) != null;
            if (key == ContentKeys.Seen) return GuideSpec.Lines(value).All(id => doc.Find(id) != null);
            return true;
        }
    }
}
