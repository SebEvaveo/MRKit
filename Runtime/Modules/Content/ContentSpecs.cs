using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Evaveo.MRKit.Json;

namespace Evaveo.MRKit.Content
{
    /// <summary>Composant <c>touch</c> d'une entité : quand son objet arrête le rayon et le doigt.</summary>
    public sealed class TouchSpec
    {
        /// <summary>
        /// <c>"when": "used"</c> : l'objet n'arrête le rayon et le doigt que lorsqu'une règle <c>select</c> lui répond ; le reste
        /// du temps on vise ce qui est derrière. Absent : touchable dès qu'il est visible.
        /// </summary>
        public bool OnlyWhenUsed;

        public static TouchSpec Read(ContentEntity e) => new TouchSpec
        {
            OnlyWhenUsed = e?.Get("touch") is Dictionary<string, object> o && MiniJson.Str(o, "when") == "used",
        };
    }

    /// <summary>Composant <c>poi</c> d'une entité (spec §4.4) : le point posé sur la maquette.</summary>
    public sealed class PoiSpec
    {
        /// <summary>Clé de texte de l'étiquette (vide = pas d'étiquette).</summary>
        public string Label;
        /// <summary>Adresse d'un prefab de point ; vide = celui de l'ancrage s'il en porte un, sinon le point du Kit.</summary>
        public string Prefab;
        /// <summary>Décalage local depuis l'ancrage, en mètres (dans le repère de la maquette).</summary>
        public float[] Offset = { 0f, 0f, 0f };
        /// <summary><c>always</c> (défaut) ou <c>sequence</c> (visite guidée : premier, puis précédent / actif / suivant).</summary>
        public string Visible = "always";
        /// <summary>Condition de visibilité en plus (mêmes clés que <c>if</c>), null = aucune.</summary>
        public ContentCondition VisibleIf;
        /// <summary>Caché tant qu'une fiche est ouverte (il passait devant elle).</summary>
        public bool HideWhenOpen;

        public static PoiSpec Read(ContentEntity e)
        {
            var o = e?.Get("poi") as Dictionary<string, object>;
            if (o == null) return null;
            var spec = new PoiSpec
            {
                Label = MiniJson.Str(o, "label"),
                Prefab = MiniJson.Str(o, "prefab"),
                HideWhenOpen = o.TryGetValue("hideWhenOpen", out var h) && h is bool b && b,
            };
            var offset = MiniJson.Arr(o, "offset");
            if (offset != null && offset.Count == 3)
                for (var i = 0; i < 3; i++)
                    spec.Offset[i] = offset[i] is double d ? (float)d : 0f;
            if (o.TryGetValue("visible", out var v))
            {
                if (v is string s) spec.Visible = s;
                else if (v is Dictionary<string, object> c) spec.VisibleIf = ContentSpecsJson.Condition(c);
            }
            return spec;
        }
    }

    /// <summary>Un chiffre clé d'une fiche : « 13 » + clé de sa légende.</summary>
    public struct FigureSpec
    {
        public string Value;
        public string Label;
        /// <summary>Adresse Addressables d'une icône (Texture2D), facultative.</summary>
        public string Icon;
    }

    /// <summary>Composant <c>panel</c> (spec §4.4) : la fiche accrochée au point.</summary>
    public sealed class PanelSpec
    {
        public string Title;
        /// <summary>Clé du sous-titre (sous le titre), facultatif.</summary>
        public string Subtitle;
        public string Body;
        /// <summary>Adresse Addressables d'une image (Texture2D) montrée quand il n'y a pas de vidéo en cours.</summary>
        public string Image;
        /// <summary>Adresse Addressables de l'icône d'en-tête (Texture2D).</summary>
        public string Icon;
        public readonly List<FigureSpec> Figures = new List<FigureSpec>();
        /// <summary>Encadré sous le contenu (titre + texte, clés), ex. « SERVICE EXPERIS ».</summary>
        public string NoteTitle;
        public string Note;
        /// <summary>Entité dont le média se joue dans la fiche (défaut : l'entité elle-même si elle a <c>media</c>).</summary>
        public string Media;
        /// <summary>Boutons, dans l'ordre ; chacun lance le déclencheur <c>button</c> avec son id.</summary>
        public readonly List<string> Buttons = new List<string>();

