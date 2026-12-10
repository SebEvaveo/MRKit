using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Page « Hubs » du Gestionnaire (2026-12-09) : tout le projet, pas l'XP sélectionnée. Chaque Hub et son dernier build
    /// par support (casque, PC, web), à rebuilder case par case ou partout ; chaque XP en données et sa publication par
    /// support, à publier case par case ou tout ce qui n'est pas à jour ; le serveur de données local. Les travaux
    /// passent par <see cref="XpDataPublishQueue"/> : regroupés par cible, le moins de bascules possible.
    /// </summary>
    public sealed class HubsTab : IXpTab
    {
        const float k_NameWidth = 220f;
        const float k_CellWidth = 260f;
        const float k_HeadsetWidth = 520f;

        VisualElement m_Hubs;
        VisualElement m_Data;
        Label m_Queue;
        Button m_Cancel;
        Label m_Server;
        Action<string> m_Say;

        public void Build(VisualElement root, Action<string> say)
        {
            m_Say = say;

            root.Add(Title("File de builds et de publications"));
            m_Queue = new Label();
            m_Queue.AddToClassList("xp-build-info");
            root.Add(m_Queue);
            var queueRow = Row();
            m_Cancel = new Button(() => { Say(XpDataPublishQueue.Cancel()); Refresh(); }) { text = "Arrêter après le travail en cours" };
            queueRow.Add(m_Cancel);
            queueRow.Add(new Button(Refresh) { text = "↻ Rafraîchir" });
            root.Add(queueRow);
            root.Add(Note("Un travail demande sa cible (Android, Windows, WebGL) : la file bascule de l'une à l'autre (réimport, long, " +
                          "beaucoup de mémoire) puis revient à la cible de départ. Tout ce qui vise la même cible passe d'affilée."));

            root.Add(Title("Hubs"));
            m_Hubs = new VisualElement();
            root.Add(m_Hubs);

            root.Add(Title("XP en données"));
            root.Add(Note("Une case par support visé par la fiche : numéro publié, ✔ à jour, ⚠ code changé depuis (republier), — jamais publiée. " +
                          "Clic sur une case : la publier pour ce support."));
            m_Data = new VisualElement();
            root.Add(m_Data);
            var dataRow = Row();
            dataRow.Add(new Button(() => Enqueue("publication de ce qui n'est pas à jour", StaleData())) { text = "Publier tout ce qui n'est pas à jour" });
            dataRow.Add(new Button(() => Enqueue("mise à jour complète", StaleData().Select(j => (j.Item1, j.Item2, j.Item3, (XrHeadset?)null)).Concat(AllHubBuilds()))) { text = "Tout mettre à jour (données + Hubs)" });
            dataRow.Add(new Button(() =>
            {
                var dir = Path.GetFullPath(XpDataPublisher.OutputRoot);
                Directory.CreateDirectory(dir);
                EditorUtility.RevealInFinder(dir + "/");
            }) { text = "Dossier des données" });
            root.Add(dataRow);

            root.Add(Title("Serveur de données (ce poste)"));
            m_Server = new Label();
            m_Server.AddToClassList("xp-build-info");
            root.Add(m_Server);
            var serverRow = Row();
            serverRow.Add(new Button(() => { Say(XpDataServer.Start()); Refresh(); }) { text = "Démarrer" });
            serverRow.Add(new Button(() => { Say(XpDataServer.Stop()); Refresh(); }) { text = "Arrêter" });
            root.Add(serverRow);

            // La file avance pendant que la fenêtre est ouverte : on suit son état.
            root.schedule.Execute(() => { if (XpDataPublishQueue.Active) Refresh(); }).Every(3000);
        }

        public void Show(ExperienceDefinition xp) => Refresh();

        void Refresh()
        {
            if (m_Hubs == null)
                return;
            var status = XpDataPublishQueue.Status();
            var active = XpDataPublishQueue.Active;
            m_Queue.text = string.IsNullOrEmpty(status) ? "Aucun travail en cours." : status;
            m_Cancel.SetEnabled(active);
            m_Server.text = XpDataServer.Status();
            ShowHubs(active);
            ShowData(active);
        }

        // ── Hubs ─────────────────────────────────────────────────────────────

        void ShowHubs(bool busy)
        {
            m_Hubs.Clear();
            var hubs = XpSupports.Hubs();
            if (hubs.Count == 0)
            {
                m_Hubs.Add(Note("Aucun Hub : passer une fiche en « APK unique (le Hub) » (page Builds de cette XP)."));
                return;
            }
            m_Hubs.Add(Header("Hub", true));
            foreach (var hub in hubs)
            {
                var row = Row();
                row.Add(NameCell($"{hub.DisplayName}\n{hub.Id} · v{hub.StudioRead()?.AppVersion}"));
                var lines = XpSupports.Of(hub);
                foreach (var platform in PlatformSupport.Each)
                {
                    var line = lines.First(l => l.Platform == platform);
                    var cell = Cell(platform == XpPlatform.Headset ? k_HeadsetWidth : k_CellWidth);
                    if (platform == XpPlatform.Headset && line.Targeted)
                    {
                        cell.Add(HeadsetBuilds.Cell(hub, !busy, Say, () => Show(null)));
                        row.Add(cell);
                        continue;
                    }
                    var built = string.IsNullOrEmpty(line.LastBuild) ? "jamais buildé" : line.LastBuild;
                    var label = new Label(line.Targeted ? built : "non visé") { style = { whiteSpace = WhiteSpace.Normal } };
                    label.AddToClassList("xp-check");
                    label.AddToClassList(!line.Targeted ? "xp-check-ok" : string.IsNullOrEmpty(line.LastBuild) ? "xp-check-warn" : "xp-check-ok");
                    cell.Add(label);
                    if (line.Targeted)
                    {
                        var buttons = new VisualElement { style = { flexDirection = FlexDirection.Row } };
                        var id = hub.Id;
                        var p = platform;
                        var rebuild = new Button(() => Enqueue($"build du Hub {id} {PlatformSupport.Label(p)}",
                            new[] { (XpDataPublishQueue.JobKind.Build, id, p) })) { text = "Rebuild" };
                        rebuild.SetEnabled(!busy);
                        buttons.Add(rebuild);
                        if (Open(id, p, line.LastBuild) is { } open)
                            buttons.Add(open);
                        cell.Add(buttons);
                    }
                    row.Add(cell);
                }
                var all = new Button(() => Enqueue($"build du Hub {hub.Id} partout", HubBuilds(hub))) { text = "Rebuild partout" };
                all.SetEnabled(!busy);
                row.Add(all);
                m_Hubs.Add(row);
            }
        }

        /// <summary>Le bouton qui sert le dernier build d'un support : installer, ouvrir le dossier, ouvrir le navigateur.</summary>
        Button Open(string id, XpPlatform platform, string lastBuild)
        {
            if (string.IsNullOrEmpty(lastBuild))
                return null;
            return platform switch
            {
                XpPlatform.Headset => new Button(() => Say(XpBuild.Install(id))) { text = "Installer", tooltip = "Sur les casques cochés (page Builds de l’XP)." },
                XpPlatform.Desktop => new Button(() =>
                {
                    var exe = XpBuild.LastDesktop(id);
                    if (string.IsNullOrEmpty(exe)) Say("ERREUR aucun build PC.");
                    else EditorUtility.RevealInFinder(exe);
                }) { text = "Dossier" },
                XpPlatform.Phone => new Button(() => EditorUtility.RevealInFinder(XpBuild.LastPhone(id))) { text = "Dossier", tooltip = "APK téléphone : à installer par adb ou en copiant le fichier." },
                XpPlatform.Web => new Button(() => Say(XpWebServer.Open(id))) { text = "Ouvrir", tooltip = $"Serveur web local (http://localhost:{XpWebServer.DefaultPort}/)." },
                _ => null,
            };
        }

        /// <summary>Tous les builds d'un Hub : un par support visé, et pour le casque un APK par marque (Quest, PICO si la fiche le peut).</summary>
        static IEnumerable<(XpDataPublishQueue.JobKind, string, XpPlatform, XrHeadset?)> HubBuilds(ExperienceDefinition hub)
        {
            var targets = XpModules.TargetPlatforms(hub);
            foreach (var p in PlatformSupport.Each.Where(p => (targets & p) != 0))
            {
                if (p != XpPlatform.Headset)
                {
                    yield return (XpDataPublishQueue.JobKind.Build, hub.Id, p, null);
                    continue;
                }
                foreach (var h in new[] { XrHeadset.Quest, XrHeadset.Pico })
                    if (XpBuild.HeadsetProblem(hub, h) == null)
                        yield return (XpDataPublishQueue.JobKind.Build, hub.Id, p, h);
            }
        }

        static IEnumerable<(XpDataPublishQueue.JobKind, string, XpPlatform, XrHeadset?)> AllHubBuilds() =>
            XpSupports.Hubs().SelectMany(HubBuilds);

        // ── XP en données ────────────────────────────────────────────────────

        void ShowData(bool busy)
        {
            m_Data.Clear();
            var xps = XpDataPublisher.DataXps();
            if (xps.Count == 0)
            {
                m_Data.Add(Note("Aucune XP en « Bibliothèque du Hub »."));
                return;
            }
            m_Data.Add(Header("XP"));
            foreach (var xp in xps.OrderBy(x => x.DisplayName))
            {
                var row = Row();
                row.Add(NameCell(xp.DisplayName == xp.Id ? xp.Id : $"{xp.DisplayName}\n{xp.Id}"));
                var lines = XpSupports.Of(xp);
                foreach (var platform in PlatformSupport.Each)
                {
                    var line = lines.First(l => l.Platform == platform);
                    var cell = Cell();
                    if (!line.Targeted)
                    {
                        cell.Add(new Label("non visé") { style = { opacity = 0.5f } });
                    }
                    else if (line.Level == SupportLevel.Unsupported)
                    {
                        var l = new Label($"injouable ({line.Note})") { style = { whiteSpace = WhiteSpace.Normal } };
                        l.AddToClassList("xp-check");
                        l.AddToClassList("xp-check-block");
                        cell.Add(l);
                    }
                    else
                    {
                        var text = line.Published == null ? "— publier"
                            : line.PublishedUpToDate ? $"✔ d{line.Published.version}" : $"⚠ d{line.Published.version} : republier";
                        var id = xp.Id;
                        var p = platform;
                        var b = new Button(() => Enqueue($"publication de {id} {PlatformSupport.Label(p)}",
                            new[] { (XpDataPublishQueue.JobKind.Publish, id, p) }))
                        {
                            text = text,
                            tooltip = line.Published == null ? "Jamais publiée pour ce support."
                                : $"Publiée le {line.Published.published}." + (line.PublishedUpToDate ? "" : " Le code dont elle dépend a changé depuis."),
                        };
                        b.AddToClassList(line.Published != null && line.PublishedUpToDate ? "xp-check-ok" : "xp-check-warn");
                        b.SetEnabled(!busy);
                        cell.Add(b);
                    }
                    row.Add(cell);
                }
                var everywhere = new Button(() => Say(XpDataPublisher.PublishEverywhere(xp.Id))) { text = "Publier partout" };
                everywhere.SetEnabled(!busy);
                row.Add(everywhere);
                m_Data.Add(row);
            }
        }

        /// <summary>Toutes les cases publiables pas à jour (jamais publiée, ou code changé depuis).</summary>
        static IEnumerable<(XpDataPublishQueue.JobKind, string, XpPlatform)> StaleData() =>
            XpDataPublisher.DataXps().SelectMany(xp => XpSupports.Of(xp)
                .Where(l => l.Targeted && l.Level != SupportLevel.Unsupported && (l.Published == null || !l.PublishedUpToDate))
                .Select(l => (XpDataPublishQueue.JobKind.Publish, xp.Id, l.Platform)));

        void Enqueue(string title, IEnumerable<(XpDataPublishQueue.JobKind, string, XpPlatform)> jobs) =>
            Enqueue(title, jobs.Select(j => (j.Item1, j.Item2, j.Item3, (XrHeadset?)null)));

        void Enqueue(string title, IEnumerable<(XpDataPublishQueue.JobKind, string, XpPlatform, XrHeadset?)> jobs)
        {
            Say(XpDataPublishQueue.BeginJobs(title, jobs));
            Refresh();
        }

        // ── Mise en forme ────────────────────────────────────────────────────

        void Say(string message) => m_Say?.Invoke(message);

        static VisualElement Header(string first, bool wideHeadset = false)
        {
            var row = Row();
            row.Add(new Label(first) { style = { width = k_NameWidth, unityFontStyleAndWeight = FontStyle.Bold } });
            foreach (var p in PlatformSupport.Each)
                row.Add(new Label(PlatformSupport.Label(p) + (wideHeadset && p == XpPlatform.Headset ? " (Quest, PICO : un APK chacun)" : "")) { style = { width = wideHeadset && p == XpPlatform.Headset ? k_HeadsetWidth : k_CellWidth, unityFontStyleAndWeight = FontStyle.Bold } });
            return row;
        }

        static Label NameCell(string text) =>
            new(text) { style = { width = k_NameWidth, whiteSpace = WhiteSpace.Normal, unityTextAlign = TextAnchor.MiddleLeft } };

        static VisualElement Cell(float width = k_CellWidth) =>
            new() { style = { width = width, paddingRight = 8, justifyContent = Justify.Center } };

        static VisualElement Row()
        {
            var row = new VisualElement();
            row.AddToClassList("xp-row");
            row.style.alignItems = Align.Center;
            row.style.marginBottom = 4;
            return row;
        }

        static Label Title(string text)
        {
            var l = new Label(text);
            l.AddToClassList("xp-title");
            l.style.marginTop = 8;
            return l;
        }

        static Label Note(string text) => new(text) { style = { whiteSpace = WhiteSpace.Normal, opacity = 0.7f, marginBottom = 4 } };
    }
}
