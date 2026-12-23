using System.Collections.Generic;
using Evaveo.MRKit.Json;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Panneau de contrôle déclaré dans le contenu (spec §4.7, champ <c>controlPanel</c>) : une barre de la maquette
    /// (<c>bar</c>, chemin sous la maquette) et ses boutons. Chaque bouton lance le déclencheur <c>button</c> avec son id.
    /// </summary>
    public sealed class ContentControls
    {
        public sealed class Button
        {
            public string Id;
            /// <summary>Clé de texte du libellé.</summary>
            public string Label;
            /// <summary><c>presenter</c> (défaut) : présentateur seul ; <c>actors</c> : qui peut agir (tous en mode Libre).</summary>
            public string For = "presenter";
            /// <summary>Montré seulement si la condition tient.</summary>
            public ContentCondition When;
            /// <summary>Allumé quand la condition tient (ex. le pôle ouvert).</summary>
            public ContentCondition Active;
            /// <summary>Mis en avant quand la condition tient : le geste attendu (ex. le cran d'époque à pousser).</summary>
            public ContentCondition Attention;
            /// <summary>Classe de style (thème de l'XP).</summary>
            public string Class;
            /// <summary>
            /// Aussi proposé dans la bulle, à hauteur des yeux (<c>"bubble": true</c>, ou une condition de plus) : les réponses et
            /// le geste attendu. Il reste sur la barre.
            /// </summary>
            public bool InBubble;
            public ContentCondition BubbleWhen;
        }

        /// <summary>Ligne de consigne montrée sur la barre quand sa condition tient (la première qui tient).</summary>
        public sealed class Hint
        {
            public ContentCondition When;
            /// <summary>Clé de texte.</summary>
            public string Text;
        }

        /// <summary>Id réservé : retour au Hub (montré seulement pour une XP ouverte depuis le Hub, traité sur ce casque).</summary>
        public const string HubId = "hub";
        /// <summary>Id réservé : couper / remettre le son de ce casque.</summary>
        public const string MuteId = "mute";

        public string Bar;
        public readonly List<Button> Buttons = new List<Button>();
        public readonly List<Hint> Hints = new List<Hint>();

        public static ContentControls Read(Dictionary<string, object> o, List<string> problems)
        {
            if (o == null) return null;
            var c = new ContentControls { Bar = MiniJson.Str(o, "bar") };
            var list = MiniJson.Arr(o, "buttons");
            if (list != null)
                foreach (var item in list)
                {
                    var id = MiniJson.Str(item, "id");
                    if (string.IsNullOrEmpty(id))
                    {
                        problems.Add("controlPanel : un bouton sans id.");
                        continue;
                    }
                    var b = new Button
                    {
                        Id = id,
                        Label = MiniJson.Str(item, "label") ?? "btn." + id,
                        For = MiniJson.Str(item, "for") ?? "presenter",
                        Class = MiniJson.Str(item, "class"),
                        When = Cond(MiniJson.Obj(item, "when")),
                        Active = Cond(MiniJson.Obj(item, "active")),
                        Attention = Cond(MiniJson.Obj(item, "attention")),
                        BubbleWhen = Cond(MiniJson.Obj(item, "bubble")),
                    };
                    b.InBubble = b.BubbleWhen != null || (item is Dictionary<string, object> raw && raw.TryGetValue("bubble", out var on) && on is true);
                    if (b.For != "presenter" && b.For != "actors")
                        problems.Add($"controlPanel : bouton {id}, « for » inconnu « {b.For} ».");
                    c.Buttons.Add(b);
                }
            var hints = MiniJson.Arr(o, "hints");
            if (hints != null)
                foreach (var item in hints)
                {
                    var text = MiniJson.Str(item, "text");
                    if (string.IsNullOrEmpty(text))
                    {
                        problems.Add("controlPanel : une consigne sans « text ».");
                        continue;
                    }
                    c.Hints.Add(new Hint { Text = text, When = Cond(MiniJson.Obj(item, "when")) });
                }
            return c;
        }

        /// <summary>La consigne à montrer (clé de texte), null sans consigne.</summary>
        public string HintFor(IContentState state, string role)
        {
            foreach (var h in Hints)
                if (ContentConditions.Holds(h.When, state, role)) return h.Text;
            return null;
        }

        public bool Has(string id)
        {
            foreach (var b in Buttons)
                if (b.Id == id) return true;
            return false;
        }

        static ContentCondition Cond(Dictionary<string, object> o)
        {
            if (o == null) return null;
            var checks = new Dictionary<string, string>();
            foreach (var kv in o) checks[kv.Key] = ContentLoader.Text(kv.Value);
            return new ContentCondition { Checks = checks };
        }

        /// <summary>Les boutons montrés à ce casque, dans l'ordre.</summary>
        public List<Button> Visible(IContentState state, bool presenter, bool canAct, string role)
        {
            var r = new List<Button>();
            foreach (var b in Buttons)
            {
                var allowed = b.For == "actors" ? canAct : presenter;
                if (allowed && ContentConditions.Holds(b.When, state, role)) r.Add(b);
            }
            return r;
        }
    }
}
