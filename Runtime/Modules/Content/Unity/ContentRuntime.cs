using System;
using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Le contenu en cours, pour les systèmes du Kit (points, fiches, médias, zoom, états) : enregistré dans le contexte
    /// des modules par <see cref="DataXpContent"/>. Les systèmes **lisent** <see cref="State"/> et suivent
    /// <see cref="Changed"/> pour afficher ; ils **signalent** les gestes par <see cref="Select"/>, <see cref="Button"/>,
    /// <see cref="MediaEnded"/>, ignorés quand ce casque n'a pas la main.
    /// </summary>
    public sealed class ContentRuntime
    {
        readonly ScenarioRunner m_Runner;
        readonly Func<bool> m_CanAct;
        readonly Dictionary<string, Transform> m_Anchors;

        internal ContentRuntime(ContentDocument doc, ContentStateRouter state, ScenarioRunner runner, Func<bool> canAct,
            Dictionary<string, Transform> anchors)
        {
            Document = doc;
            State = state;
            m_Runner = runner;
            m_CanAct = canAct;
            m_Anchors = anchors;
            state.Changed += (k, v) =>
            {
                Changed?.Invoke(k, v);
                if (CanAct) m_Runner.ExternalChange(k, v);   // curseur, autre module, demande d'un participant
            };
        }

        /// <summary>
        /// Participant **sans présentateur** : où envoyer ses gestes (ligne <see cref="ContentGestures"/> vers l'hôte).
        /// Null = gestes ignorés quand ce casque n'a pas la main (session menée par un présentateur).
        /// </summary>
        internal Func<string, bool> Forward;

        public ContentDocument Document { get; }
        /// <summary>Ce que montre ce casque (vue partagée, ou vue locale en mode Libre).</summary>
        public ContentStateRouter State { get; }
        /// <summary>Ce casque peut agir (présentateur, ou mode Libre).</summary>
        public bool CanAct => m_CanAct();
        /// <summary>Une clé d'état a changé pour ce casque.</summary>
        public event Action<string, string> Changed;

        HashSet<Transform> m_AnchorSet;

        /// <summary>Ce transform est l'ancrage d'une entité.</summary>
        public bool IsAnchor(Transform t)
        {
            m_AnchorSet ??= new HashSet<Transform>(m_Anchors.Values);
            return t != null && m_AnchorSet.Contains(t);
        }

        /// <summary>Un ancrage d'entité se trouve entre <paramref name="t"/> (compris) et <paramref name="stop"/> (exclu).</summary>
        public bool IsAnchorBetween(Transform t, Transform stop)
        {
            for (var c = t; c != null && c != stop; c = c.parent)
                if (IsAnchor(c)) return true;
            return false;
        }

        /// <summary>Ancrage de l'entité dans la maquette ; null s'il manque (signalé au départ).</summary>
        public Transform Anchor(string entity) => entity != null && m_Anchors.TryGetValue(entity, out var t) ? t : null;

        public void Select(string entity)
        {
            if (CanAct) m_Runner.Select(entity);
            else Forward?.Invoke(ContentGestures.Select(entity));
        }

        /// <summary>Toucher cette entité ferait quelque chose maintenant (<see cref="ScenarioRunner.Answers"/>).</summary>
        public bool Answers(string entity) => m_Runner.Answers(entity);

        public void Button(string id, string entity = null)
        {
            if (CanAct) m_Runner.Button(id, entity);
            else Forward?.Invoke(ContentGestures.Button(id, entity));
        }

        /// <summary>Réponse au quiz de ce casque : déclencheur <c>quizAnswered</c> (si ce casque a la main).</summary>
        public void QuizAnswered(string entity, bool right, int answer = -1)
        {
            if (CanAct) FireQuiz(entity, right, answer);
            else Forward?.Invoke(ContentGestures.Quiz(entity, right, answer));
        }

        /// <summary><c>quizAnswered</c> : arguments entity, right (« true » / « false ») et answer (index choisi, vide si inconnu).</summary>
        void FireQuiz(string entity, bool right, int answer) =>
            m_Runner.Fire(ContentVocabulary.QuizAnswered, ("entity", entity), ("right", right ? "true" : "false"),
                ("answer", answer >= 0 ? answer.ToString(System.Globalization.CultureInfo.InvariantCulture) : null));

        /// <summary>
        /// Le visiteur a lu, il passe la fin de la réplique en cours : comme si la voix se terminait maintenant (file
        /// suivante, <c>lineEnd</c>, pas autonome). Ne saute jamais une activité.
        /// </summary>
        public void SkipLine()
        {
            var guide = State.Get(ContentKeys.Speaker);
            var line = State.Get(ContentKeys.Line);
            if (string.IsNullOrEmpty(guide) || string.IsNullOrEmpty(line)) return;
            if (CanAct) m_Runner.LineEnded(guide, line);
            else Forward?.Invoke(ContentGestures.Skip(guide, line));
        }

        /// <summary>Hôte : joue le geste d'un participant (ligne <see cref="ContentGestures"/>). Vrai si la ligne en était un.</summary>
        public bool ApplyGesture(string line)
        {
            if (!ContentGestures.TryDecode(line, out var kind, out var a, out var b)) return false;
            if (!CanAct) return true;
            switch (kind)
            {
                case ContentGestures.KindSelect:
                    if (Document.Find(a) != null) m_Runner.Select(a);
                    break;
                case ContentGestures.KindButton:
                    if (!string.IsNullOrEmpty(a)) m_Runner.Button(a, b);
                    break;
                case ContentGestures.KindSkip:
                    m_Runner.LineEnded(a, b);   // sans effet si ce n'est plus la réplique en cours
                    break;
                case ContentGestures.KindQuiz:
                    if (Document.Find(a) != null)
                    {
                        var parts = (b ?? "").Split(':');
                        var index = parts.Length > 1 && int.TryParse(parts[1], out var n) ? n : -1;
                        FireQuiz(a, parts[0] == "true", index);
                    }
                    break;
            }
            return true;
        }

        /// <summary>Une entité du contenu porte cet id (pour relayer un toucher venu d'un autre module).</summary>
        public bool Has(string entity) => entity != null && Document.Find(entity) != null;

        /// <summary>À chaque image : pas autonomes (<see cref="ScenarioRunner.Tick"/>), si ce casque a la main.</summary>
        public void Tick()
        {
            if (CanAct) m_Runner.Tick();
        }

        public void MediaEnded(string entity, string kind)
        {
            if (CanAct) m_Runner.MediaEnded(entity, kind);
        }

        /// <summary>Une réplique de guide est finie sur ce casque : file suivante et <c>lineEnd</c> (si ce casque a la main).</summary>
        public void LineEnded(string entity, string line)
        {
            if (CanAct) m_Runner.LineEnded(entity, line);
        }

        /// <summary>
        /// Ancrages des entités sous <paramref name="board"/> : « . » (la maquette), un chemin (« a/b ») ou un nom cherché d'abord sous
        /// l'ancrage du parent, puis dans toute la maquette. Les absents vont dans <paramref name="missing"/>.
        /// </summary>
        public static Dictionary<string, Transform> ResolveAnchors(ContentDocument doc, Transform board, List<string> missing)
        {
            var map = new Dictionary<string, Transform>();
            if (board == null) return map;
            foreach (var e in doc.AllEntities)
            {
                Transform scope = null;
                if (e.Parent != null) map.TryGetValue(e.Parent.Id, out scope);
                var t = (scope != null && e.Anchor != "." ? Find(scope, e.Anchor) : null) ?? Find(board, e.Anchor);
                if (t != null) map[e.Id] = t;
                else missing?.Add($"{e.Id} → {e.Anchor}");
            }
            return map;
        }

        static Transform Find(Transform root, string anchor)
        {
            if (string.IsNullOrEmpty(anchor)) return null;
            if (anchor == ".") return root;   // la maquette elle-même
            if (anchor.Contains("/")) return root.Find(anchor);
            if (root.name == anchor) return root;
            foreach (Transform child in root)
            {
                var found = Find(child, anchor);
                if (found != null) return found;
            }
            return null;
        }
    }
}
