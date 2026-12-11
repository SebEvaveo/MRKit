using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using Evaveo.MRKit.Editor;
using Evaveo.MRKit.Json;
using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.Content.Import
{
    /// <summary>
    /// Lien avec le serveur du Storyboard Plateau 3D : liste des paquets publiés (Export › Publier le paquet),
    /// téléchargement du dernier, import, puis compte rendu renvoyé au storyboard (onglet Export › Suivi de production).
    /// <para>Adresse et jeton (<c>sbk_…</c>, créé dans « Mon compte » du storyboard) : propres à la machine, jamais
    /// versionnés. Éditeur : <see cref="EditorPrefs"/> (fenêtre MRKit › Importer un paquet XP). Serveur de build :
    /// variables d'environnement <c>STORYBOARD_URL</c> et <c>STORYBOARD_TOKEN</c>, prioritaires.</para>
    /// <para>CLI : <see cref="List"/>, <see cref="ImportFromStoryboard"/>, <see cref="ImportThenBuild"/>, <see cref="Report"/>.</para>
    /// </summary>
    public static class StoryboardLink
    {
        const string PrefUrl = "MRKit.Storyboard.Url", PrefToken = "MRKit.Storyboard.Token";

        public static string Url
        {
            get => (Environment.GetEnvironmentVariable("STORYBOARD_URL") ?? EditorPrefs.GetString(PrefUrl, "")).Trim().TrimEnd('/');
            set => EditorPrefs.SetString(PrefUrl, (value ?? "").Trim());
        }

        public static string Token
        {
            get => (Environment.GetEnvironmentVariable("STORYBOARD_TOKEN") ?? EditorPrefs.GetString(PrefToken, "")).Trim();
            set => EditorPrefs.SetString(PrefToken, (value ?? "").Trim());
        }

        public static bool Configured => Url.Length > 0 && Token.StartsWith("sbk_");

        public sealed class Published
        {
            public string Id, Title, Code, Hash, PublishedAt;
            public int Errors, Warnings;
            public override string ToString() => $"{Title} ({Code}) · publié {PublishedAt} · {Errors} erreur(s)";
        }

        static HttpClient Client()
        {
            var c = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token);
            return c;
        }

        static string Need() => Configured ? null
            : "ERREUR storyboard non configuré : adresse et jeton sbk_ (fenêtre MRKit › Importer un paquet XP, ou STORYBOARD_URL / STORYBOARD_TOKEN).";

        public static List<Published> Packages(out string error)
        {
            error = Need();
            var list = new List<Published>();
            if (error != null) return list;
            try
            {
                using var c = Client();
                var r = c.GetAsync(Url + "/api/packages").Result;
                var body = r.Content.ReadAsStringAsync().Result;
                if (!r.IsSuccessStatusCode) { error = $"ERREUR storyboard {(int)r.StatusCode} : {body}"; return list; }
                foreach (var p in (MiniJson.Arr((Dictionary<string, object>)MiniJson.Parse(body), "packages") ?? new List<object>()).OfType<Dictionary<string, object>>())
                {
                    var pk = MiniJson.Obj(p, "package") ?? new Dictionary<string, object>();
                    list.Add(new Published
                    {
                        Id = MiniJson.Str(p, "id"), Title = MiniJson.Str(p, "titre"), Code = MiniJson.Str(p, "code"),
                        Hash = MiniJson.Str(pk, "packageHash"), PublishedAt = MiniJson.Str(pk, "publishedAt"),
                        Errors = (int)(MiniJson.Num(pk, "errors") ?? 0), Warnings = (int)(MiniJson.Num(pk, "warnings") ?? 0),
                    });
                }
            }
            catch (Exception e) { error = "ERREUR storyboard injoignable : " + (e.InnerException ?? e).Message; }
            return list;
        }

        /// <summary>CLI : les paquets publiés, un par ligne (« id · titre (code) · … »).</summary>
        public static string List()
        {
            var l = Packages(out var err);
            return err ?? (l.Count == 0 ? "OK aucun paquet publié." : $"OK {l.Count} paquet(s)\n" + string.Join("\n", l.Select(p => $"{p.Id} · {p}")));
        }

        /// <summary>Projet du storyboard désigné par son id, ou par le code de son XP.</summary>
        public static Published Find(string idOrCode, out string error)
        {
            var l = Packages(out error);
            if (error != null) return null;
            var p = l.FirstOrDefault(x => x.Id == idOrCode)
                    ?? l.FirstOrDefault(x => string.Equals(x.Code, idOrCode, StringComparison.OrdinalIgnoreCase))
                    ?? l.FirstOrDefault(x => string.Equals(XpPackagePlan.IdFromCode(x.Code ?? ""), idOrCode, StringComparison.OrdinalIgnoreCase));
            if (p == null) error = $"ERREUR aucun paquet publié pour « {idOrCode} » (voir StoryboardLink.List()).";
            return p;
        }

        /// <summary>Télécharge le dernier paquet publié du projet dans <c>Temp/MRKit/</c> ; rend son chemin.</summary>
        public static string Download(string projectId, out string error)
        {
            error = Need();
            if (error != null) return null;
            try
            {
                using var c = Client();
                var r = c.GetAsync($"{Url}/api/projects/{Uri.EscapeDataString(projectId)}/package").Result;
                if (!r.IsSuccessStatusCode) { error = $"ERREUR storyboard {(int)r.StatusCode} : {r.Content.ReadAsStringAsync().Result}"; return null; }
                var dir = Path.Combine(Path.GetDirectoryName(Application.dataPath)!, "Temp", "MRKit");
                Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, projectId + ".mrkit.zip").Replace('\\', '/');
                File.WriteAllBytes(path, r.Content.ReadAsByteArrayAsync().Result);
                return path;
            }
            catch (Exception e) { error = "ERREUR storyboard injoignable : " + (e.InnerException ?? e).Message; return null; }
        }

        /// <summary>Ajoute un événement au suivi du projet (kind : import, build, data, info). Rend « OK » ou « ERREUR … ».</summary>
        public static string Report(string projectId, string kind, bool ok, string message, string version = null, string url = null, string packageHash = null)
        {
            if (Need() is string err) return err;
            try
            {
                var o = new Dictionary<string, object>
                {
                    ["kind"] = kind, ["ok"] = ok, ["message"] = message ?? "", ["source"] = "Unity " + SystemInfo.deviceName,
                };
                if (!string.IsNullOrEmpty(version)) o["version"] = version;
                if (!string.IsNullOrEmpty(url)) o["url"] = url;
                if (!string.IsNullOrEmpty(packageHash)) o["packageHash"] = packageHash;
                using var c = Client();
                var r = c.PostAsync($"{Url}/api/projects/{Uri.EscapeDataString(projectId)}/status",
                    new StringContent(MiniJsonWriter.Write(o), Encoding.UTF8, "application/json")).Result;
                return r.IsSuccessStatusCode ? "OK" : $"ERREUR storyboard {(int)r.StatusCode}";
            }
            catch (Exception e) { return "ERREUR storyboard injoignable : " + (e.InnerException ?? e).Message; }
        }

        /// <summary>Résumé d'un compte rendu d'import pour le suivi : la première ligne et les « ATTENTION ».</summary>
        public static string Summary(string report)
        {
            var lines = (report ?? "").Split('\n');
            var warn = lines.Where(l => l.StartsWith("ATTENTION")).ToList();
            return lines[0] + (warn.Count > 0 ? $"\n{warn.Count} point(s) à reprendre :\n" + string.Join("\n", warn.Take(15)) : "");
        }

        /// <summary>
        /// CLI : télécharge le dernier paquet publié du projet (id ou code de l'XP), l'importe, renvoie le compte rendu au
        /// storyboard. Une XP nouvelle déclenche une recompilation : lancer avec <c>--detach</c>.
        /// </summary>
        public static string ImportFromStoryboard(string idOrCode, bool adopt = false)
        {
            var p = Find(idOrCode, out var err);
            if (p == null) return err;
            var zip = Download(p.Id, out err);
            if (zip == null) return err;
            var report = XpPackageImporter.Import(zip, adopt);
            Report(p.Id, "import", report.StartsWith("OK"), Summary(report), packageHash: p.Hash);
            return report;
        }

        /// <summary>
        /// CLI pour le serveur de build (méthode de build) : importe le dernier paquet publié puis construit l'APK de
        /// l'XP ; l'import et le build sont renvoyés au storyboard. Rend le résultat du build (« OK … vX (code N) »).
        /// </summary>
        public static string ImportThenBuild(string idOrCode)
        {
            var p = Find(idOrCode, out var err);
            if (p == null) return err;
            var import = ImportFromStoryboard(p.Id);
            if (!import.StartsWith("OK")) return import;
            var build = XpBuild.BuildDefault(XpPackagePlan.IdFromCode(p.Code ?? ""));
            var version = System.Text.RegularExpressions.Regex.Match(build, @"v?(\d+\.\d+\.\d+)").Groups[1].Value;
            Report(p.Id, "build", build.StartsWith("OK"), build.Split('\n')[0], version, packageHash: p.Hash);
            return build;
        }

        // ------------------------------------------------------------------------------------------------- fenêtre
        static List<Published> s_List;
        static string s_Error;
        static int s_Pick;
        static bool s_Fold = true;

        /// <summary>Bloc « Depuis le storyboard » de la fenêtre d'import : rend le chemin du paquet téléchargé, sinon null.</summary>
        internal static string DrawGUI(out string projectId)
        {
            projectId = null;
            s_Fold = EditorGUILayout.Foldout(s_Fold, "Depuis le storyboard (dernier paquet publié)", true);
            if (!s_Fold) return null;
            using (new EditorGUI.IndentLevelScope())
            {
                var url = EditorGUILayout.TextField("Adresse", EditorPrefs.GetString(PrefUrl, ""));
                if (url != EditorPrefs.GetString(PrefUrl, "")) Url = url;
                var tok = EditorGUILayout.PasswordField("Jeton sbk_", EditorPrefs.GetString(PrefToken, ""));
                if (tok != EditorPrefs.GetString(PrefToken, "")) Token = tok;
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Lister les paquets", GUILayout.Width(150))) { s_List = Packages(out s_Error); s_Pick = 0; }
                    if (s_List != null && s_List.Count > 0)
                    {
                        s_Pick = EditorGUILayout.Popup(Mathf.Clamp(s_Pick, 0, s_List.Count - 1), s_List.Select(p => p.ToString().Replace("/", "∕")).ToArray());
                        if (GUILayout.Button("Télécharger", GUILayout.Width(100)))
                        {
                            var p = s_List[s_Pick];
                            var path = Download(p.Id, out s_Error);
                            if (path != null) { projectId = p.Id; return path; }
                        }
                    }
                }
                if (s_Error != null) EditorGUILayout.HelpBox(s_Error, MessageType.Warning);
                else if (s_List != null && s_List.Count == 0) EditorGUILayout.HelpBox("Aucun paquet publié (storyboard › Export › Publier le paquet).", MessageType.Info);
            }
            return null;
        }
    }
}
