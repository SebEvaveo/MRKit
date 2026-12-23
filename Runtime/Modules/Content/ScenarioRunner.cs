using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Joue le scénario d'un <see cref="ContentDocument"/> (spec §4.6) : reçoit les déclencheurs, vérifie les règles et
    /// leurs conditions, exécute les actions. **Toute action est une écriture de clés d'état** (<see cref="ContentKeys"/>) :
    /// les systèmes d'affichage (points, fiches, médias, zoom, états) ne font que montrer l'état, sur chaque casque.
    /// Ne tourne que sur le casque qui a la main (<see cref="ContentAuthority.CanAct"/>). Logique pure.
    /// </summary>
    public sealed class ScenarioRunner
    {
        /// <summary>Au-delà, une boucle de déclencheurs (pas qui relance un pas…) est coupée et signalée.</summary>
        public const int MaxDepth = 16;

        readonly ContentDocument m_Doc;
        readonly IContentState m_State;
        readonly Func<string> m_Role;
        int m_Depth;
        // Pas autonome : pas suivi, et son déclencheur « after » a-t-il eu lieu (mémoire de ce casque).
        string m_AutoStep;
        bool m_AutoWaitDone;
        // Dernière valeur annoncée par stateChanged, par clé : un changement venu d'ailleurs ne la relance pas.
        readonly Dictionary<string, string> m_Announced = new Dictionary<string, string>();

        public ScenarioRunner(ContentDocument doc, IContentState state, Func<string> role = null)
        {
            m_Doc = doc ?? throw new ArgumentNullException(nameof(doc));
            m_State = state ?? throw new ArgumentNullException(nameof(state));
            m_Role = role ?? (() => null);
        }

        public ContentDocument Document => m_Doc;
        public IContentState State => m_State;

        /// <summary>Problème à l'exécution (entité ou valeur inattendue, boucle) ; le scénario continue.</summary>
        public event Action<string> Problem;

        /// <summary>
        /// Départ : pose les états globaux et initiaux absents, puis joue <c>scenario.start</c> et le déclencheur
        /// <c>start</c> **une seule fois par session** (une reprise d'hôte ou un retour ne les rejoue pas).
        /// </summary>
        public void Begin()
        {
            foreach (var kv in m_Doc.Globals)
                if (string.IsNullOrEmpty(m_State.Get(ContentKeys.Global(kv.Key))))
                {
                    m_Announced[ContentKeys.Global(kv.Key)] = kv.Value;
                    m_State.Set(ContentKeys.Global(kv.Key), kv.Value);
                }
            foreach (var e in m_Doc.AllEntities)
                if (e.InitialState != null && string.IsNullOrEmpty(m_State.Get(ContentKeys.State(e.Id))))
                {
                    m_Announced[ContentKeys.State(e.Id)] = e.InitialState;
                    m_State.Set(ContentKeys.State(e.Id), e.InitialState);
                }
            if (m_State.Get(ContentKeys.Started) == "1") return;
            m_State.Set(ContentKeys.Started, "1");
            Run(m_Doc.Scenario.Start, Vars());
            Fire(ContentVocabulary.Start);
        }

        /// <summary>L'entité a été touchée ou visée : bascule son état si <c>selectToggles</c>, puis déclencheur <c>select</c>.</summary>
        public void Select(string entity)
        {
            var e = m_Doc.Find(entity);
            if (e == null)
            {
                Problem?.Invoke($"select : entité inconnue « {entity} ».");
                return;
            }
            if (e.SelectToggles) ToggleState(e);
            Fire(ContentVocabulary.Select, ("entity", entity));
        }

        /// <summary>
        /// Toucher cette entité ferait quelque chose maintenant : bascule d'état, ou une règle <c>select</c> dont la condition tient.
        /// </summary>
        public bool Answers(string entity)
        {
            var e = m_Doc.Find(entity);
            if (e == null) return false;
            if (e.SelectToggles) return true;
            var map = new Dictionary<string, string> { ["entity"] = entity };
            foreach (var rule in m_Doc.Scenario.Rules)
                if (rule.On == ContentVocabulary.Select && Matches(rule.Filters, map) && ContentConditions.Holds(rule.If, m_State, m_Role()))
                    return true;
            return false;
        }

        /// <summary>Un bouton (panneau de contrôle, fiche) a été pressé.</summary>
        public void Button(string id, string entity = null) =>
            Fire(ContentVocabulary.Button, ("id", id), ("entity", entity ?? m_State.Get(ContentKeys.Panel)));

        /// <summary>Un média est arrivé au bout.</summary>
        public void MediaEnded(string entity, string kind)
        {
            // Un média fini ne joue plus : arrêté à sa fin (sinon un pas autonome attendait le silence pour toujours).
            if (entity == m_State.Get(ContentKeys.Media)) Pause();
            Fire(ContentVocabulary.MediaEnd, ("entity", entity), ("kind", kind));
        }

        /// <summary>Un déclencheur, avec ses arguments (comparés aux filtres des règles).</summary>
        public void Fire(string trigger, params (string key, string value)[] args)
        {
            if (!Enter($"déclencheur {trigger}")) return;
            try
            {
                var current = SyncAuto();
                if (current?.Auto?.After == trigger) m_AutoWaitDone = true;
                // Un geste (toucher, bouton, réponse) remet le compte de la relance à zéro.
                if (trigger == ContentVocabulary.Select || trigger == ContentVocabulary.Button || trigger == ContentVocabulary.QuizAnswered)
                    m_State.Set(ContentKeys.RemindNext, null);
                if (trigger == ContentVocabulary.Select && current != null)
                    foreach (var (k, v) in args)
                        if (k == "entity" && v != null) MarkSeen(v);
                var map = new Dictionary<string, string>();
                foreach (var (k, v) in args) map[k] = v;
                // Les règles qui s'appliquent sont choisies au moment du déclencheur : une règle ne rend pas vraie la
                // condition d'une autre pendant la même passe (« lecture » puis « pause » sur le même bouton).
                var matched = new List<ContentRule>();
                foreach (var rule in m_Doc.Scenario.Rules)
                    if (rule.On == trigger && Matches(rule.Filters, map) && ContentConditions.Holds(rule.If, m_State, m_Role()))
                        matched.Add(rule);
                foreach (var rule in matched)
                {
                    var vars = Vars();
                    if (map.TryGetValue("entity", out var entity)) vars[ContentVocabulary.VarEntity] = entity;
                    Run(rule.Do, vars);
                }
            }
            finally
            {
                m_Depth--;
            }
        }

        // ------------------------------------------------------------------------------------------- actions
        void Run(IEnumerable<ContentAction> actions, Dictionary<string, string> vars)
        {
            foreach (var a in actions)
                if (ContentConditions.Holds(a.If, m_State, m_Role()))
                    Execute(a, vars);
        }

        /// <summary>Exécute une action (outils, tests). Arguments « $… » remplacés par les variables du moment.</summary>
        public void Execute(ContentAction a, IReadOnlyDictionary<string, string> vars = null)
        {
            var v = vars ?? Vars();
            string Arg(string name) => Resolve(a.Arg(name), v);
            string EntityArg() => a.HasArg("entity") ? Arg("entity") : Resolve(ContentVocabulary.VarEntity, v);

            switch (a.Do)
            {
                case ContentVocabulary.GoToStep: GoToStep(Arg("step")); break;
                case ContentVocabulary.Next: Move(+1); break;
                case ContentVocabulary.Previous: Move(-1); break;
                case ContentVocabulary.EndTour: GoToStep(null); break;
                case ContentVocabulary.OpenPanel: SetIfEntity(ContentKeys.Panel, EntityArg(), a.Do); break;
                case ContentVocabulary.ClosePanel:
                    m_State.Set(ContentKeys.Panel, null);
                    m_State.Set(ContentKeys.Closed, m_State.NowMs.ToString(CultureInfo.InvariantCulture));
                    break;
                case ContentVocabulary.PlayMedia:
                    var media = EntityArg();
                    if (!Known(media, a.Do)) break;
                    m_State.Set(ContentKeys.Media, media);
                    m_State.Set(ContentKeys.MediaPos, null);
                    m_State.Set(ContentKeys.MediaStart, m_State.NowMs.ToString(CultureInfo.InvariantCulture));
                    m_State.Set(ContentKeys.Playing, "1");
                    break;
                case ContentVocabulary.PauseMedia: Pause(); break;
                case ContentVocabulary.ResumeMedia: Resume(); break;
                case ContentVocabulary.TogglePlay:
                    if (string.IsNullOrEmpty(m_State.Get(ContentKeys.Media)))
                    {
                        var m = EntityArg();
                        if (!Known(m, a.Do)) break;
                        m_State.Set(ContentKeys.Media, m);
                        m_State.Set(ContentKeys.MediaPos, null);
                        m_State.Set(ContentKeys.MediaStart, m_State.NowMs.ToString(CultureInfo.InvariantCulture));
                        m_State.Set(ContentKeys.Playing, "1");
                    }
                    else if (m_State.Get(ContentKeys.Playing) == "1") Pause();
                    else Resume();
                    break;
                case ContentVocabulary.StopMedia:
                    m_State.Set(ContentKeys.Playing, null);
                    m_State.Set(ContentKeys.MediaStart, null);
                    m_State.Set(ContentKeys.MediaPos, null);
                    m_State.Set(ContentKeys.Media, null);
                    break;
                case ContentVocabulary.Focus:
                    if (!SetIfEntity(ContentKeys.Focus, EntityArg(), a.Do)) break;
                    m_State.Set(ContentKeys.Zoom, "1");
                    break;
                case ContentVocabulary.Unfocus:
                    m_State.Set(ContentKeys.Focus, null);
                    m_State.Set(ContentKeys.Zoom, null);
                    break;
                case ContentVocabulary.Zoom:
                    int.TryParse(m_State.Get(ContentKeys.Zoom), NumberStyles.Integer, CultureInfo.InvariantCulture, out var level);
                    int.TryParse(Arg("by") ?? "1", NumberStyles.Integer, CultureInfo.InvariantCulture, out var by);
                    level = Math.Max(0, level + by);
                    m_State.Set(ContentKeys.Zoom, level == 0 ? null : level.ToString(CultureInfo.InvariantCulture));
                    break;
                case ContentVocabulary.SetState:
                    if (a.HasArg("global")) SetGlobal(Arg("global"), Arg("value"));
                    else SetState(m_Doc.Find(EntityArg()), Arg("value"), a.Do);
                    break;
                case ContentVocabulary.ToggleState:
                    var target = m_Doc.Find(EntityArg());
                    if (target == null) Problem?.Invoke($"toggleState : entité inconnue « {EntityArg()} ».");
                    else ToggleState(target);
                    break;
                case ContentVocabulary.Show: SetIfEntity(ContentKeys.Visible(EntityArg()), EntityArg(), a.Do, "1"); break;
                case ContentVocabulary.Hide: SetIfEntity(ContentKeys.Visible(EntityArg()), EntityArg(), a.Do, "0"); break;
                case ContentVocabulary.SetFilter:
                    var tag = Arg("tag");
                    if (m_State.Get(ContentKeys.Filter) == (string.IsNullOrEmpty(tag) ? null : tag)) break;
                    m_State.Set(ContentKeys.Filter, tag);
                    Fire(ContentVocabulary.FilterChanged, ("tag", tag));
                    break;
                case ContentVocabulary.OpenQuiz: SetIfEntity(ContentKeys.Quiz, EntityArg(), a.Do); break;
                case ContentVocabulary.CloseQuiz: m_State.Set(ContentKeys.Quiz, null); break;
                case ContentVocabulary.OpenCard: SetIfEntity(ContentKeys.Card, EntityArg(), a.Do); break;
                case ContentVocabulary.CloseCard: m_State.Set(ContentKeys.Card, null); break;
                case ContentVocabulary.ResetTour:
                    GoToStep(null);
                    m_State.Set(ContentKeys.LastStep, null);
                    break;
                case ContentVocabulary.Say:
                    var guide = EntityArg();
                    var g = m_Doc.Find(guide);
                    if (g == null || !g.Has(GuideSpec.Component))
                    {
                        Problem?.Invoke($"say : « {guide} » n'est pas un guide (composant guide).");
                        break;
                    }
                    var lines = GuideSpec.Lines(Arg("lines") ?? Arg("line"));
                    if (lines.Count == 0)
                    {
                        Problem?.Invoke($"say : aucune réplique pour « {guide} ».");
                        break;
                    }
                    // « queue » : si un autre guide parle déjà, attendre la fin de sa voix au lieu de la couper.
                    if (Arg("queue") == "true" && !string.IsNullOrEmpty(m_State.Get(ContentKeys.Speaker)))
                    {
                        var pending = m_State.Get(ContentKeys.SayQueue);
                        var items = new List<string>();
                        foreach (var l in lines) items.Add(guide + "|" + l);
                        var add = string.Join(";", items);
                        m_State.Set(ContentKeys.SayQueue, string.IsNullOrEmpty(pending) ? add : pending + ";" + add);
                        break;
                    }
                    StartLine(guide, lines[0], GuideSpec.Join(lines, 1));
                    break;
                case ContentVocabulary.StopSay:
                    ClearSpeech();
                    m_State.Set(ContentKeys.SayQueue, null);
                    break;
                case ContentVocabulary.Point:
                    var pointer = EntityArg();
                    var pg = m_Doc.Find(pointer);
                    if (pg == null || !pg.Has(GuideSpec.Component))
                    {
                        Problem?.Invoke($"point : « {pointer} » n'est pas un guide (composant guide).");
                        break;
                    }
                    var aimAt = Arg("target");
                    if (!string.IsNullOrEmpty(aimAt) && m_Doc.Find(aimAt) == null)
                    {
                        Problem?.Invoke($"point : cible inconnue « {aimAt} ».");
                        break;
                    }
                    m_State.Set(ContentKeys.Pointing(pointer), string.IsNullOrEmpty(aimAt) ? null : aimAt);
                    break;
                case ContentVocabulary.SetMode:
                    var mode = Arg("mode");
                    if (mode != ContentKeys.ModeFree && mode != ContentKeys.ModePresentation)
                    {
                        Problem?.Invoke($"setMode : mode inconnu « {mode} ».");
                        break;
                    }
                    m_State.Set(ContentKeys.Mode, mode == ContentKeys.ModePresentation ? null : mode);
                    break;
                default:
                    Problem?.Invoke($"action non exécutable « {a.Do} ».");
                    break;
            }
        }

        // -------------------------------------------------------------------------------------------- média
        /// <summary>Pause : garde la position (ms depuis le début) pour reprendre au même endroit sur tous les casques.</summary>
        void Pause()
        {
            if (m_State.Get(ContentKeys.Playing) != "1") return;
            var start = ContentNumbers.Long(m_State.Get(ContentKeys.MediaStart));
            var pos = start > 0 ? Math.Max(0, m_State.NowMs - start) : 0;
            m_State.Set(ContentKeys.MediaPos, pos.ToString(CultureInfo.InvariantCulture));
            m_State.Set(ContentKeys.Playing, "0");
        }

        /// <summary>Reprise : le début est recalé pour que la position reste celle de la pause.</summary>
        void Resume()
        {
            if (string.IsNullOrEmpty(m_State.Get(ContentKeys.Media)) || m_State.Get(ContentKeys.Playing) == "1") return;
            var pos = ContentNumbers.Long(m_State.Get(ContentKeys.MediaPos));
            m_State.Set(ContentKeys.MediaStart, (m_State.NowMs - pos).ToString(CultureInfo.InvariantCulture));
            m_State.Set(ContentKeys.MediaPos, null);
            m_State.Set(ContentKeys.Playing, "1");
        }

        // ------------------------------------------------------------------------------------------- guides
        /// <summary>
        /// La réplique <paramref name="line"/> du guide <paramref name="entity"/> est finie : la suivante de la file part,
        /// puis déclencheur <c>lineEnd</c> (<c>last</c> = « true » si la file est vide). Ignoré si ce n'est plus la réplique en cours.
        /// </summary>
        public void LineEnded(string entity, string line)
        {
            if (string.IsNullOrEmpty(entity) || m_State.Get(ContentKeys.Speaker) != entity || m_State.Get(ContentKeys.Line) != line) return;
            var queue = GuideSpec.Lines(m_State.Get(ContentKeys.LineQueue));
            if (queue.Count > 0) StartLine(entity, queue[0], GuideSpec.Join(queue, 1));
            else ClearSpeech();
            Fire(ContentVocabulary.LineEnd, ("entity", entity), ("line", line), ("last", queue.Count == 0 ? "true" : "false"));
            if (string.IsNullOrEmpty(m_State.Get(ContentKeys.Speaker))) StartPending();
        }

        /// <summary>Plus personne ne parle : la première réplique en attente (<c>say</c> + <c>queue</c>) part.</summary>
        void StartPending()
        {
            var pending = m_State.Get(ContentKeys.SayQueue);
            if (string.IsNullOrEmpty(pending)) return;
            var cut = pending.IndexOf(';');
            var head = cut < 0 ? pending : pending.Substring(0, cut);
            m_State.Set(ContentKeys.SayQueue, cut < 0 ? null : pending.Substring(cut + 1));
            var bar = head.IndexOf('|');
            if (bar <= 0 || bar == head.Length - 1) { StartPending(); return; }
            StartLine(head.Substring(0, bar), head.Substring(bar + 1), null);
        }

        void StartLine(string entity, string line, string queue)
        {
            m_State.Set(ContentKeys.Speaker, entity);
            m_State.Set(ContentKeys.Line, line);
            m_State.Set(ContentKeys.LineQueue, string.IsNullOrEmpty(queue) ? null : queue);
            m_State.Set(ContentKeys.LineStart, m_State.NowMs.ToString(CultureInfo.InvariantCulture));
        }

        void ClearSpeech()
        {
            m_State.Set(ContentKeys.LineStart, null);
            m_State.Set(ContentKeys.LineQueue, null);
            m_State.Set(ContentKeys.Line, null);
            m_State.Set(ContentKeys.Speaker, null);
        }

        // ---------------------------------------------------------------------------------------------- pas
        /// <summary>Change de pas : sortie de l'ancien (actions, <c>stepExit</c>), puis entrée du nouveau. Null = fin de visite.</summary>
        public void GoToStep(string id)
        {
            if (string.IsNullOrEmpty(id)) id = null;
            var next = m_Doc.Scenario.FindStep(id);
            if (id != null && next == null)
            {
                Problem?.Invoke($"goToStep : pas inconnu « {id} ».");
                return;
            }
            var currentId = m_State.Get(ContentKeys.Step);
            if (currentId == id) return;
            if (!Enter($"goToStep {id}")) return;
            try
            {
                var current = m_Doc.Scenario.FindStep(currentId);
                if (current != null)
                {
                    Run(current.Exit, Vars(current.Entity));
                    Fire(ContentVocabulary.StepExit, ("step", current.Id), ("entity", current.Entity));
                }
                m_State.Set(ContentKeys.Step, id);
                m_State.Set(ContentKeys.AutoNext, null);
                m_State.Set(ContentKeys.RemindNext, null);
                m_AutoStep = id;
                m_AutoWaitDone = next?.Auto?.After == null;
                m_State.Set(ContentKeys.Seen, null);
                m_State.Set(ContentKeys.Done, next?.Points != null && next.Points.Count > 0 ? "0" : null);
                foreach (var e in m_Doc.AllEntities)   // les guides baissent le bras
                    if (e.Has(GuideSpec.Component) && !string.IsNullOrEmpty(m_State.Get(ContentKeys.Pointing(e.Id))))
                        m_State.Set(ContentKeys.Pointing(e.Id), null);
                if (next == null) return;
                m_State.Set(ContentKeys.LastStep, id);
                Run(next.Enter, Vars(next.Entity));
                Fire(ContentVocabulary.StepEnter, ("step", next.Id), ("entity", next.Entity));
            }
            finally
            {
                m_Depth--;
            }
        }

        void Move(int delta)
        {
            var steps = m_Doc.Scenario.Steps;
            if (steps.Count == 0) return;
            var i = m_Doc.Scenario.IndexOf(m_State.Get(ContentKeys.Step));
            var target = i < 0 ? (delta > 0 ? 0 : -1) : i + delta;
            GoToStep(target >= 0 && target < steps.Count ? steps[target].Id : null);
        }

        // -------------------------------------------------------------------------------------------- états
        void SetState(ContentEntity e, string value, string action)
        {
            if (e == null)
            {
                Problem?.Invoke($"{action} : entité inconnue.");
                return;
            }
            if (!e.StateValues.Contains(value))
            {
                Problem?.Invoke($"{action} : état « {value} » absent des values de « {e.Id} ».");
                return;
            }
            var key = ContentKeys.State(e.Id);
            if (m_State.Get(key) == value) return;
            m_Announced[key] = value;
            m_State.Set(key, value);
            Fire(ContentVocabulary.StateChanged, ("entity", e.Id), ("value", value));
        }

        void ToggleState(ContentEntity e)
        {
            var values = e.StateValues;
            if (values.Count == 0)
            {
                Problem?.Invoke($"toggleState : « {e.Id} » n'a pas de composant states.");
                return;
            }
            var i = -1;
            var current = m_State.Get(ContentKeys.State(e.Id)) ?? e.InitialState;
            for (var k = 0; k < values.Count; k++)
                if (values[k] == current) i = k;
            SetState(e, values[(i + 1) % values.Count], "toggleState");
        }

        void SetGlobal(string name, string value)
        {
            if (string.IsNullOrEmpty(name)) return;
            var key = ContentKeys.Global(name);
            if (m_State.Get(key) == (string.IsNullOrEmpty(value) ? null : value)) return;
            m_Announced[key] = string.IsNullOrEmpty(value) ? null : value;
            m_State.Set(key, value);
            Fire(ContentVocabulary.StateChanged, ("global", name), ("value", value));
        }

        /// <summary>
        /// Une clé d'état a changé hors du scénario (curseur d'époques, autre module, demande d'un participant) : un état
        /// global ou d'entité lève <c>stateChanged</c> comme s'il venait d'une action. Une valeur déjà annoncée est ignorée
        /// (l'écho de ce que le scénario vient d'écrire).
        /// </summary>
        public void ExternalChange(string key, string value)
        {
            if (string.IsNullOrEmpty(value)) value = null;
            var global = ContentKeys.TryGlobal(key, out var name);
            var entity = !global && ContentKeys.TryStateEntity(key, out var id) ? id : null;
            if (!global && entity == null) return;
            if (m_Announced.TryGetValue(key, out var last) && last == value) return;
            m_Announced[key] = value;
            if (global) Fire(ContentVocabulary.StateChanged, ("global", name), ("value", value));
            else Fire(ContentVocabulary.StateChanged, ("entity", entity), ("value", value));
        }

        /// <summary>Points vus pendant le pas en cours (clé partagée <see cref="ContentKeys.Seen"/>).</summary>
        public IReadOnlyList<string> SeenPoints => GuideSpec.Lines(m_State.Get(ContentKeys.Seen));

        void MarkSeen(string entity)
        {
            var seen = GuideSpec.Lines(m_State.Get(ContentKeys.Seen));
            if (seen.Contains(entity)) return;
            var list = new List<string>(seen) { entity };
            m_State.Set(ContentKeys.Seen, GuideSpec.Join(list, 0));
            var step = m_Doc.Scenario.FindStep(m_State.Get(ContentKeys.Step));
            if (step?.Points != null && step.Points.Count > 0)
            {
                var all = true;
                foreach (var p in step.Points) if (!list.Contains(p)) all = false;
                m_State.Set(ContentKeys.Done, all ? "1" : "0");
            }
        }

        /// <summary>
        /// Points qui doivent attirer l'œil maintenant : ceux du pas (<c>auto.points</c>) pas encore vus, et ceux que
        /// désigne un guide. Lu par l'affichage sur chaque casque.
        /// </summary>
        public static HashSet<string> AttentionPoints(ContentDocument doc, IContentState state)
        {
            var set = new HashSet<string>();
            var step = doc.Scenario.FindStep(state.Get(ContentKeys.Step));
            if (step != null)
            {
                var seen = GuideSpec.Lines(state.Get(ContentKeys.Seen));
                if (step.Auto != null)
                    foreach (var p in step.Auto.Points)
                        if (!seen.Contains(p)) set.Add(p);
                var now = ContentKeys.PointsNow(step, state);
                if (now != null)
                    foreach (var p in now)
                        if (!seen.Contains(p)) set.Add(p);
            }
            foreach (var e in doc.AllEntities)
                if (e.Has(GuideSpec.Component) && state.Get(ContentKeys.Pointing(e.Id)) is { Length: > 0 } t) set.Add(t);
            return set;
        }

        // ----------------------------------------------------------------------------------- pas autonomes
        ContentStep SyncAuto()
        {
            var step = m_Doc.Scenario.FindStep(m_State.Get(ContentKeys.Step));
            var id = step?.Id;
            if (m_AutoStep != id)   // reprise d'hôte, état posé d'ailleurs : on suit ce pas depuis maintenant
            {
                m_AutoStep = id;
                m_AutoWaitDone = step?.Auto?.After == null;
            }
            return step;
        }

        /// <summary>
        /// À appeler à chaque image sur le casque qui a la main : un pas <c>auto</c> prêt (guides muets, pas de média en
        /// lecture, déclencheur « after » vu, pas de présentateur ou <c>when: always</c>) programme le suivant
        /// (<see cref="ContentKeys.AutoNext"/>, horloge partagée) puis y passe. Vrai si le pas a changé.
        /// </summary>
        public bool Tick()
        {
            var step = SyncAuto();
            TickRemind(step);
            var auto = step?.Auto;
            var ready = auto != null
                        && (auto.Always || m_State.Get(ContentKeys.Lead) != "1")
                        && m_AutoWaitDone
                        && ContentConditions.Holds(auto.If, m_State, m_Role())
                        && auto.Points.All(SeenPoints.Contains)
                        && string.IsNullOrEmpty(m_State.Get(ContentKeys.Speaker))
                        && m_State.Get(ContentKeys.Playing) != "1";
            var due = ContentNumbers.Long(m_State.Get(ContentKeys.AutoNext));
            if (!ready)
            {
                if (due > 0) m_State.Set(ContentKeys.AutoNext, null);
                return false;
            }
            var now = m_State.NowMs;
            if (due <= 0)
            {
                m_State.Set(ContentKeys.AutoNext, (now + (long)(auto.Delay * 1000f)).ToString(CultureInfo.InvariantCulture));
                return false;
            }
            if (now < due) return false;
            m_State.Set(ContentKeys.AutoNext, null);
            Move(+1);
            return true;
        }

        /// <summary>
        /// Relance du pas (<c>remind</c>) : après <c>after</c> secondes de silence (aucun guide, aucun média) sans geste,
        /// ses actions sont jouées si sa condition tient, puis le compte repart. Ne change jamais de pas.
        /// </summary>
        void TickRemind(ContentStep step)
        {
            var remind = step?.Remind;
            var due = ContentNumbers.Long(m_State.Get(ContentKeys.RemindNext));
            var silent = remind != null
                         && string.IsNullOrEmpty(m_State.Get(ContentKeys.Speaker))
                         && m_State.Get(ContentKeys.Playing) != "1"
                         && ContentConditions.Holds(remind.If, m_State, m_Role());
            if (!silent)
            {
                if (due > 0) m_State.Set(ContentKeys.RemindNext, null);
                return;
            }
            var now = m_State.NowMs;
            if (due <= 0)
            {
                m_State.Set(ContentKeys.RemindNext, (now + (long)(remind.After * 1000f)).ToString(CultureInfo.InvariantCulture));
                return;
            }
            if (now < due) return;
            m_State.Set(ContentKeys.RemindNext, null);
            if (!Enter($"relance {step.Id}")) return;
            try { Run(remind.Do, Vars(step.Entity)); }
            finally { m_Depth--; }
        }

        // ---------------------------------------------------------------------------------------------- outils
        bool Known(string entity, string action)
        {
            if (m_Doc.Find(entity) != null) return true;
            Problem?.Invoke($"{action} : entité inconnue « {entity} ».");
            return false;
        }

        bool SetIfEntity(string key, string entity, string action, string value = null)
        {
            if (!Known(entity, action)) return false;
            m_State.Set(key, value ?? entity);
            return true;
        }

        bool Enter(string what)
        {
            if (m_Depth >= MaxDepth)
            {
                Problem?.Invoke($"Scénario : boucle coupée ({what}).");
                return false;
            }
            m_Depth++;
            return true;
        }

        Dictionary<string, string> Vars(string entity = null) => new Dictionary<string, string>
        {
            [ContentVocabulary.VarEntity] = entity,
            [ContentVocabulary.VarStep] = m_State.Get(ContentKeys.Step),
            [ContentVocabulary.VarFocus] = m_State.Get(ContentKeys.Focus),
            [ContentVocabulary.VarPanel] = m_State.Get(ContentKeys.Panel),
        };

        static string Resolve(string value, IReadOnlyDictionary<string, string> vars) =>
            value != null && value.StartsWith("$") ? (vars.TryGetValue(value, out var v) ? v : null) : value;

        static bool Matches(IReadOnlyDictionary<string, string> filters, Dictionary<string, string> args)
        {
            foreach (var kv in filters)
            {
                if (kv.Value == "*") continue;
                args.TryGetValue(kv.Key, out var actual);
                if (actual != kv.Value) return false;
            }
            return true;
        }
    }
}
