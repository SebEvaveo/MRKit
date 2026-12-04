using System;
using Evaveo.MRKit.Json;
using System.Collections.Generic;
using System.Linq;

namespace Evaveo.MRKit.Plateau3D
{
    /// <summary>
    /// Un pack de points d'intérêt du kit Plateau 3D (<c>packs/*.json</c>) : points (texte, chiffre clé, voix off, média,
    /// questions, quiz), déroulé minuté, quiz de fin. Logique pure, testée. Lit ce que le fichier contient, ne complète rien.
    /// </summary>
    public sealed class Pack
    {
        public sealed class Quiz
        {
            public string Question, Explanation, Fact;
            public List<string> Choices = new();
            public int Answer = -1;
        }

        public sealed class Point
        {
            public string Id, Anchor, Objective, Title, Text, Voice, MediaType, MediaDescription, FurtherReading;
            public string KeyFigure, KeyFigureCaption, KeyFigureFact;
            public double MediaSeconds;
            public List<string> Facts = new();
            public List<string> Epochs = new();
            public List<(string Question, string Answer)> Questions = new();
            public Quiz Quiz;
            public bool VisibleAt(string epoch) => Epochs.Count == 0 || Epochs.Contains(epoch);
        }

        public sealed class Step
        {
            public string Title, Epoch, Instruction;
            public double Minutes;
            public List<string> Points = new();
        }

        public string Id, Title, Type, Audience, GroupSize, Language, Question, FollowUp, Before, After;
        public double Minutes, BeforeMinutes;
        public readonly List<(string Id, string Text)> Objectives = new();
        public readonly List<Point> Points = new();
        public readonly List<Step> Steps = new();
        public readonly List<Quiz> FinalQuiz = new();

        public Point Find(string id) => Points.Find(p => p.Id == id);

        /// <summary>Tous les faits cités par le pack (points, chiffres clés, quiz).</summary>
        public IEnumerable<string> AllFacts() =>
            Points.SelectMany(p => p.Facts.Concat(new[] { p.KeyFigureFact, p.Quiz?.Fact }))
                  .Concat(FinalQuiz.Select(q => q.Fact))
                  .Where(f => !string.IsNullOrEmpty(f)).Distinct();

        public static Pack Parse(string json)
        {
            var r = MiniJson.Parse(json) as Dictionary<string, object> ?? throw new FormatException("JSON : un objet est attendu à la racine.");
            var p = new Pack
            {
                Id = MiniJson.Str(r, "id"), Title = MiniJson.Str(r, "titre"), Type = MiniJson.Str(r, "type_pack"),
                Audience = MiniJson.Str(r, "public"), GroupSize = MiniJson.Str(r, "taille_groupe"), Language = MiniJson.Str(r, "langue"),
                Question = MiniJson.Str(r, "question_fil_rouge"), FollowUp = MiniJson.Str(r, "prolongement"),
                Minutes = MiniJson.Num(r, "duree_min") ?? 0,
            };
            foreach (var o in MiniJson.Arr(r, "objectifs") ?? new List<object>())
                p.Objectives.Add((MiniJson.Str(o, "id"), MiniJson.Str(o, "texte")));
            foreach (var o in MiniJson.Arr(r, "points") ?? new List<object>())
                p.Points.Add(ReadPoint(o));
            var d = MiniJson.Obj(r, "deroule");
            p.Before = MiniJson.Str(MiniJson.Obj(d, "avant"), "texte");
            p.BeforeMinutes = MiniJson.Num(MiniJson.Obj(d, "avant"), "duree_min") ?? 0;
            p.After = MiniJson.Str(MiniJson.Obj(d, "apres"), "texte");
            foreach (var o in MiniJson.Arr(d, "etapes") ?? new List<object>())
                p.Steps.Add(new Step
                {
                    Title = MiniJson.Str(o, "titre"), Epoch = MiniJson.Str(o, "epoque"), Instruction = MiniJson.Str(o, "consigne"),
                    Minutes = MiniJson.Num(o, "duree_min") ?? 0, Points = Strings(MiniJson.Arr(o, "points")),
                });
            foreach (var o in MiniJson.Arr(r, "quiz") ?? new List<object>())
                p.FinalQuiz.Add(ReadQuiz(o));
            return p;
        }

