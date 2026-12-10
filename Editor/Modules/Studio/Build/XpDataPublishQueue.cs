using System;
using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Core.Modules;
using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// File des travaux qui demandent une cible Unity précise : publier une XP en données pour un support, rebuilder un
    /// Hub pour un support (multi-support, 2026-12-09). Changer de cible recharge le domaine et coupe l'appel en cours :
    /// l'état vit donc en <see cref="SessionState"/> (survit au rechargement, pas à la fermeture de l'Editor) et la suite
    /// reprend au chargement. Les travaux sont regroupés par cible, la cible active d'abord (pas de bascule inutile),
    /// puis casque, PC, web, puis retour à la cible de départ. Une XP publiée sur plusieurs supports dans la même file
    /// garde un seul numéro de données.
    /// </summary>
    [InitializeOnLoad]
    public static class XpDataPublishQueue
    {
        const string Key = "Evaveo.MRKit.PublishQueue";
        const string LastKey = "Evaveo.MRKit.PublishQueue.Last";

        /// <summary>Nature d'un travail de la file.</summary>
        public enum JobKind { Publish, Build }

        [Serializable]
        sealed class Job
        {
            public JobKind kind;
            public string xpId;
            public int platform;   // XpPlatform
            public int version;    // numéro de données imposé (publication)
            public int headset = -1;   // XrHeadset d'un build casque ; -1 = celui de la fiche
        }

        [Serializable]
        sealed class State
        {
            public string title;
            public int origin;                       // BuildTarget de départ
            public List<Job> remaining = new();      // dans l'ordre
            public List<string> results = new();
            public int switches;                     // garde-fou : jamais de boucle de bascules
        }

        static XpDataPublishQueue()
        {
            if (Read() != null) EditorApplication.delayCall += Step;
        }

        public static bool Active => Read() != null;

        /// <summary>Lance la publication de <paramref name="id"/> sur tous ses supports visés ; renvoie l'état de départ.</summary>
        public static string Begin(string id)
        {
            var def = XpCatalog.FindDefinition(id);
            if (def == null) return $"ERREUR aucune XP \"{id}\".";
            if (def.Studio() == null) return $"ERREUR fiche {def.Id} sans module Studio.";
            var targets = XpModules.TargetPlatforms(def);
            return BeginJobs($"publication de {def.Id}",
                PlatformSupport.Each.Where(p => (targets & p) != 0).Select(p => (JobKind.Publish, def.Id, p)));
        }

        /// <summary>
        /// Lance une suite de travaux (publications, rebuilds de Hub) ; ils sont regroupés par cible. Tout est vérifié
        /// avant la première bascule : un support injouable n'en coûte aucune.
        /// </summary>
        public static string BeginJobs(string title, IEnumerable<(JobKind kind, string id, XpPlatform platform)> jobs) =>
            BeginJobs(title, jobs.Select(j => (j.kind, j.id, j.platform, (XrHeadset?)null)));

        /// <summary>Comme ci-dessus ; un build casque peut viser un casque précis (Quest, PICO : un APK chacun).</summary>
        public static string BeginJobs(string title, IEnumerable<(JobKind kind, string id, XpPlatform platform, XrHeadset? headset)> jobs)
        {
            if (Active) return "ERREUR une file de builds / publications est déjà en cours : " + Status();
            var list = jobs.Distinct().ToList();
            if (list.Count == 0) return "OK rien à faire.";
            var problems = new List<string>();
            var versions = new Dictionary<string, int>();
            foreach (var (kind, id, platform, headset) in list)
            {
                var def = XpCatalog.FindDefinition(id);
                if (def == null) { problems.Add($"aucune XP \"{id}\""); continue; }
                if (def.Studio() == null) { problems.Add($"fiche {id} sans module Studio"); continue; }
                if (XpDataPublisher.SupportProblem(def, platform) is { } p) problems.Add(p);
                if (headset is { } h && XpBuild.HeadsetProblem(def, h) is { } hp) problems.Add($"{id} {h} : {hp}");
                if (kind == JobKind.Publish && !versions.ContainsKey(id)) versions[id] = def.Studio().DataVersion + 1;
            }
            if (problems.Count > 0) return "ERREUR rien lancé : " + string.Join(" ; ", problems);
            // Casque et téléphone lisent les mêmes données Android : une seule publication pour les deux.
            list.RemoveAll(j => j.kind == JobKind.Publish && j.platform == XpPlatform.Phone &&
                                list.Any(o => o.kind == JobKind.Publish && o.platform == XpPlatform.Headset && o.id == j.id));

            var order = Order(XpPlatform.All, XpDataPublisher.PlatformOf(EditorUserBuildSettings.activeBuildTarget));
            var state = new State
            {
                title = title,
                origin = (int)EditorUserBuildSettings.activeBuildTarget,
                remaining = list
                    .OrderBy(j => order.IndexOf(j.platform))
                    .ThenBy(j => j.kind)   // les données d'abord : un Hub rebuildé ensuite les connaît
                    .Select(j => new Job
                    {
                        kind = j.kind, xpId = j.id, platform = (int)j.platform,
                        version = versions.TryGetValue(j.id, out var v) ? v : 0,
                        headset = j.headset is { } h ? (int)h : -1,
                    }).ToList(),
            };
            Write(state);
            SessionState.EraseString(LastKey);
            EditorApplication.delayCall += Step;
            return $"OK {title} lancée ({state.remaining.Count} travaux) : " +
                   string.Join(", ", state.remaining.Select(Describe)) + " — suivi : XpDataPublishQueue.Status()";
        }

        /// <summary>Supports à traiter : celui de la cible active en premier, puis casque, PC, web.</summary>
        public static List<XpPlatform> Order(XpPlatform targets, XpPlatform active)
        {
            var order = PlatformSupport.Each.Where(p => (targets & p) != 0).ToList();
            if (order.Remove(active)) order.Insert(0, active);
            return order;
        }

        /// <summary>« en cours : … » ou le message final de la dernière file ; vide si rien.</summary>
        public static string Status()
        {
            var s = Read();
            if (s != null)
                return $"en cours : {s.title}, reste " + string.Join(", ", s.remaining.Select(Describe)) +
                       (s.results.Count > 0 ? "\n" + string.Join("\n", s.results) : "");
            return SessionState.GetString(LastKey, "");
        }

        /// <summary>Arrête après le travail en cours ; ce qui est fait le reste. La cible n'est pas remise.</summary>
        public static string Cancel()
        {
            var s = Read();
            if (s == null) return "OK rien à arrêter.";
            Finish(s, "ERREUR file arrêtée");
            return "OK arrêtée : " + SessionState.GetString(LastKey, "");
        }

        static string Describe(Job j) =>
            $"{(j.kind == JobKind.Build ? "build " : "")}{j.xpId} {PlatformSupport.Label((XpPlatform)j.platform)}{(j.headset >= 0 ? " " + (XrHeadset)j.headset : "")}";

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
                Finish(s, failed == 0 ? $"OK {s.title} : {s.results.Count} travaux réussis"
                    : $"ERREUR {s.title} : {failed}/{s.results.Count} travaux ratés");
                return;
            }
            var next = s.remaining[0];
            var platform = (XpPlatform)next.platform;
            var target = XpDataPublisher.TargetOf(platform);
            if (active != target)
            {
                if (!Switch(s, target))
                {
                    s.results.Add($"ERREUR {Describe(next)} : bascule vers {target} impossible (module de plateforme installé ?)");
                    s.remaining.RemoveAt(0);
                    Write(s);
                    EditorApplication.delayCall += Step;
                }
                return;
            }
            string result;
            try { result = Run(next, platform); }
            catch (Exception e) { result = "ERREUR " + e.Message; }
            s = Read() ?? s;   // un build ou une publication sauve des assets : relire l'état
            s.results.Add($"{(result.StartsWith("OK") ? "OK" : "ERREUR")} {Describe(next)} : {result}");
            s.remaining.RemoveAt(0);
            Write(s);
            Debug.Log("[MRKit] file : " + s.results[^1]);
            EditorApplication.delayCall += Step;
        }

        static string Run(Job job, XpPlatform platform)
        {
            if (job.kind == JobKind.Publish)
                return XpDataPublisher.Publish(job.xpId, job.version > 0 ? job.version : null);
            return platform switch
            {
                XpPlatform.Headset => job.headset >= 0 ? XpBuild.BuildFor(job.xpId, (XrHeadset)job.headset) : XpBuild.BuildDefault(job.xpId),
                XpPlatform.Desktop => XpBuild.BuildDesktop(job.xpId),
                XpPlatform.Web => XpBuild.BuildWebGL(job.xpId),
                XpPlatform.Phone => XpBuild.BuildPhone(job.xpId),
                _ => $"ERREUR support {platform} inconnu",
            };
        }

        // true = bascule lancée (la suite reprend après le rechargement, ou tout de suite s'il n'y en a pas).
        static bool Switch(State s, BuildTarget target)
        {
            if (++s.switches > 2 * PlatformSupport.Each.Length + 1)
            {
                Finish(s, "ERREUR trop de bascules de cible : file arrêtée");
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