        public static PanelSpec Read(ContentEntity e)
        {
            var o = e?.Get("panel") as Dictionary<string, object>;
            if (o == null) return null;
            var spec = new PanelSpec
            {
                Title = MiniJson.Str(o, "title"),
                Body = MiniJson.Str(o, "body"),
                Subtitle = MiniJson.Str(o, "subtitle"),
                Image = MiniJson.Str(o, "image"),
                Icon = MiniJson.Str(o, "icon"),
                NoteTitle = MiniJson.Str(o, "noteTitle"),
                Note = MiniJson.Str(o, "note"),
                Media = MiniJson.Str(o, "media") ?? (e.Has("media") ? e.Id : null),
            };
            var figures = MiniJson.Arr(o, "figures");
            if (figures != null)
                foreach (var f in figures)
                    spec.Figures.Add(new FigureSpec
                    {
                        Value = ContentLoader.Text(f is Dictionary<string, object> fo && fo.TryGetValue("value", out var v) ? v : null),
                        Label = MiniJson.Str(f, "label"),
                        Icon = MiniJson.Str(f, "icon"),
                    });
            var buttons = MiniJson.Arr(o, "buttons");
            if (buttons != null)
                foreach (var b in buttons)
                    if (b is string s) spec.Buttons.Add(s);
            return spec;
        }
    }

    /// <summary>
    /// Composant <c>quiz</c> (spec §4.4) : une question, des réponses, la bonne, l'explication (clés de texte).
    /// <c>kind</c> = <c>choice</c> (défaut) ou <c>trueFalse</c> (deux réponses : vrai / faux). La réponse reste sur le casque.
    /// </summary>
    public sealed class QuizSpec
    {
        public string Question;
        public readonly List<string> Answers = new List<string>();
        public int Right;
        public string Explanation;
        public string Kind = "choice";

        /// <summary>Sondage (<c>"right": -1</c>) : aucune bonne réponse, toute réponse est acceptée et rien n'est jugé.</summary>
        public bool IsPoll => Right < 0;

        public bool IsRight(int answer) => IsPoll || answer == Right;

        public static QuizSpec Read(ContentEntity e)
        {
            var o = e?.Get("quiz") as Dictionary<string, object>;
            if (o == null) return null;
            var spec = new QuizSpec
            {
                Question = MiniJson.Str(o, "question"),
                Explanation = MiniJson.Str(o, "explanation"),
                Kind = MiniJson.Str(o, "kind") ?? "choice",
                Right = (int)(MiniJson.Num(o, "right") ?? 0),
            };
            var answers = MiniJson.Arr(o, "answers");
            if (answers != null)
                foreach (var a in answers)
                    if (a is string s) spec.Answers.Add(s);
            return spec;
        }

        /// <summary>Problème du composant (pour le chargement), null s'il est utilisable.</summary>
        public string Problem()
        {
            if (string.IsNullOrEmpty(Question)) return "quiz sans question";
            var count = Kind == "trueFalse" ? 2 : Answers.Count;
            if (Kind != "trueFalse" && Answers.Count < 2) return "quiz : au moins deux réponses";
            if (Right < -1 || Right >= count) return "quiz : « right » hors des réponses (-1 = sondage)";
            return null;
        }
    }

    static class ContentSpecsJson
    {
        internal static ContentCondition Condition(Dictionary<string, object> c)
        {
            var checks = new Dictionary<string, string>();
            foreach (var kv in c) checks[kv.Key] = ContentLoader.Text(kv.Value);
            return new ContentCondition { Checks = checks };
        }
    }

