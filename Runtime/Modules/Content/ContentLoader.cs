using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Evaveo.MRKit.Json;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Lit <c>content.json</c> en <see cref="ContentDocument"/> et liste ses problèmes (spec §4). Ne lève pas : un JSON
    /// illisible donne un document null et un problème. Les problèmes sont des phrases pour le validateur et la console.
    /// </summary>
    public static class ContentLoader
    {
        public sealed class Result
        {
            /// <summary>Null si le fichier est illisible ou d'une version plus récente que ce code.</summary>
            public ContentDocument Document;
            public readonly List<string> Problems = new List<string>();
            public bool Ok => Document != null && Problems.Count == 0;
        }

        public static Result Load(string json)
        {
            var r = new Result();
            object root;
            try
            {
                root = MiniJson.Parse(json ?? "");
            }
            catch (FormatException e)
            {
                r.Problems.Add(e.Message);
                return r;
            }
            if (!(root is Dictionary<string, object> obj))
            {
                r.Problems.Add("Le contenu doit être un objet JSON.");
                return r;
            }

            var version = (int)(MiniJson.Num(obj, "schemaVersion") ?? 0);
            if (version < 1)
            {
                r.Problems.Add("schemaVersion manquant (attendu : " + ContentDocument.CurrentSchemaVersion + ").");
                return r;
            }
            if (version > ContentDocument.CurrentSchemaVersion)
            {
                r.Problems.Add($"Contenu en version {version}, ce Kit lit jusqu'à la {ContentDocument.CurrentSchemaVersion} : mettre à jour l'APK.");
                return r;
            }

            var doc = new ContentDocument
            {
                SchemaVersion = ContentDocument.CurrentSchemaVersion,
                Board = MiniJson.Str(obj, "board"),
                Texts = MiniJson.Str(obj, "texts"),
                ParticipantsAct = MiniJson.Str(obj, "participants") == "act",
                Tags = Strings(MiniJson.Arr(obj, "tags")),
            };
            if (string.IsNullOrEmpty(doc.Board)) r.Problems.Add("board : maquette manquante.");

            var globals = new Dictionary<string, string>();
            var g = MiniJson.Obj(obj, "globals");
            if (g != null)
                foreach (var kv in g)
                    globals[kv.Key] = Text(kv.Value);
            doc.Globals = globals;

            var entities = new List<ContentEntity>();
            var list = MiniJson.Arr(obj, "entities");
            if (list != null)
                foreach (var item in list)
                {
                    var e = ReadEntity(item, null, doc, r.Problems);
                    if (e != null) entities.Add(e);
                }
            doc.Entities = entities;
            doc.Scenario = ReadScenario(MiniJson.Obj(obj, "scenario"), doc, r.Problems);
            var panels = new List<ContentControls>();
            var single = ContentControls.Read(MiniJson.Obj(obj, "controlPanel"), r.Problems);
            if (single != null) panels.Add(single);
            var many = MiniJson.Arr(obj, "controlPanels");
            if (many != null)
                foreach (var item in many)
                {
                    var c = ContentControls.Read(item as Dictionary<string, object>, r.Problems);
                    if (c != null) panels.Add(c);
                }
            doc.ControlPanels = panels;
            r.Document = doc;
            return r;
        }

        static ContentRemind Remind(Dictionary<string, object> o, string step, List<string> problems)
        {
            if (o == null) return null;
            var remind = new ContentRemind
            {
                After = (float)(MiniJson.Num(o, "after") ?? ContentRemind.DefaultAfter),
                If = Condition(o, $"pas {step}.remind", problems),
                Do = Actions(MiniJson.Arr(o, "do"), $"pas {step}.remind.do", problems),
            };
            if (remind.After < 1f) { problems.Add($"pas {step}.remind : after doit valoir au moins 1 s."); remind.After = 1f; }
            if (remind.Do.Count == 0) problems.Add($"pas {step}.remind : aucune action (do).");
            return remind;
        }

        static ContentAuto Auto(Dictionary<string, object> o, string step, List<string> problems)
        {
            if (o == null) return null;
            var auto = new ContentAuto
            {
                Delay = (float)(MiniJson.Num(o, "delay") ?? ContentAuto.DefaultDelay),
                After = MiniJson.Str(o, "after"),
                If = Condition(o, $"pas {step}.auto", problems),
            };
            if (auto.Delay < 0f) { problems.Add($"pas {step}.auto : delay négatif."); auto.Delay = 0f; }
            var points = new List<string>();
            var arr = MiniJson.Arr(o, "points");
            if (arr != null)
                foreach (var p in arr)
                    if (p is string id && id.Length > 0) points.Add(id);
                    else problems.Add($"pas {step}.auto : points attend des ids d'entités.");
            auto.Points = points;
            var when = MiniJson.Str(o, "when");
            if (when == "always") auto.Always = true;
            else if (when != null && when != "unled") problems.Add($"pas {step}.auto : when « {when} » inconnu (unled, always).");
            if (auto.After != null && !ContentVocabulary.Triggers.Contains(auto.After))
                problems.Add($"pas {step}.auto : after « {auto.After} » n'est pas un déclencheur connu.");
            return auto;
        }

        /// <summary>« chateau_eau » → « ChateauEau » (convention d'ancrage Plateau3D).</summary>
        public static string Pascal(string id)
        {
            var sb = new StringBuilder();
            var up = true;
            foreach (var c in id ?? "")
            {
                if (c == '_' || c == '-' || c == ' ' || c == '.')
                {
                    up = true;
                    continue;
                }
                sb.Append(up ? char.ToUpperInvariant(c) : c);
                up = false;
            }
            return sb.ToString();
        }

        // ---------------------------------------------------------------------------------------------- entités
        static ContentEntity ReadEntity(object item, ContentEntity parent, ContentDocument doc, List<string> problems)
        {
            if (!(item is Dictionary<string, object> o))
            {
                problems.Add("entities : chaque entité doit être un objet.");
                return null;
            }
            var id = MiniJson.Str(o, "id");
            if (string.IsNullOrEmpty(id))
            {
                problems.Add("entities : une entité sans id.");
                return null;
            }
            var e = new ContentEntity
            {
                Id = id,
                Parent = parent,
                Anchor = MiniJson.Str(o, "anchor") ?? "Anchor_" + Pascal(id),
                Tags = Strings(MiniJson.Arr(o, "tags")),
            };
            if (!doc.Index(e)) problems.Add($"entities : id « {id} » en double.");

            var components = new Dictionary<string, object>();
            foreach (var kv in o)
            {
                if (kv.Key == "id" || kv.Key == "anchor" || kv.Key == "tags" || kv.Key == "children") continue;
                if (!ContentVocabulary.Components.Contains(kv.Key))
                    problems.Add($"{id} : composant inconnu « {kv.Key} ».");
                components[kv.Key] = kv.Value;
            }
            e.Components = components;

            if (components.TryGetValue("states", out var states))
            {
                var values = Strings(MiniJson.Arr(states, "values"));
                if (values.Count == 0) problems.Add($"{id} : states sans values.");
                e.StateValues = values;
                var initial = MiniJson.Str(states, "initial");
                if (initial != null && !Contains(values, initial)) problems.Add($"{id} : état initial « {initial} » absent de values.");
                e.InitialState = initial ?? (values.Count > 0 ? values[0] : null);
                e.SelectToggles = states is Dictionary<string, object> so && so.TryGetValue("selectToggles", out var t) && t is bool b && b;
            }

            if (components.ContainsKey("quiz"))
            {
                var quiz = QuizSpec.Read(e);
                var problem = quiz == null ? "quiz doit être un objet" : quiz.Problem();
                if (problem != null) problems.Add($"{id} : {problem}.");
            }

            var children = new List<ContentEntity>();
            var list = MiniJson.Arr(o, "children");
            if (list != null)
                foreach (var c in list)
                {
                    var child = ReadEntity(c, e, doc, problems);
                    if (child != null) children.Add(child);
                }
            e.Children = children;
            return e;
        }

        // --------------------------------------------------------------------------------------------- scénario
        static ContentScenario ReadScenario(Dictionary<string, object> o, ContentDocument doc, List<string> problems)
        {
            var s = new ContentScenario();
            if (o == null) return s;
            s.Start = Actions(MiniJson.Arr(o, "start"), "scenario.start", problems);

            var steps = new List<ContentStep>();
            var ids = new HashSet<string>();
            var list = MiniJson.Arr(o, "steps");
            if (list != null)
                foreach (var item in list)
                {
                    var id = MiniJson.Str(item, "id");
                    if (string.IsNullOrEmpty(id))
                    {
                        problems.Add("scenario.steps : un pas sans id.");
                        continue;
                    }
                    if (!ids.Add(id)) problems.Add($"scenario.steps : id « {id} » en double.");
                    var step = new ContentStep
                    {
                        Id = id,
                        Entity = MiniJson.Str(item, "entity"),
                        Enter = Actions(MiniJson.Arr(item, "enter"), $"pas {id}.enter", problems),
                        Exit = Actions(MiniJson.Arr(item, "exit"), $"pas {id}.exit", problems),
                        Auto = Auto(MiniJson.Obj(item, "auto"), id, problems),
                        Points = StepPoints(MiniJson.Arr(item, "points")),
                        Remind = Remind(MiniJson.Obj(item, "remind"), id, problems),
                    };
                    foreach (var p in step.Points ?? new List<string>())
                        if (doc.Find(p) == null) problems.Add($"pas {id}.points : entité « {p} » inconnue.");
                    if (step.Entity != null && doc.Find(step.Entity) == null)
                        problems.Add($"pas {id} : entité « {step.Entity} » inconnue.");
                    if (step.Auto != null)
                        foreach (var p in step.Auto.Points)
                            if (doc.Find(p) == null) problems.Add($"pas {id}.auto : point « {p} » inconnu (aucune entité).");
                    steps.Add(step);
                }
            s.Steps = steps;

            var rules = new List<ContentRule>();
            list = MiniJson.Arr(o, "rules");
            if (list != null)
                for (var i = 0; i < list.Count; i++)
                {
                    if (!(list[i] is Dictionary<string, object> ro))
                    {
                        problems.Add($"scenario.rules[{i}] : doit être un objet.");
                        continue;
                    }
                    var on = MiniJson.Str(ro, "on");
                    if (on == null || !ContentVocabulary.Triggers.Contains(on))
                        problems.Add($"scenario.rules[{i}] : déclencheur inconnu « {on} ».");
                    var filters = new Dictionary<string, string>();
                    foreach (var kv in ro)
                        if (kv.Key != "on" && kv.Key != "do" && kv.Key != "if")
                            filters[kv.Key] = Text(kv.Value);
                    rules.Add(new ContentRule
                    {
                        On = on,
                        Filters = filters,
                        If = Condition(ro, $"scenario.rules[{i}]", problems),
                        Do = Actions(MiniJson.Arr(ro, "do"), $"scenario.rules[{i}].do", problems),
                    });
                }
            s.Rules = rules;

            CheckReferences(s, doc, problems);
            return s;
        }

        static IReadOnlyList<ContentAction> Actions(List<object> list, string where, List<string> problems)
        {
            var actions = new List<ContentAction>();
            if (list == null) return actions;
            foreach (var item in list)
            {
                if (!(item is Dictionary<string, object> o))
                {
                    problems.Add($"{where} : chaque action doit être un objet.");
                    continue;
                }
                var name = MiniJson.Str(o, "do");
                if (name == null || !ContentVocabulary.Actions.Contains(name))
                    problems.Add($"{where} : action inconnue « {name} ».");
                else if (name == ContentVocabulary.Script)
                    problems.Add($"{where} : action « script » réservée (pas d'interpréteur dans ce Kit).");
                var args = new Dictionary<string, string>();
                foreach (var kv in o)
                    if (kv.Key != "do" && kv.Key != "if")
                        args[kv.Key] = Text(kv.Value);
                actions.Add(new ContentAction { Do = name, Args = args, If = Condition(o, where, problems) });
            }
            return actions;
        }

        static ContentCondition Condition(Dictionary<string, object> o, string where, List<string> problems)
        {
            if (!o.TryGetValue("if", out var v) || v == null) return null;
            if (!(v is Dictionary<string, object> c))
            {
                problems.Add($"{where} : « if » doit être un objet.");
                return null;
            }
            var checks = new Dictionary<string, string>();
            foreach (var kv in c)
            {
                if (!ContentConditions.IsKnown(kv.Key)) problems.Add($"{where} : condition inconnue « {kv.Key} ».");
                checks[kv.Key] = Text(kv.Value);
            }
            return new ContentCondition { Checks = checks };
        }

        /// <summary>Entités, pas et états cités en dur (hors variables « $… ») doivent exister.</summary>
        static void CheckReferences(ContentScenario s, ContentDocument doc, List<string> problems)
        {
            void Check(IEnumerable<ContentAction> actions, string where)
            {
                foreach (var a in actions)
                {
                    var entity = a.Arg("entity");
                    if (entity != null && !entity.StartsWith("$") && doc.Find(entity) == null)
                        problems.Add($"{where} : {a.Do} sur l'entité inconnue « {entity} ».");
                    if (a.Do == ContentVocabulary.GoToStep)
                    {
                        var step = a.Arg("step");
                        if (step != null && !step.StartsWith("$") && s.FindStep(step) == null)
                            problems.Add($"{where} : goToStep vers le pas inconnu « {step} ».");
                    }
                    if (a.Do == ContentVocabulary.Say)
                    {
                        if (entity != null && !entity.StartsWith("$") && doc.Find(entity) is ContentEntity g && !g.Has(GuideSpec.Component))
                            problems.Add($"{where} : say sur « {entity} », qui n'a pas de composant guide.");
                        if (GuideSpec.Lines(a.Arg("lines") ?? a.Arg("line")).Count == 0)
                            problems.Add($"{where} : say sans line ni lines.");
                    }
                    if (a.Do == ContentVocabulary.Point)
                    {
                        if (entity != null && !entity.StartsWith("$") && doc.Find(entity) is ContentEntity pg && !pg.Has(GuideSpec.Component))
                            problems.Add($"{where} : point sur « {entity} », qui n'a pas de composant guide.");
                        var target = a.Arg("target");
                        if (!string.IsNullOrEmpty(target) && !target.StartsWith("$") && doc.Find(target) == null)
                            problems.Add($"{where} : point vers la cible inconnue « {target} ».");
                    }
                    if (a.Do == ContentVocabulary.SetState && entity != null && !entity.StartsWith("$"))
                    {
                        var e = doc.Find(entity);
                        var value = a.Arg("value");
                        if (e != null && !Contains(e.StateValues, value))
                            problems.Add($"{where} : état « {value} » absent des values de « {entity} ».");
                    }
                }
            }
            Check(s.Start, "scenario.start");
            foreach (var step in s.Steps)
            {
                Check(step.Enter, $"pas {step.Id}.enter");
                Check(step.Exit, $"pas {step.Id}.exit");
            }
            for (var i = 0; i < s.Rules.Count; i++)
                Check(s.Rules[i].Do, $"scenario.rules[{i}]");
        }

        // ---------------------------------------------------------------------------------------------- outils
        static List<string> Strings(List<object> list)
        {
            var r = new List<string>();
            if (list == null) return r;
            foreach (var v in list)
                if (v != null) r.Add(Text(v));
            return r;
        }

        static bool Contains(IReadOnlyList<string> list, string value)
        {
            foreach (var v in list)
                if (v == value) return true;
            return false;
        }

        /// <summary>Valeur JSON en texte : null reste null, nombres en culture invariante, booléens en « true » / « false ».</summary>
        internal static string Text(object v) => v switch
        {
            null => null,
            string s => s,
            bool b => b ? "true" : "false",
            double d => d.ToString(CultureInfo.InvariantCulture),
            _ => v.ToString(),
        };

        static List<string> StepPoints(List<object> arr)
        {
            if (arr == null) return null;
            var r = new List<string>();
            if (arr != null)
                foreach (var o in arr)
                    if (o is string p && !string.IsNullOrEmpty(p)) r.Add(p);
            return r;
        }
    }
}
