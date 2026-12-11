using System;
using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Json;

namespace Evaveo.MRKit.Content.Import
{
    /// <summary>
    /// Convertit <c>content.generated.json</c> du storyboard (générateur <c>storyboard-plateau3d</c>) en contenu Kit
    /// (schéma 1, <see cref="ContentLoader"/>). Le storyboard ajoute des champs de production (uid, prefab, place, voix,
    /// durée, transition, médias d'étape) que le Kit refuserait : ils restent dans <c>Storyboard/</c>, le contenu ne
    /// garde que le vocabulaire du Kit. Ce qui est écarté est noté, jamais inventé. Logique pure.
    /// </summary>
    public static class StoryboardContent
    {
        public static Dictionary<string, object> Convert(string json, string textsTable, List<string> notes)
        {
            if (!(MiniJson.Parse(json) is Dictionary<string, object> src)) throw new FormatException("content.generated.json n'est pas un objet.");
            var dropped = new SortedSet<string>(StringComparer.Ordinal);
            var o = new Dictionary<string, object> { ["schemaVersion"] = 1.0 };
            // Sans maquette nommée par le storyboard : celle que le Studio crée pour l'XP (PF_<id>_Board).
            o["board"] = MiniJson.Str(src, "board") is string board && board.Length > 0 ? board : $"PF_{textsTable}_Board";
            o["texts"] = textsTable;
            // États globaux (valeurs de départ) : setState global=… les fait changer.
            if (MiniJson.Obj(src, "globals") is Dictionary<string, object> globals && globals.Count > 0)
                o["globals"] = ContentMerge.Clone(globals);

            // Entités : id, ancrage, tags ; les états viennent des setState qui les visent.
            var entities = new List<object>();
            var byId = new Dictionary<string, Dictionary<string, object>>();
            foreach (var item in MiniJson.Arr(src, "entities") ?? new List<object>())
            {
                if (!(item is Dictionary<string, object> e) || !(MiniJson.Str(e, "id") is string id)) continue;
                var k = new Dictionary<string, object> { ["id"] = id };
                if (MiniJson.Str(e, "anchor") is string anchor) k["anchor"] = anchor;
                if (MiniJson.Arr(e, "tags") is List<object> tags && tags.Count > 0) k["tags"] = ContentMerge.Clone(tags);
                foreach (var key in e.Keys)
                    if (key != "id" && key != "anchor" && key != "tags" && key != "children")
                    {
                        if (ContentVocabulary.Components.Contains(key)) k[key] = ContentMerge.Clone(e[key]);
                        else dropped.Add("entities." + key);
                    }
                if (!byId.ContainsKey(id)) { byId[id] = k; entities.Add(k); }
            }

            var scenario = MiniJson.Obj(src, "scenario") ?? new Dictionary<string, object>();
            var start = Actions(MiniJson.Arr(scenario, "start"), "scenario.start", byId, notes);
            var steps = new List<object>();
            foreach (var item in MiniJson.Arr(scenario, "steps") ?? new List<object>())
            {
                if (!(item is Dictionary<string, object> s) || !(MiniJson.Str(s, "id") is string id)) continue;
                var k = new Dictionary<string, object> { ["id"] = id };
                if (MiniJson.Str(s, "entity") is string entity) k["entity"] = entity;
                k["enter"] = Actions(MiniJson.Arr(s, "enter"), $"pas {id}.enter", byId, notes);
                k["exit"] = Actions(MiniJson.Arr(s, "exit"), $"pas {id}.exit", byId, notes);
                foreach (var key in s.Keys)
                    if (key != "id" && key != "entity" && key != "enter" && key != "exit") dropped.Add("steps." + key);
                steps.Add(k);
            }

            var rules = new List<object>();
            var rulesIn = MiniJson.Arr(scenario, "rules") ?? new List<object>();
            for (var i = 0; i < rulesIn.Count; i++)
            {
                if (!(rulesIn[i] is Dictionary<string, object> r)) continue;
                var on = MiniJson.Str(r, "on");
                var where = $"règle {i + 1}" + (on != null ? $" ({on})" : "");
                if (on == null || !ContentVocabulary.Triggers.Contains(on))
                {
                    notes.Add($"ATTENTION {where} écartée : déclencheur « {on} » inconnu du Kit ({string.Join(", ", ContentVocabulary.Triggers)}).");
                    continue;
                }
                var k = new Dictionary<string, object> { ["on"] = on };
                if (MiniJson.Str(r, "entity") is string entity) k["entity"] = entity;
                var cond = new Dictionary<string, object>();
                foreach (var kv in MiniJson.Obj(r, "if") ?? new Dictionary<string, object>())
                {
                    if (ContentConditions.IsKnown(kv.Key)) cond[kv.Key] = kv.Value;
                    else
                    {
                        // Pas une clé d'état : un argument du déclencheur, donc un filtre de la règle.
                        k[kv.Key] = kv.Value;
                        notes.Add($"{where} : condition « {kv.Key}={Json.Text(kv.Value)} » lue comme filtre sur l'argument « {kv.Key} » du déclencheur.");
                    }
                }
                if (cond.Count > 0) k["if"] = cond;
                // Filtres sur les arguments du déclencheur posés à plat (id d'un bouton, step, kind…).
                foreach (var kv in r)
                    if (kv.Key != "on" && kv.Key != "entity" && kv.Key != "if" && kv.Key != "do" && kv.Key != "uid" && kv.Value != null
                        && !(kv.Value is Dictionary<string, object>) && !(kv.Value is List<object>))
                        k[kv.Key] = kv.Value;
                k["do"] = Actions(MiniJson.Arr(r, "do"), where, byId, notes);
                rules.Add(k);
            }

            // Barres de contrôle (présentateur, étape) : vocabulaire du Kit, reprises telles quelles.
            foreach (var key in new[] { "controlPanel", "controlPanels" })
                if (src.TryGetValue(key, out var cp) && cp != null) o[key] = ContentMerge.Clone(cp);
            o["entities"] = entities;
            o["scenario"] = new Dictionary<string, object> { ["start"] = start, ["steps"] = steps, ["rules"] = rules };
            if (dropped.Count > 0)
                notes.Add($"Données de production gardées dans Storyboard/ (hors contenu Kit) : {string.Join(", ", dropped)}.");
            return o;
        }

        static List<object> Actions(List<object> list, string where, Dictionary<string, Dictionary<string, object>> entities, List<string> notes)
        {
            var r = new List<object>();
            foreach (var item in list ?? new List<object>())
            {
                if (!(item is Dictionary<string, object> a)) continue;
                var name = MiniJson.Str(a, "do");
                if (name == null || !ContentVocabulary.Actions.Contains(name) || name == ContentVocabulary.Script)
                {
                    notes.Add($"ATTENTION {where} : action « {name} » inconnue du Kit, écartée.");
                    continue;
                }
                var k = (Dictionary<string, object>)ContentMerge.Clone(a);
                r.Add(k);
                // setState entity=x value=v : la valeur entre dans les états de x.
                if (name == ContentVocabulary.SetState && MiniJson.Str(a, "entity") is string id && entities.TryGetValue(id, out var e)
                    && a.TryGetValue("value", out var v) && v != null)
                {
                    if (!(MiniJson.Obj(e, "states") is Dictionary<string, object> states))
                        e["states"] = states = new Dictionary<string, object> { ["values"] = new List<object>() };
                    var values = MiniJson.Arr(states, "values");
                    var text = Json.Text(v);
                    if (values != null && !values.Any(x => Json.Text(x) == text)) values.Add(text);
                }
            }
            return r;
        }
    }
}