    /// <summary>
    /// Visibilité d'un point (spec §3) : forçage <c>show</c> / <c>hide</c>, invité en Présentation (rien à toucher),
    /// filtre de thème, fiche ouverte, visite séquencée, condition. Logique pure.
    /// </summary>
    public static class PoiVisibility
    {
        public static bool IsVisible(ContentDocument doc, ContentEntity e, PoiSpec spec, IContentState state, bool canAct, string role)
        {
            if (e == null || spec == null) return false;
            var forced = state.Get(ContentKeys.Visible(e.Id));
            if (forced == "0") return false;
            if (!canAct) return false;
            if (forced == "1") return true;
            var filter = state.Get(ContentKeys.Filter);
            if (!string.IsNullOrEmpty(filter) && !e.Tags.Contains(filter)) return false;
            if (spec.HideWhenOpen && !string.IsNullOrEmpty(state.Get(ContentKeys.Panel))) return false;
            if (spec.Visible == "sequence" && !InSequence(doc, e, state)) return false;
            return ContentConditions.Holds(spec.VisibleIf, state, role);
        }

        /// <summary>Visite séquencée : avant tout pas, le premier ; ensuite le précédent, l'actif et le suivant du dernier pas ouvert.</summary>
        public static bool InSequence(ContentDocument doc, ContentEntity e, IContentState state)
        {
            var steps = doc.Scenario.Steps;
            var mine = -1;
            for (var i = 0; i < steps.Count; i++)
                if (steps[i].Entity == e.Id) mine = i;
            if (mine < 0) return true;   // hors visite : pas concerné
            var last = doc.Scenario.IndexOf(state.Get(ContentKeys.LastStep));
            if (last < 0) return mine == 0;
            return mine >= last - 1 && mine <= last + 1;
        }
    }

    /// <summary>Lecture de nombres d'état (zoom, horloge).</summary>
    public static class ContentNumbers
    {
        public static long Long(string s) =>
            long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
    }
}

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Composant <c>media</c> (spec §4.4) : <c>kind</c> (<c>video</c>, <c>360</c>, <c>audio</c>), <c>clip</c> (adresse
    /// Addressables sans dossier ni extension, sinon chemin StreamingAssets ou URL), extrait <c>start</c> → <c>end</c>
    /// (secondes, 0 = jusqu'au bout), voix off <c>voice</c> (adresse d'un AudioClip) : l'image boucle tant qu'elle parle.
    /// </summary>
    public sealed class MediaSpec
    {
        public string Kind = "video";
        public string Clip;
        public double Start;
        public double End;
        public string Voice;
        /// <summary>Clé de la légende sous le média (source, crédit), facultative.</summary>
        public string Caption;

        public bool Is360 => Kind == "360";

        public static MediaSpec Read(ContentEntity e)
        {
            var o = e?.Get("media") as System.Collections.Generic.Dictionary<string, object>;
            if (o == null) return null;
            var spec = new MediaSpec
            {
                Kind = Evaveo.MRKit.Json.MiniJson.Str(o, "kind") ?? "video",
                Clip = Evaveo.MRKit.Json.MiniJson.Str(o, "clip"),
                Start = Evaveo.MRKit.Json.MiniJson.Num(o, "start") ?? 0,
                End = Evaveo.MRKit.Json.MiniJson.Num(o, "end") ?? 0,
                Voice = Evaveo.MRKit.Json.MiniJson.Str(o, "voice"),
                Caption = Evaveo.MRKit.Json.MiniJson.Str(o, "caption"),
            };
            // Paquet du storyboard : une voix seule s'écrit { kind: audio, clip: VO_… } ; c'est une voix, pas une vidéo.
            if (spec.Kind == "audio" && string.IsNullOrEmpty(spec.Voice))
            {
                spec.Voice = spec.Clip;
                spec.Clip = null;
            }
            return spec;
        }

        /// <summary>Adresse Addressables (pas de dossier, pas d'extension) plutôt que fichier ou URL.</summary>
        public static bool IsAddress(string clip) =>
            !string.IsNullOrEmpty(clip) && clip.IndexOfAny(new[] { '/', '\\', ':' }) < 0 && !System.IO.Path.HasExtension(clip);

        /// <summary>Secondes écoulées depuis le début du média d'après l'état (horloge partagée), 0 sans début connu.</summary>
        public static double Elapsed(IContentState state)
        {
            if (state.Get(ContentKeys.Playing) != "1")
                return ContentNumbers.Long(state.Get(ContentKeys.MediaPos)) / 1000.0;
            var start = ContentNumbers.Long(state.Get(ContentKeys.MediaStart));
            return start > 0 ? System.Math.Max(0, state.NowMs - start) / 1000.0 : 0;
        }
    }
}

