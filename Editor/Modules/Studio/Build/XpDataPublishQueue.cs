using System;
using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Core.Modules;
using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Publication d'une XP sur tous ses supports (multi-support étape 3, 2026-12-09). Chaque support se publie avec sa
    /// cible Unity active ; changer de cible recharge le domaine et coupe l'appel en cours. L'état vit donc en
    /// <see cref="SessionState"/> (survit au rechargement, pas à la fermeture de l'Editor) et la suite reprend au
    /// chargement. Ordre : la cible active d'abord (pas de bascule inutile), puis les autres, puis retour à la cible
    /// de départ. Un seul numéro de données pour tous les supports.
    /// </summary>
    [InitializeOnLoad]
    public static class XpDataPublishQueue
    {
        const string Key = "Evaveo.MRKit.PublishQueue";
        const string LastKey = "Evaveo.MRKit.PublishQueue.Last";

        [Serializable]
        sealed class State
        {
            public string xpId;
            public int version;
            public int origin;                       // BuildTarget de départ
            public List<int> remaining = new();      // XpPlatform à publier, dans l'ordre
            public List<string> results = new();
            public int switches;                     // garde-fou : jamais de boucle de bascules
        }

        static XpDataPublishQueue()
        {
            if (Read() != null) EditorApplication.delayCall += Step;
        }

        public static bool Active => Read() != null;

        /// <summary>Lance la publication sur tous les supports visés ; renvoie l'état de départ.</summary>
        public static string Begin(string id)
        {
            if (Active) return "ERREUR une publication multi-support est déjà en cours : " + Status();
            var def = XpCatalog.FindDefinition(id);
            if (def == null) return $"ERREUR aucune XP \"{id}\".";
            if (def.Studio() == null) return $"ERREUR fiche {def.Id} sans module Studio.";
            var targets = XpModules.TargetPlatforms(def);
            var order = Order(targets, XpDataPublisher.PlatformOf(EditorUserBuildSettings.activeBuildTarget));
            // Tout est vérifié avant la première bascule : un support injouable n'en coûte aucune.
            var problems = order.Select(p => XpDataPublisher.SupportProblem(def, p)).Where(p => p != null).ToList();
            if (problems.Count > 0) return $"ERREUR {def.Id} non publiée : " + string.Join(" ; ", problems);
            var state = new State
            {
                xpId = def.Id,
                version = def.Studio().DataVersion + 1,
                origin = (int)EditorUserBuildSettings.activeBuildTarget,
                remaining = order.Select(p => (int)p).ToList(),
            };
            Write(state);
            SessionState.EraseString(LastKey);
            EditorApplication.delayCall += Step;
            return $"OK publication de {def.Id} (d{state.version}) lancée : " +
                   string.Join(", ", order.Select(PlatformSupport.Label)) + " — suivi : XpDataPublishQueue.Status()";
        }

        /// <summary>Supports à publier : celui de la cible active en premier, puis casque, PC, web.</summary>
        public static List<XpPlatform> Order(XpPlatform targets, XpPlatform active)
        {
            var order = PlatformSupport.Each.Where(p => (targets & p) != 0).ToList();
            if (order.Remove(active)) order.Insert(0, active);
            return order;
        }

        /// <summary>« en cours : … » ou le message final de la dernière publication ; vide si rien.</summary>
        public static string Status()
        {
            var s = Read();
            if (s != null)
                return $"en cours : {s.xpId} d{s.version}, reste " +
                       string.Join(", ", s.remaining.Select(p => PlatformSupport.Label((XpPlatform)p))) +
                       (s.results.Count > 0 ? "\n" + string.Join("\n", s.results) : "");
            return SessionState.GetString(LastKey, "");
        }

        /// <summary>Arrête après l'étape en cours ; ce qui est publié le reste. La cible n'est pas remise.</summary>
        public static string Cancel()
        {
            var s = Read();
            if (s == null) return "OK rien à arrêter.";
            Finish(s, "ERREUR publication arrêtée");
            return "OK arrêtée : " + SessionState.GetString(LastKey, "");
        }

        static void Step()
        {
            var s = Read();
            if (s == null || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                if (s != null) EditorApplication.delayCall += Step;
                return;
            }
            var active = EditorUserBuildSettings.activeBuildTarget;
            if (s.remaining.Count == 0)
            {
                if ((int)active != s.origin && Switch(s, (BuildTarget)s.origin)) return;
                var failed = s.results.Count(r => !r.StartsWith("OK"));
                Finish(s, failed == 0 ? $"OK {s.xpId} publiée sur {s.results.Count} support(s) (d{s.version})"
                    : $"ERREUR {s.xpId} : {failed}/{s.results.Count} support(s) ratés");
                return;
            }
            var next = (XpPlatform)s.remaining[0];
            var target = XpDataPublisher.TargetOf(next);
            if (active != target)
            {
                if (!Switch(s, target))
                {
                    s.results.Add($"ERREUR {PlatformSupport.Label(next)} : bascule vers {target} impossible (module de plateforme installé ?)");
                    s.remaining.RemoveAt(0);
                    Write(s);
                    EditorApplication.delayCall += Step;
                }
                return;
            }
            string result;
            try { result = XpDataPublisher.Publish(s.xpId, s.version); }
            catch (Exception e) { result = "ERREUR " + e.Message; }
            s = Read() ?? s;   // la publication sauve des assets : relire l'état
            s.results.Add($"{(result.StartsWith("OK") ? "OK" : "ERREUR")} {PlatformSupport.Label(next)} : {result}");
            s.remaining.RemoveAt(0);
            Write(s);
            Debug.Log("[MRKit] publication " + s.results[^1]);
            EditorApplication.delayCall += Step;
        }

        // true = bascule lancée (la suite reprend après le rechargement, ou tout de suite s'il n'y en a pas).
        static bool Switch(State s, BuildTarget target)
        {
            if (++s.switches > 2 * PlatformSupport.Each.Length + 1)
            {
                Finish(s, "ERREUR trop de bascules de cible : publication arrêtée");
                return true;
            }
            Write(s);
            var group = BuildPipeline.GetBuildTargetGroup(target);
            if (!BuildPipeline.IsBuildTargetSupported(group, target)) return false;
            var ok = EditorUserBuildSettings.SwitchActiveBuildTarget(group, target);
            if (ok) EditorApplication.delayCall += Step;   // sans rechargement de domaine, la reprise est ici
            return ok;
        }

        static void Finish(State s, string headline)
        {
            SessionState.EraseString(Key);
            var text = headline + (s.results.Count > 0 ? "\n" + string.Join("\n", s.results) : "");
            SessionState.SetString(LastKey, text);
            Debug.Log("[MRKit] " + text);
        }

        static State Read()
        {
            var json = SessionState.GetString(Key, "");
            return string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<State>(json);
        }

        static void Write(State s) => SessionState.SetString(Key, JsonUtility.ToJson(s));
    }
}
