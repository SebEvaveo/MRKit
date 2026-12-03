using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Evaveo.MRKit.Core;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Evaveo.MRKit.Editor
{
    /// <summary>Mode d'un build lancé sur le serveur.</summary>
    public enum RemoteBuildMode { Mr, Vr, WebGL }

    /// <summary>
    /// Builds sur le serveur de build distant (UnityBuildServer) depuis l'onglet Build : lancer, suivre, télécharger,
    /// installer sur le casque de ce poste. Le serveur builde ce qui est ARCHIVÉ dans Plastic (dernière version de la
    /// branche), pas les modifications locales. Réglages (adresse, token) dans les EditorPrefs : propres à ce poste,
    /// jamais dans Plastic. Réseau par HttpClient sur un fil à part (pas d'UnityWebRequest : le projet peut interdire le
    /// HTTP non chiffré), résultats remis au fil principal par <see cref="Tick"/>.
    /// </summary>
    /// <summary>Lit l'état de version du projet pour le build distant (implémenté hors du Kit : Plastic, git…).</summary>
    public interface IWorkspaceInfo
    {
        RemoteBuild.PlasticInfo Read(string projectRoot);
    }

    public static class RemoteBuild
    {
        /// <summary>Préfixe des EditorPrefs (réglages par poste) ; changé par les tests.</summary>
        internal static string Prefix = "GodMode.RemoteBuild.";
        const string k_VrMethod = "Evaveo.MRKit.Editor.XpBuild.BuildVr";
        // Méthodes envoyées à chaque build : le catalogue du serveur peut porter un ancien nom (GodMode.Kit.Editor…).
        const string k_MrMethod = "Evaveo.MRKit.Editor.XpBuild.BuildDefault";
        const string k_WebGLMethod = "Evaveo.MRKit.Editor.XpBuild.BuildWebGL";

        public static string ServerUrl
        {
            get => EditorPrefs.GetString(Prefix + "Url", "");
            set => EditorPrefs.SetString(Prefix + "Url", (value ?? "").Trim().TrimEnd('/'));
        }
        public static string Token
        {
            get => EditorPrefs.GetString(Prefix + "Token", "");
            set => EditorPrefs.SetString(Prefix + "Token", (value ?? "").Trim());
        }
        /// <summary>Id du projet sur le serveur, et ses cibles APK / WebGL (voir GET /api/catalog).</summary>
        public static string ProjectId
        {
            get => EditorPrefs.GetString(Prefix + "Project", "");
            set => EditorPrefs.SetString(Prefix + "Project", (value ?? "").Trim());
        }
        public static string ApkTarget => EditorPrefs.GetString(Prefix + "ApkTarget", "xp-apk");
        public static string WebGLTarget => EditorPrefs.GetString(Prefix + "WebGLTarget", "xp-webgl");

        /// <summary>L'état d'un build suivi a changé (appelé sur le fil principal).</summary>
        public static event Action Changed;

        // ------------------------------------------------------------------ état Plastic du workspace local

        public sealed class PlasticInfo
        {
            public string Branch;
            public int Changeset;
            public string[] Pending = Array.Empty<string>();
            public string Error;
        }

        /// <summary>Dernier état lu (null tant que la première lecture n'est pas finie).</summary>
        public static PlasticInfo Plastic { get; private set; }
        static double s_PlasticAt = -100;
        static bool s_PlasticReading;

        /// <summary>Relit branche, changeset et fichiers non archivés (cm, ~1 s, hors du fil principal).</summary>
        public static void RefreshPlastic(bool force = false)
        {
            if (s_PlasticReading || (!force && EditorApplication.timeSinceStartup - s_PlasticAt < 10)) return;
            s_PlasticReading = true;
            s_PlasticAt = EditorApplication.timeSinceStartup;
            var root = Directory.GetCurrentDirectory();
            Task.Run(() => ReadPlastic(root)).ContinueWith(t => Post(() =>
            {
                s_PlasticReading = false;
                Plastic = t.IsFaulted ? new PlasticInfo { Error = t.Exception?.GetBaseException().Message } : t.Result;
                Changed?.Invoke();
            }));
        }

        /// <summary>Lecteur de l'espace de travail du projet (branche, changeset, fichiers non archivés), découvert par
        /// TypeCache ; nul = « branche inconnue ».</summary>
        public static IWorkspaceInfo Workspace => s_Workspace ??= FindWorkspace();

        static IWorkspaceInfo s_Workspace;

        static IWorkspaceInfo FindWorkspace()
        {
            foreach (var t in TypeCache.GetTypesDerivedFrom<IWorkspaceInfo>())
                if (!t.IsAbstract && !t.IsInterface && t.GetConstructor(Type.EmptyTypes) != null)
                    return (IWorkspaceInfo)Activator.CreateInstance(t);
            return null;
        }

        static PlasticInfo ReadPlastic(string root) =>
            Workspace?.Read(root) ?? new PlasticInfo { Error = "branche inconnue (aucun lecteur d'espace de travail) : saisir à la main" };

        // ------------------------------------------------------------------ builds suivis

        [Serializable] public sealed class Artifact { public string name; public long size; public string url; }

        /// <summary>Version buildée par le serveur (<c>"version": {"version": "0.1.7", "code": 8}</c>).</summary>
        [Serializable] public sealed class BuiltVersion { public string version; public int code; }

        /// <summary>Réponse de GET /api/builds/&lt;id&gt; (champs utiles ; les autres sont ignorés).</summary>
        [Serializable]
        public sealed class State
        {
            public string id, status, step, phase, result, playUrl, logUrl, waitReason, startedAt, branch, error;
            public bool done, success;
            public Artifact[] artifacts;
            public BuiltVersion version;
            [NonSerialized] public double expectedSeconds;
        }

        public sealed class Tracked
        {
            public string XpId;
            public RemoteBuildMode Mode;
            public State State;
            public string Package;          // identifiant de l'APK (lancement après installation)
            public double NextPoll;
            public bool Polling, VersionDone;
            public float Download = -1;     // progression du téléchargement (0..1), -1 = aucun
            public string LocalFile;        // APK téléchargé
            public string Note;             // dernier problème de communication
        }

        static readonly Dictionary<string, Tracked> s_Tracked = new();
        static readonly ConcurrentQueue<Action> s_Main = new();
        static readonly HttpClient s_Http = new() { Timeout = Timeout.InfiniteTimeSpan };

        [InitializeOnLoadMethod]
        static void Init() => EditorApplication.update += Tick;

        static void Post(Action a) => s_Main.Enqueue(a);

        static void Tick()
        {
            while (s_Main.TryDequeue(out var a))
            {
                try { a(); }
                catch (Exception e) { Debug.LogException(e); }
            }
            var now = EditorApplication.timeSinceStartup;
            foreach (var t in s_Tracked.Values)
                if (!t.Polling && t.State != null && !t.State.done && now >= t.NextPoll)
                    Poll(t);
        }

        /// <summary>Build suivi pour cette XP (reprend celui d'avant une recompilation), ou null.</summary>
        public static Tracked Current(string xpId)
        {
            if (string.IsNullOrEmpty(xpId)) return null;
            if (!s_Tracked.TryGetValue(xpId, out var t))
            {
                var saved = EditorPrefs.GetString(Prefix + "Last." + xpId, "");
                var parts = saved.Split('|');
                if (parts.Length < 2 || string.IsNullOrEmpty(parts[0])) return null;
                t = new Tracked
                {
                    XpId = xpId, Mode = (RemoteBuildMode)int.Parse(parts[1]),
                    Package = parts.Length > 2 ? parts[2] : null,
                    State = new State { id = parts[0], status = "…" },
                };
                s_Tracked[xpId] = t;
            }
            return t;
        }

        public static string ModeLabel(RemoteBuildMode mode) => mode switch
        {
            RemoteBuildMode.Vr => "APK VR", RemoteBuildMode.WebGL => "WebGL", _ => "APK MR",
        };

        public static string StatusLabel(string status) => status switch
        {
            "queued" => "en attente", "running" => "en cours", "success" => "réussi", "failed" => "échec",
            "cancelled" => "annulé", "aborted" => "interrompu", _ => status,
        };

        static string MrPackage(ExperienceDefinition def) =>
            string.IsNullOrWhiteSpace(def.StudioRead().PackageId) ? PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android) : def.StudioRead().PackageId;

        /// <summary>Identifiant de l'APK VR : celui de la MR suffixé « .vr », pour que les deux cohabitent sur le casque.</summary>
        public static string VrPackage(ExperienceDefinition def) => MrPackage(def) + ".vr";

        /// <summary>Envoie un ordre de build au serveur, puis suit le build.</summary>
        public static void Start(ExperienceDefinition xp, RemoteBuildMode mode, string branch, Action<string> say)
        {
            var url = ServerUrl;
            var token = Token;
            var xpId = xp.Id;
            var package = mode == RemoteBuildMode.Vr ? VrPackage(xp) : mode == RemoteBuildMode.Mr ? MrPackage(xp) : null;
            // Casque de ce poste plus récent que la fiche : le build du serveur (qui part de la fiche archivée)
            // serait refusé à l'installation. On monte la fiche ; elle doit être archivée avant que le serveur la voie.
            if (mode != RemoteBuildMode.WebGL && package != null)
            {
                var highest = XpBuild.HighestInstalled(package);
                if (highest.Code >= xp.StudioRead().VersionCode)
                {
                    say(XpBuild.SetServerVersion(xpId, highest.Name, highest.Code)
                        + " Casque de ce poste en v" + highest.Name + " : archive la fiche avant le build, sinon le serveur buildera un numéro plus bas.");
                }
            }
            var body = new StringBuilder("{");
            body.Append("\"project\":").Append(Json(ProjectId));
            body.Append(",\"target\":").Append(Json(mode == RemoteBuildMode.WebGL ? WebGLTarget : ApkTarget));
            if (!string.IsNullOrEmpty(branch)) body.Append(",\"branch\":").Append(Json(branch));
            body.Append(",\"params\":{\"xp\":").Append(Json(xpId)).Append('}');
            body.Append(",\"requestedBy\":").Append(Json("GodMode " + Environment.UserName));
            if (mode == RemoteBuildMode.Mr) body.Append(",\"method\":").Append(Json(k_MrMethod));
            if (mode == RemoteBuildMode.WebGL) body.Append(",\"method\":").Append(Json(k_WebGLMethod));
            if (mode == RemoteBuildMode.Vr)
            {
                var name = string.IsNullOrWhiteSpace(xp.StudioRead().ProductName) ? xp.Id : xp.StudioRead().ProductName;
                body.Append(",\"method\":").Append(Json(k_VrMethod));
                body.Append(",\"packageId\":").Append(Json(package));
                body.Append(",\"productName\":").Append(Json(name + " VR"));
            }
            body.Append('}');
            say($"Envoi du build {ModeLabel(mode)} de {xpId} au serveur…");
            Task.Run(() => Send(url, token, HttpMethod.Post, "/api/build", body.ToString())).ContinueWith(r => Post(() =>
            {
                var res = r.Result;
                if (res.code != 200) { say("ERREUR " + ErrorOf(res)); return; }
                var state = Parse(res.text);
                var t = new Tracked { XpId = xpId, Mode = mode, State = state, Package = package };
                s_Tracked[xpId] = t;
                EditorPrefs.SetString(Prefix + "Last." + xpId, $"{state.id}|{(int)mode}|{package}");
                say($"OK build {ModeLabel(mode)} de {xpId} lancé sur le serveur ({state.id}"
                    + (string.IsNullOrEmpty(state.branch) ? "" : $", branche {state.branch}") + ").");
                Changed?.Invoke();
            }));
        }

        static void Poll(Tracked t)
        {
            t.Polling = true;
            var url = ServerUrl;
            var token = Token;
            var id = t.State.id;
            Task.Run(() => Send(url, token, HttpMethod.Get, "/api/builds/" + id, null)).ContinueWith(r => Post(() =>
            {
                var res = r.Result;
                t.Polling = false;
                t.NextPoll = EditorApplication.timeSinceStartup + 3;
                if (res.code == 200)
                {
                    t.State = Parse(res.text);
                    t.Note = null;
                    if (t.State.done && t.State.success && !t.VersionDone)
                    {
                        t.VersionDone = true;
                        AlignVersion(t.XpId, t.State.version, msg => Debug.Log("[Build serveur] " + msg));
                    }
                }
                else if (res.code == 404)
                {
                    t.State.done = true;
                    t.State.status = "aborted";
                    t.State.result = "le serveur ne connaît plus ce build";
                }
                else t.Note = ErrorOf(res);
                Changed?.Invoke();
            }));
        }

        /// <summary>Télécharge l'APK du build dans Builds/&lt;XP&gt;/Serveur/, puis l'installe si demandé.</summary>
        public static void Download(Tracked t, Action<string> say, bool install)
        {
            var art = t.State?.artifacts?.FirstOrDefault(a => a.name.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
                      ?? t.State?.artifacts?.FirstOrDefault();
            if (art == null) { say("ERREUR ce build n'a pas de fichier à télécharger."); return; }
            if (t.Download >= 0) return;
            var dest = Path.GetFullPath(Path.Combine(XpBuild.BuildsFolder, t.XpId, "Serveur", art.name));
            var token = Token;
            t.Download = 0;
            Changed?.Invoke();
            Task.Run(async () =>
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    using var req = new HttpRequestMessage(HttpMethod.Get, art.url);
                    if (token.Length > 0) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    using var res = await s_Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
                    if (!res.IsSuccessStatusCode) return $"HTTP {(int)res.StatusCode}";
                    var total = res.Content.Headers.ContentLength ?? art.size;
                    using (var src = await res.Content.ReadAsStreamAsync())
                    using (var dst = File.Create(dest + ".part"))
                    {
                        var buf = new byte[1 << 16];
                        long done = 0;
                        var lastPct = -1;
                        int n;
                        while ((n = await src.ReadAsync(buf, 0, buf.Length)) > 0)
                        {
                            await dst.WriteAsync(buf, 0, n);
                            done += n;
                            var pct = total > 0 ? (int)(done * 100 / total) : 0;
                            if (pct != lastPct) { lastPct = pct; Post(() => { t.Download = pct / 100f; Changed?.Invoke(); }); }
                        }
                    }
                    if (File.Exists(dest)) File.Delete(dest);
                    File.Move(dest + ".part", dest);
                    return null;
                }
                catch (Exception e)
                {
                    return (e.InnerException ?? e).Message;
                }
            }).ContinueWith(r => Post(() =>
            {
                t.Download = -1;
                if (r.Result != null) say("ERREUR téléchargement : " + r.Result);
                else
                {
                    t.LocalFile = dest;
                    say($"OK APK téléchargé : {dest}");
                    if (install) Install(t, say);
                }
                Changed?.Invoke();
            }));
        }

        /// <summary>Installe l'APK téléchargé sur les casques cochés de ce poste et lance la bonne app (MR ou VR).</summary>
        public static void Install(Tracked t, Action<string> say)
        {
            if (string.IsNullOrEmpty(t.LocalFile) || !File.Exists(t.LocalFile)) { Download(t, say, true); return; }
            say($"Installation de {Path.GetFileName(t.LocalFile)} sur le casque…");
            var file = t.LocalFile;
            var package = t.Package;
            EditorApplication.delayCall += () => say(XpBuild.InstallApk(file, package));
        }

        public static void Cancel(Tracked t, Action<string> say)
        {
            var url = ServerUrl;
            var token = Token;
            Task.Run(() => Send(url, token, HttpMethod.Post, $"/api/builds/{t.State.id}/cancel", "{}")).ContinueWith(r => Post(() =>
            {
                say(r.Result.code == 200 ? "OK annulation demandée." : "ERREUR " + ErrorOf(r.Result));
                t.NextPoll = 0;
            }));
        }

        /// <summary>Récupère le log complet du build et l'ouvre dans l'éditeur de texte par défaut.</summary>
        public static void OpenLog(Tracked t, Action<string> say)
        {
            var url = ServerUrl;
            var token = Token;
            var id = t.State.id;
            Task.Run(() => Send(url, token, HttpMethod.Get, $"/api/builds/{id}/log", null, 60)).ContinueWith(r => Post(() =>
            {
                if (r.Result.code != 200) { say("ERREUR " + ErrorOf(r.Result)); return; }
                var file = Path.GetFullPath(Path.Combine("Temp", $"BuildServeur-{id}.log"));
                File.WriteAllText(file, r.Result.text);
                EditorUtility.OpenWithDefaultApp(file);
            }));
        }

        /// <summary>Vérifie adresse, token et projet, avec un message qui dit quoi corriger.</summary>
        public static void TestConnection(Action<string> say)
        {
            var url = ServerUrl;
            var token = Token;
            var project = ProjectId;
            say($"Test de {url}…");
            Task.Run(async () =>
            {
                var doc = await Send(url, token, HttpMethod.Get, "/api", null, 10, auth: false);
                if (doc.code == 0) return "ERREUR " + ErrorOf(doc);
                var cat = await Send(url, token, HttpMethod.Get, "/api/catalog", null, 10);
                if (cat.code == 401) return "ERREUR serveur joignable, mais token refusé : copie celui du config.json du PC de build.";
                if (cat.code != 200) return "ERREUR " + ErrorOf(cat);
                return cat.text.Contains($"\"id\":\"{project}\"")
                    ? $"OK serveur joignable, token accepté, projet « {project} » présent."
                    : $"ERREUR serveur joignable et token accepté, mais pas de projet « {project} » (voir {url}/api/catalog).";
            }).ContinueWith(r => Post(() => say(r.Result)));
        }

        // ------------------------------------------------------------------ HTTP / JSON

        static async Task<(int code, string text, string error)> Send(string url, string token, HttpMethod method, string path,
            string body, int timeoutSec = 20, bool auth = true)
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSec));
                using var req = new HttpRequestMessage(method, url + path);
                if (auth && token.Length > 0) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                if (body != null) req.Content = new StringContent(body, Encoding.UTF8, "application/json");
                using var res = await s_Http.SendAsync(req, cts.Token);
                return ((int)res.StatusCode, await res.Content.ReadAsStringAsync(), null);
            }
            catch (OperationCanceledException)
            {
                return (0, null, $"pas de réponse en {timeoutSec} s");
            }
            catch (Exception e)
            {
                return (0, null, (e.InnerException ?? e).Message);
            }
        }

        [Serializable] sealed class ErrorBody { public string error; }

        static string ErrorOf((int code, string text, string error) r)
        {
            if (r.code == 0)
                return $"serveur injoignable ({r.error}) : vérifie l'adresse dans Réglages et que ce poste est sur le même réseau ou tailnet que le PC de build.";
            if (r.code == 401) return "token refusé : renseigne celui du config.json du PC de build dans Réglages.";
            try
            {
                var e = JsonUtility.FromJson<ErrorBody>(r.text);
                if (!string.IsNullOrEmpty(e?.error)) return e.error;
            }
            catch (Exception) { /* pas du JSON */ }
            return $"HTTP {r.code}";
        }

        /// <summary>
        /// Le serveur builde depuis la fiche archivée et jette son workspace : le numéro qu'il a buildé ne revient
        /// jamais dans Plastic. On le reporte sur la fiche de ce poste (jamais en arrière) ; archivée avec le
        /// prochain commit, le build serveur suivant repart de là au lieu de reprendre un ancien numéro.
        /// </summary>
        public static void AlignVersion(string xpId, BuiltVersion built, Action<string> say)
        {
            if (built == null || string.IsNullOrEmpty(built.version) || built.code <= 0) return;
            say(XpBuild.SetServerVersion(xpId, built.version, built.code) + " (à archiver avec le prochain commit)");
        }

        static State Parse(string json)
        {
            var s = JsonUtility.FromJson<State>(json) ?? new State();
            var m = Regex.Match(json, "\"expectedSeconds\"\\s*:\\s*([0-9.]+)");
            if (m.Success) s.expectedSeconds = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            return s;
        }

        static string Json(string s) => s == null ? "null"
            : "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "") + "\"";

        static string Last(string output) =>
            output?.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0) ?? "";

        /// <summary>Secondes écoulées depuis le début du build (0 si pas commencé).</summary>
        public static double Elapsed(State s) =>
            DateTime.TryParse(s?.startedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var start)
                ? Math.Max(0, (DateTime.UtcNow - start.ToUniversalTime()).TotalSeconds) : 0;
    }
}