        static Point ReadPoint(object o)
        {
            var cc = MiniJson.Obj(o, "chiffre_cle");
            var m = MiniJson.Obj(o, "media");
            var pt = new Point
            {
                Id = MiniJson.Str(o, "id"), Anchor = MiniJson.Str(o, "ancrage"), Objective = MiniJson.Str(o, "objectif"),
                Title = MiniJson.Str(o, "titre"), Text = MiniJson.Str(o, "texte"), Voice = MiniJson.Str(o, "voix_off"),
                FurtherReading = MiniJson.Str(o, "pour_aller_plus_loin"),
                KeyFigure = MiniJson.Str(cc, "valeur"), KeyFigureCaption = MiniJson.Str(cc, "legende"), KeyFigureFact = MiniJson.Str(cc, "fait"),
                MediaType = MiniJson.Str(m, "type"), MediaDescription = MiniJson.Str(m, "description"), MediaSeconds = MiniJson.Num(m, "duree_s") ?? 0,
                Facts = Strings(MiniJson.Arr(o, "faits")), Epochs = Strings(MiniJson.Arr(o, "epoques")),
            };
            foreach (var q in MiniJson.Arr(o, "questions") ?? new List<object>())
                pt.Questions.Add((MiniJson.Str(q, "question"), MiniJson.Str(q, "reponse")));
            var quiz = MiniJson.Obj(o, "quiz");
            if (quiz != null) pt.Quiz = ReadQuiz(quiz);
            return pt;
        }

        static Quiz ReadQuiz(object o) => new()
        {
            Question = MiniJson.Str(o, "question"), Explanation = MiniJson.Str(o, "explication"), Fact = MiniJson.Str(o, "fait"),
            Choices = Strings(MiniJson.Arr(o, "choix")), Answer = (int)(MiniJson.Num(o, "reponse") ?? -1),
        };

        static List<string> Strings(List<object> l) => l == null ? new List<string>() : l.OfType<string>().ToList();
    }

    /// <summary>La base de faits du kit (<c>faits.json</c>) : statut et relecture de chaque fait. Logique pure.</summary>
    public sealed class Facts
    {
        public sealed class Fact
        {
            public string Id, Statement, Status, Certainty, ReviewedBy, SourceTitle;
            /// <summary>Prêt pour diffusion : sourcé et relu par un spécialiste.</summary>
            public bool Ready => Status == "source" && !string.IsNullOrEmpty(ReviewedBy);
        }

        public readonly Dictionary<string, Fact> ById = new();

        public static Facts Parse(string json)
        {
            var r = MiniJson.Parse(json);
            var f = new Facts();
            foreach (var o in MiniJson.Arr(r, "faits") ?? (r as List<object>) ?? new List<object>())
            {
                var x = new Fact
                {
                    Id = MiniJson.Str(o, "id"), Statement = MiniJson.Str(o, "enonce"), Status = MiniJson.Str(o, "statut"),
                    Certainty = MiniJson.Str(o, "certitude"), ReviewedBy = MiniJson.Str(o, "valide_par"),
                    SourceTitle = MiniJson.Str(MiniJson.Obj(o, "source"), "titre"),
                };
                if (x.Id != null) f.ById[x.Id] = x;
            }
            return f;
        }

        /// <summary>Vrai si tous les faits cités sont prêts (sinon : « Version de travail »). Un fait inconnu n'est pas prêt.</summary>
        public bool AllReady(IEnumerable<string> ids) => ids.All(id => ById.TryGetValue(id, out var f) && f.Ready);
    }
}
