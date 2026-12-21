using System.Collections.Generic;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Composant <c>guide</c> : un personnage qui parle (à taille réelle au bord de la table, ou dans la maquette).
    /// <c>{ "visible": false }</c> (défaut) : caché tant qu'il ne parle pas et que rien ne l'a montré. Ses répliques sont
    /// des identifiants de pistes, résolus par le haut-parleur posé sur son ancrage (<c>IContentSpeaker</c>). Logique pure.
    /// </summary>
    public static class GuideSpec
    {
        public const string Component = "guide";

        /// <summary>Visible au départ (<c>guide.visible</c>), sans <c>show</c> ni réplique.</summary>
        public static bool VisibleByDefault(ContentEntity e) =>
            e != null && e.Get(Component) is Dictionary<string, object> o && o.TryGetValue("visible", out var v) && v is bool b && b;

        /// <summary>Bulle de dialogue du guide (<c>guide.bubble</c>, vrai par défaut) : le texte de ses répliques au-dessus de lui.</summary>
        public static bool HasBubble(ContentEntity e) =>
            e != null && !(e.Get(Component) is Dictionary<string, object> o && o.TryGetValue("bubble", out var v) && v is bool b && !b);

        /// <summary>Nom affiché en tête de sa bulle (<c>guide.name</c> : clé de texte ou texte), vide sinon.</summary>
        public static string Name(ContentEntity e) =>
            e != null && e.Get(Component) is Dictionary<string, object> o && o.TryGetValue("name", out var v) && v is string s ? s : "";

        /// <summary>
        /// Le guide se montre : <c>show</c> / <c>hide</c> l'emportent ; sinon visible s'il parle, ou si son composant le dit.
        /// </summary>
        public static bool IsVisible(ContentEntity e, IContentState state)
        {
            if (e == null) return false;
            var forced = state.Get(ContentKeys.Visible(e.Id));
            if (forced == "1") return true;
            if (forced == "0") return false;
            return state.Get(ContentKeys.Speaker) == e.Id || VisibleByDefault(e);
        }

        /// <summary>« a, b ,c » → [a, b, c] (vides ignorés).</summary>
        public static List<string> Lines(string text)
        {
            var r = new List<string>();
            if (string.IsNullOrEmpty(text)) return r;
            foreach (var part in text.Split(','))
            {
                var t = part.Trim();
                if (t.Length > 0) r.Add(t);
            }
            return r;
        }

        internal static string Join(List<string> lines, int from) =>
            from >= lines.Count ? null : string.Join(",", lines.GetRange(from, lines.Count - from));
    }
}
