using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Evaveo.MRKit.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Build tab, around the window's existing build buttons: quick options, what to know before building (last
    /// APK, last build's duration, shader cache), the pre-build checks (a blocking one greys out the build buttons,
    /// unless « Builder quand même »), and the XP's build history.
    /// </summary>
    public sealed class BuildTab : IXpTab, IXpSectionHost
    {
        VisualElement m_Sections;

        public string Tab => XpToolSections.Build;

        public VisualElement SectionHost => m_Sections;

        static readonly string[] k_BuildButtons = { "btn-build", "btn-build-run", "btn-apk", "btn-webgl" };

        VisualElement m_Root;
        DropdownField m_Delivery;
        bool m_Updating;
        static readonly string[] k_DeliveryLabels = { "APK propre (standalone)", "Bibliothèque du Hub (données)", "APK unique (le Hub)" };
        Label m_Info;
        readonly Dictionary<Core.Modules.XpPlatform, Toggle> m_Targets = new();
        VisualElement m_SupportLines;
        VisualElement m_Hubs;
        VisualElement m_HubBuilds;
        VisualElement m_Checks;
        VisualElement m_History;
        Toggle m_Force;
        Toggle m_ScriptsOnly;
        ExperienceDefinition m_Xp;
        Action<string> m_Say;


        public void Build(VisualElement root, Action<string> say)
        {
            m_Root = root;
            var extra = root.Q("build-extra");

            // Livraison de l'XP : son propre APK, ou des données dans la bibliothèque du Hub (APK unique).
            var deliveryRow = new VisualElement();
            deliveryRow.AddToClassList("xp-row");
            m_Delivery = new DropdownField("Livraison", new List<string>(k_DeliveryLabels), 0)
            {
                tooltip = "APK propre : l'XP se builde seule. Bibliothèque du Hub : scène et assets publiés en données, " +
                          "son code part dans l'APK unique. APK unique : cette fiche est le Hub.",
            };
            m_Delivery.RegisterValueChangedCallback(e =>
            {
                if (m_Updating) return;
                // L'XP sélectionnée dans la fenêtre, pas la dernière montrée par cet onglet.
                var xp = XpCatalog.Find(XpManagerWindow.SelectedId);
                if (xp == null) return;
                var index = Array.IndexOf(k_DeliveryLabels, e.newValue);
                say(XpBuild.SetDelivery(xp.Id, ((Core.Modules.XpDelivery)index).ToString()));
                Show(xp);
                root.panel?.visualTree.Q<ListView>("xp-list")?.RefreshItems();
            });
            deliveryRow.Add(m_Delivery);
            extra.Add(deliveryRow);
            extra.Add(BuildSupports(say));
            m_Info = new Label { name = "build-more" };
            m_Info.AddToClassList("xp-build-info");
            extra.Add(m_Info);
            var options = new VisualElement();
            options.AddToClassList("xp-row");
            m_ScriptsOnly = new Toggle("Scripts only") { value = XpBuildOptions.ScriptsOnly, tooltip = "Ne recompile que le code : seulement si le dernier build réussi avait les mêmes réglages." };
            m_ScriptsOnly.RegisterValueChangedCallback(e => XpBuildOptions.ScriptsOnly = e.newValue);
            var fast = new Toggle("IL2CPP rapide (build de test)") { value = XpBuildOptions.FastIl2cpp, tooltip = "« Faster (smaller) builds » le temps du build ; « Faster runtime » pour un build de livraison." };
            fast.RegisterValueChangedCallback(e => { XpBuildOptions.FastIl2cpp = e.newValue; Show(m_Xp); });
            options.Add(m_ScriptsOnly);
            options.Add(fast);
            extra.Add(options);

            // Full VR: a second APK (VRShell + the XP's scene), never the same as the MR one.
            var vr = new VisualElement();
            vr.AddToClassList("xp-row");
            var vrToggle = new Toggle("VR complète (APK « -VR »)") { value = XpBuildOptions.Vr, tooltip = "Les boutons Build / Build & Run / APK produisent l'APK VR : pièce virtuelle (fiche, sinon celle du Kit), pas de passthrough ni de scan, téléportation. Décoché : réalité mixte." };
            vrToggle.RegisterValueChangedCallback(e => { XpBuildOptions.Vr = e.newValue; Show(m_Xp); });
            var vrPlay = new Button(() =>
            {
                if (m_Xp != null) say(XpBuild.PlayVr(m_Xp.Id));
            }) { text = "Tester VR dans l'Editor", tooltip = "Shell VR + scène de l'XP en Play (XR actif : simulation ou Link)." };
            vr.Add(vrToggle);
            vr.Add(vrPlay);
            extra.Add(vr);

            // Desktop variant of the same XP: browser, orbit camera, clickable points.
            var web = new VisualElement();
            web.AddToClassList("xp-row");
            var webBuild = new Button(() =>
            {
                if (m_Xp == null) return;
                say($"Build WebGL de {m_Xp.Id} en cours (bascule de cible, peut être long)…");
                var id = m_Xp.Id;
                EditorApplication.delayCall += () => { say(XpBuild.BuildWebGL(id)); Show(m_Xp); };
            }) { name = "btn-webgl", text = "Build WebGL (navigateur)", tooltip = "Même scène, sans casque : plateau, caméra orbite à la souris, clic sur les points. Ne consomme pas de version ; revient sur Android ensuite." };
            var webOpen = new Button(() =>
            {
                var folder = m_Xp != null ? XpBuild.LastWebGL(m_Xp.Id) : "";
                if (string.IsNullOrEmpty(folder)) say("ERREUR aucun build WebGL : builder d'abord.");
                else EditorUtility.RevealInFinder(Path.Combine(folder, "index.html"));
            }) { text = "Ouvrir le dossier WebGL" };
            var webServe = new Button(() =>
            {
                if (m_Xp != null) say(XpWebServer.Open(m_Xp.Id));
            }) { text = "Ouvrir dans le navigateur", tooltip = $"Serveur web local (http://localhost:{XpWebServer.DefaultPort}/) sur le dernier build WebGL, puis ouvre le navigateur." };
            var webStop = new Button(() => say(XpWebServer.Stop())) { text = "Arrêter le serveur" };
            var webPlay = new Button(() =>
            {
                if (m_Xp != null) say(XpBuild.PlayDesktop(m_Xp.Id));
            }) { text = "Tester dans l'Editor", tooltip = "Variante navigateur en Play, sans changer de cible ni builder." };
            web.Add(webBuild);
            web.Add(webPlay);
            web.Add(webOpen);
            web.Add(webServe);
            web.Add(webStop);
            extra.Add(web);

            // Single APK: XPs delivered as data (Studio module, « Livraison »), published apart from any APK.
            var data = new VisualElement();
            data.AddToClassList("xp-row");
            data.Add(new Button(() =>
            {
                // L'XP sélectionnée dans la fenêtre, et elle seule.
                var id = XpManagerWindow.SelectedId;
                if (string.IsNullOrEmpty(id)) return;
                say($"Publication de {id} pour la bibliothèque du Hub en cours…");
                EditorApplication.delayCall += () => { say(XpBuild.PublishData(id)); Show(XpCatalog.Find(id)); };
            }) { name = "btn-publish-data", text = "Publier cette XP dans le Hub", tooltip = "Scène et assets de CETTE XP → Builds/XpData/Android/<Id> (ses bundles, son catalogue, son entrée dans xps.json). Les autres XP publiées ne bougent pas. Une XP en « APK propre » passe en « Bibliothèque du Hub »." });
            data.Add(new Button(() =>
            {
                say("Publication de toutes les XP en « Bibliothèque du Hub » en cours…");
                EditorApplication.delayCall += () => { say(XpDataPublisher.PublishAll()); Show(XpCatalog.Find(XpManagerWindow.SelectedId)); };
            }) { text = "Publier toutes les XP du Hub", tooltip = "Chaque XP en « Bibliothèque du Hub », l'une après l'autre, chacune dans son dossier." });
            data.Add(new Button(() =>
            {
                var dir = Path.GetFullPath(XpDataPublisher.OutputRoot);
                Directory.CreateDirectory(dir);
                EditorUtility.RevealInFinder(dir + "/");
            }) { text = "Dossier des données" });
            extra.Add(data);

            m_Say = say;
            m_Sections = new VisualElement { name = "build-sections" };
            extra.Add(m_Sections);   // Sections des modules (build sur le serveur…), IXpToolSection.Tab = "build".

            var after = root.Q("build-after");
            after.Add(Title("Vérifications avant build"));
            m_Checks = new VisualElement();
            after.Add(m_Checks);
            m_Force = new Toggle("Builder quand même") { tooltip = "Passer outre une vérification bloquante." };
            m_Force.RegisterValueChangedCallback(_ => Show(m_Xp));
            after.Add(m_Force);
            after.Add(new Button(() => Show(m_Xp)) { text = "Revérifier" });
            after.Add(Title("Historique des builds"));
            m_History = new VisualElement();
            after.Add(m_History);
        }

        // ── Supports et Hubs (multi-support étape 6) ─────────────────────────

        VisualElement BuildSupports(Action<string> say)
        {
            var box = new VisualElement();
            box.Add(Title("Supports"));
            var row = new VisualElement();
            row.AddToClassList("xp-row");
            foreach (var p in Core.Modules.PlatformSupport.Each)
            {
                var platform = p;
                var t = new Toggle(Core.Modules.PlatformSupport.Label(p)) { tooltip = "Support visé par l'XP : publiée en données et buildable pour ce support." };
                t.RegisterValueChangedCallback(e =>
                {
                    if (m_Updating) return;
                    var xp = XpCatalog.Find(XpManagerWindow.SelectedId);
                    if (xp == null) return;
                    var targets = XpModules.TargetPlatforms(xp);
                    targets = e.newValue ? targets | platform : targets & ~platform;
                    say(XpCli.SetPlatforms(xp.Id, targets.ToString()));
                    Show(xp);
                });
                m_Targets[p] = t;
                row.Add(t);
            }
            box.Add(row);
            m_SupportLines = new VisualElement();
            box.Add(m_SupportLines);
            var actions = new VisualElement();
            actions.AddToClassList("xp-row");
            actions.Add(new Button(() =>
            {
                var id = XpManagerWindow.SelectedId;
                if (string.IsNullOrEmpty(id)) return;
                say($"Publication de {id} sur chacun de ses supports (bascules de cible, long)…");
                EditorApplication.delayCall += () => say(XpDataPublisher.PublishEverywhere(id));
            }) { text = "Publier sur tous ses supports", tooltip = "Une publication par support visé, même numéro de version ; la cible change entre deux et revient à la fin." });
            actions.Add(new Button(() => say(XpDataPublishQueue.Status() is { Length: > 0 } st ? st : "Aucune publication multi-support en cours.")) { text = "État de la publication" });
            actions.Add(new Button(() => say(XpDataPublishQueue.Cancel())) { text = "Arrêter" });
            box.Add(actions);

            box.Add(Title("Hubs"));
            m_Hubs = new VisualElement();
            box.Add(m_Hubs);
            m_HubBuilds = new VisualElement();
            m_HubBuilds.AddToClassList("xp-row");
            void HubBuild(string text, string label, Func<string, string> build) =>
                m_HubBuilds.Add(new Button(() =>
                {
                    var id = XpManagerWindow.SelectedId;
                    if (string.IsNullOrEmpty(id)) return;
                    say($"Build {label} de {id} en cours (peut basculer la cible)…");
                    EditorApplication.delayCall += () => { say(build(id)); Show(XpCatalog.Find(id)); };
                }) { text = text });
            HubBuild("Build Hub casque", "casque", XpBuild.BuildDefault);
            HubBuild("Build Hub PC", "PC", XpBuild.BuildDesktop);
            HubBuild("Build Hub web", "web", XpBuild.BuildWebGL);
            m_HubBuilds.Add(new Button(() =>
            {
                var exe = m_Xp != null ? XpBuild.LastDesktop(m_Xp.Id) : "";
                if (string.IsNullOrEmpty(exe)) say("ERREUR aucun build PC : builder d'abord.");
                else EditorUtility.RevealInFinder(exe);
            }) { text = "Dossier du build PC" });
            box.Add(m_HubBuilds);
            return box;
        }

        void ShowSupports(ExperienceDefinition xp)
        {
            m_SupportLines.Clear();
            m_Hubs.Clear();
            var studio = xp.StudioRead();
            m_Updating = true;
            var targets = XpModules.TargetPlatforms(xp);
            foreach (var kv in m_Targets)
            {
                kv.Value.SetValueWithoutNotify((targets & kv.Key) != 0);
                kv.Value.SetEnabled(xp.Studio() != null);
            }
            m_Updating = false;
            foreach (var line in XpSupports.Of(xp))
            {
                var l = new Label(XpSupports.Describe(line));
                l.AddToClassList("xp-check");
                l.AddToClassList(!line.Targeted ? "xp-check-ok"
                    : line.Level == Core.Modules.SupportLevel.Unsupported ? "xp-check-block"
                    : line.Level == Core.Modules.SupportLevel.Degraded || (line.Published != null && !line.PublishedUpToDate) ? "xp-check-warn" : "xp-check-ok");
                m_SupportLines.Add(l);
            }
            var hubs = XpSupports.Hubs();
            if (hubs.Count == 0)
                m_Hubs.Add(new Label("Aucun Hub : passer une fiche en « APK unique (le Hub) »."));
            foreach (var hub in hubs)
            {
                var ht = XpModules.TargetPlatforms(hub);
                var offers = string.Join("\n  ", Core.Modules.PlatformSupport.Each.Where(p => (ht & p) != 0).Select(p =>
                {
                    var ids = XpSupports.OfferedOn(p);
                    return $"{Core.Modules.PlatformSupport.Label(p)} : {(ids.Count == 0 ? "aucune XP" : string.Join(", ", ids))}";
                }));
                m_Hubs.Add(new Label($"{hub.Id} ({hub.StudioRead().DataUrl}){(hub == xp ? " ← sélectionné" : "")}\n  {offers}"));
            }
            m_HubBuilds.style.display = studio != null && studio.Delivery == Core.Modules.XpDelivery.Host ? DisplayStyle.Flex : DisplayStyle.None;
        }

        public void Show(ExperienceDefinition xp)
        {
            m_Xp = xp;
            if (m_Root == null)
                return;
            m_Checks.Clear();
            m_History.Clear();
            if (xp == null)
            {
                m_Info.text = "";
                return;
            }

            var history = BuildHistory.Load(xp.Id);
            var last = history.LastOrDefault();
            var apk = XpBuild.LastApk(xp.Id);
            var apkInfo = string.IsNullOrEmpty(apk) ? "aucun" : $"{Path.GetFileName(apk)} — {Mb(new FileInfo(apk).Length)}, {File.GetLastWriteTime(apk):yyyy-MM-dd HH:mm}";
            var web = XpBuild.LastWebGL(xp.Id);
            var studio = xp.StudioRead();
            m_Updating = true;
            m_Delivery.SetValueWithoutNotify(k_DeliveryLabels[(int)studio.Delivery]);
            m_Delivery.SetEnabled(xp.Studio() != null);
            m_Updating = false;
            ShowSupports(xp);
            var delivery = studio.Delivery switch
            {
                Core.Modules.XpDelivery.Data => $"Données pour l'APK unique (publication d{studio.DataVersion})",
                Core.Modules.XpDelivery.Host => $"APK unique ({studio.DataUrl})",
                _ => "APK propre (standalone)",
            };
            m_Info.text = $"Livraison : {delivery}"
                          + $"\nDernier APK : {apkInfo}"
                          + $"\nDernier WebGL : {(string.IsNullOrEmpty(web) ? "aucun" : $"{Path.GetFileName(web)}, {Directory.GetLastWriteTime(web):yyyy-MM-dd HH:mm}")}"
                          + $"\nDernier build : {(last == null ? "aucun enregistré" : $"{last.Date}, {Duration(last.Seconds)}, {(last.Success ? "réussi" : "raté")}")}"
                          + $"\nCache des shaders : {Mb(FolderBytes("Library/ShaderCache"))} (le vider rallonge le build suivant)";
            m_ScriptsOnly.SetEnabled(BuildRecord.ScriptsOnlyAllowed(history, XpBuildOptions.FastIl2cpp, false, XpBuildOptions.Vr)
                                     || BuildRecord.ScriptsOnlyAllowed(history, XpBuildOptions.FastIl2cpp, true, XpBuildOptions.Vr));

            var checks = BuildChecks.Run(xp);
            foreach (var c in checks)
            {
                var line = new Label($"{Mark(c.Level)} {c.Label} : {c.Detail}");
                line.AddToClassList("xp-check");
                line.AddToClassList(c.Level switch { CheckLevel.Block => "xp-check-block", CheckLevel.Warn => "xp-check-warn", _ => "xp-check-ok" });
                m_Checks.Add(line);
            }
            var blocked = checks.Any(c => c.Level == CheckLevel.Block) && !m_Force.value;
            var window = m_Root.panel?.visualTree ?? m_Root;
            foreach (var name in k_BuildButtons)
                window.Q<Button>(name)?.SetEnabled(!blocked);

            for (var i = history.Count - 1; i >= 0 && i >= history.Count - 10; i--)
            {
                var r = history[i];
                var perf = r.Perf != null && r.Perf.Lines > 0 ? $" — casque : {r.Perf.FpsAvg:0} i/s (min {r.Perf.FpsMin:0}), GPU {r.Perf.GpuPct:0} %" : "";
                var flags = (r.ScriptsOnly ? " scripts" : "") + (r.FastIl2cpp ? " il2cpp-rapide" : "") + (r.Development ? " dev" : "");
                m_History.Add(new Label($"{(r.Success ? "✔" : "✘")} {r.Date}  v{r.Version}  {Duration(r.Seconds)}  {Mb(r.ApkBytes)}{flags}{perf}"));
            }
            if (history.Count == 0)
                m_History.Add(new Label("Aucun build enregistré (l'historique commence au prochain build)."));
        }

        static string Rel(string path)
        {
            var root = Directory.GetCurrentDirectory();
            return path.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? path.Substring(root.Length).TrimStart('\\', '/') : path;
        }

        static Label Title(string text)
        {
            var l = new Label(text);
            l.AddToClassList("xp-title");
            l.style.marginTop = 8;
            return l;
        }

        static string Mark(CheckLevel level) => level switch { CheckLevel.Block => "✘", CheckLevel.Warn => "⚠", _ => "✔" };

        static string Mb(long bytes) => $"{bytes / 1048576.0:0} Mo";

        static string Duration(double seconds) =>
            seconds >= 3600 ? $"{(int)(seconds / 3600)} h {(int)(seconds % 3600 / 60):00}" : seconds >= 60 ? $"{(int)(seconds / 60)} min {(int)(seconds % 60):00}" : $"{seconds:0} s";

        // Walking Library/ShaderCache costs ~0,1 s to minutes as it grows: read at most once a minute.
        static long s_FolderBytes;
        static double s_FolderBytesAt = -100;

        static long FolderBytes(string path)
        {
            if (UnityEditor.EditorApplication.timeSinceStartup - s_FolderBytesAt < 60)
                return s_FolderBytes;
            s_FolderBytesAt = UnityEditor.EditorApplication.timeSinceStartup;
            try
            {
                return s_FolderBytes = Directory.Exists(path) ? new DirectoryInfo(path).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) : 0;
            }
            catch (Exception)
            {
                return 0;
            }
        }
    }
}
