using System;
using Evaveo.MRKit.Json;
using System.Collections.Generic;
using System.Globalization;

namespace Evaveo.MRKit.Plateau3D
{
    /// <summary>
    /// La carte d'une expérience Plateau 3D (<c>carte.json</c> du kit) : époques du curseur, ancrages et leur état à chaque
    /// époque, échelle. Logique pure, testée. Le fichier fait foi : la lecture signale ce qui manque, elle ne le devine pas.
    /// </summary>
    public sealed class Carte
    {
        public sealed class Epoch
        {
            public string Id, Label, Period;
        }

        public sealed class Anchor
        {
            public string Id, Label;
            /// <summary>Facteur d'agrandissement déclaré (1 = échelle générale).</summary>
            public double Factor = 1;
            /// <summary>Un état par époque, dans l'ordre de <see cref="Epochs"/>.</summary>
            public AnchorState[] States;
        }

        public string Id, Title;
        /// <summary>Dénominateur de l'échelle générale (830 pour 1:830) ; 0 si absent.</summary>
        public double Denominator;
        /// <summary>Phrase d'échelle affichée au public.</summary>
        public string ScaleNotice;
        public readonly List<Epoch> Epochs = new();
        public readonly List<Anchor> Anchors = new();
        /// <summary>Problèmes relevés à la lecture (état inconnu, époque manquante…) ; vide = carte propre.</summary>
        public readonly List<string> Problems = new();

        public int EpochIndex(string id) => Epochs.FindIndex(e => e.Id == id);
        public Anchor Find(string anchorId) => Anchors.Find(a => a.Id == anchorId);

        public AnchorState StateOf(string anchorId, string epochId)
        {
            var a = Find(anchorId);
            var i = EpochIndex(epochId);
            return a == null || i < 0 || a.States == null || i >= a.States.Length ? AnchorState.Absent : a.States[i];
        }

        /// <summary>Lit le texte de <c>carte.json</c>. Lève <see cref="FormatException"/> si ce n'est pas du JSON.</summary>
        public static Carte Parse(string json)
        {
            var root = MiniJson.Parse(json) as Dictionary<string, object>
                       ?? throw new FormatException("JSON : un objet est attendu à la racine.");
            var c = new Carte { Id = MiniJson.Str(root, "id"), Title = MiniJson.Str(root, "titre") };

            var ech = MiniJson.Obj(root, "echelle");
            c.Denominator = MiniJson.Num(ech, "denominateur") ?? 0;
            c.ScaleNotice = MiniJson.Str(ech, "avertissement") ?? MiniJson.Str(root, "avertissement");
            if (c.Denominator <= 0) c.Problems.Add("échelle : « denominateur » absent");

            foreach (var e in MiniJson.Arr(root, "epoques") ?? new List<object>())
                c.Epochs.Add(new Epoch { Id = MiniJson.Str(e, "id"), Label = MiniJson.Str(e, "libelle"), Period = MiniJson.Str(e, "periode") });
            if (c.Epochs.Count == 0) c.Problems.Add("aucune époque");

            foreach (var o in MiniJson.Arr(root, "ancrages") ?? new List<object>())
            {
                var a = new Anchor
                {
                    Id = MiniJson.Str(o, "id"),
                    Label = MiniJson.Str(o, "libelle"),
                    Factor = MiniJson.Num(MiniJson.Obj(o, "echelle"), "facteur") ?? 1,
                    States = new AnchorState[c.Epochs.Count],
                };
                var etats = MiniJson.Obj(o, "etats");
                for (var i = 0; i < c.Epochs.Count; i++)
                {
                    var raw = MiniJson.Str(etats, c.Epochs[i].Id);
                    if (raw == null)
                        c.Problems.Add($"{a.Id} : pas d'état pour l'époque {c.Epochs[i].Id}");
                    else if (!AnchorStates.TryParse(raw, out a.States[i]))
                        c.Problems.Add($"{a.Id} : état inconnu « {raw} » ({c.Epochs[i].Id})");
                }
                if (a.Factor <= 0)
                {
                    c.Problems.Add($"{a.Id} : facteur {a.Factor.ToString(CultureInfo.InvariantCulture)} invalide, 1 retenu");
                    a.Factor = 1;
                }
                c.Anchors.Add(a);
            }
            return c;
        }
    }
}