namespace Evaveo.MRKit.Content
{
    /// <summary>Composant <c>focus</c> (spec §4.4) : échelle du zoom sur l'entité, point visé (chemin sous l'ancrage, vide = l'ancrage).</summary>
    public sealed class FocusSpec
    {
        public double Scale = 2;
        public string Point;
        /// <summary>Forme de la zone (chemin d'un renderer sous l'ancre) : coupe la maquette à sa forme. Vide = la fenêtre seule.</summary>
        public string Shape;
        /// <summary>Boîtes gardées en plus de la forme (chemins de BoxCollider sous l'ancre).</summary>
        public System.Collections.Generic.List<string> Extend = new System.Collections.Generic.List<string>();

        public static FocusSpec Read(ContentEntity e)
        {
            var o = e?.Get("focus") as System.Collections.Generic.Dictionary<string, object>;
            if (o == null) return null;
            var spec = new FocusSpec
            {
                Scale = System.Math.Max(1, Evaveo.MRKit.Json.MiniJson.Num(o, "scale") ?? 2),
                Point = Evaveo.MRKit.Json.MiniJson.Str(o, "point"),
                Shape = Evaveo.MRKit.Json.MiniJson.Str(o, "shape"),
            };
            if (o.TryGetValue("extend", out var extend) && extend is System.Collections.Generic.List<object> list)
                foreach (var item in list)
                    if (item is string path && path.Length > 0) spec.Extend.Add(path);
            return spec;
        }
    }
}

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Composant <c>card</c> : une carte (accueil, fin) : <c>title</c>, <c>message</c>, <c>detail</c> (clés), <c>voice</c>
    /// (adresse d'un AudioClip), <c>video</c> (adresse ou fichier), <c>buttons</c> (ids ; <c>dismiss</c> ferme une carte
    /// <c>local</c> sur ce casque seulement, <c>replay</c> relance voix et vidéo), <c>primary</c> (bouton mis en avant).
    /// </summary>
    public sealed class CardSpec
    {
        public string Title, Message, Detail, Voice, Video, Primary;
        public bool Local;
        public readonly System.Collections.Generic.List<string> Buttons = new System.Collections.Generic.List<string>();

        public static CardSpec Read(ContentEntity e)
        {
            var o = e?.Get("card") as System.Collections.Generic.Dictionary<string, object>;
            if (o == null) return null;
            var c = new CardSpec
            {
                Title = Evaveo.MRKit.Json.MiniJson.Str(o, "title"),
                Message = Evaveo.MRKit.Json.MiniJson.Str(o, "message"),
                Detail = Evaveo.MRKit.Json.MiniJson.Str(o, "detail"),
                Voice = Evaveo.MRKit.Json.MiniJson.Str(o, "voice"),
                Video = Evaveo.MRKit.Json.MiniJson.Str(o, "video"),
                Primary = Evaveo.MRKit.Json.MiniJson.Str(o, "primary"),
                Local = o.TryGetValue("local", out var l) && l is bool b && b,
            };
            var buttons = Evaveo.MRKit.Json.MiniJson.Arr(o, "buttons");
            if (buttons != null)
                foreach (var x in buttons)
                    if (x is string s) c.Buttons.Add(s);
            return c;
        }
    }
}
