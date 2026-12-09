using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using UnityEditor;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Page « Livraison » de l'XP sélectionnée (2026-12-09, ex-moitié de l'onglet Build) : comment elle est livrée
    /// (son propre APK, en données dans la bibliothèque du Hub, ou c'est le Hub), les supports qu'elle vise et l'état
    /// de chacun, sa publication, et ses builds PC / navigateur hors Hub. L'APK et les casques : page Casques ; tous les
    /// Hubs et toutes les XP en données : page Hubs.
    /// </summary>
    public sealed class DeliveryTab : IXpTab
    {
        static readonly string[] k_DeliveryLabels = { "APK propre (standalone)", "Bibliothèque du Hub (données)", "APK unique (le Hub)" };

        DropdownField m_Delivery;
        Label m_Info;
        readonly Dictionary<XpPlatform, Toggle> m_Targets = new();
        VisualElement m_SupportLines;
        Button m_Publish;
        Label m_OwnBuildsNote;
        bool m_Updating;
        ExperienceDefinition m_Xp;
        Action<string> m_Say;

        public void Build(VisualElement root, Action<string> say)
        {
            m_Say = say;

            root.Add(Title("Mode de livraison"));
            var deliveryRow = Row();
            m_Delivery = new DropdownField("Livraison", new List<string>(k_DeliveryLabels), 0)
            {
                tooltip = "APK propre : l'XP se builde seule. Bibliothèque du Hub : scène et assets publiés en données, " +
                          "son code part dans le Hub. APK unique : cette fiche est le Hub.",
            };
            m_Delivery.RegisterValueChangedCallback(e =>
            {
                if (m_Updating) return;
                var xp = Selected();
                if (xp == null) return;
                var index = Array.IndexOf(k_DeliveryLabels, e.newValue);
                Say(XpBuild.SetDelivery(xp.Id, ((XpDelivery)index).ToString()));
                Show(xp);
                root.panel?.visualTree.Q<ListView>("xp-list")?.RefreshItems();
            });
            deliveryRow.Add(m_Delivery);
            root.Add(deliveryRow);
            m_Info = new Label();
            m_Info.AddToClassList("xp-build-info");
            root.Add(m_Info);

            root.Add(Title("Supports visés"));
            var targets = Row();
            foreach (var p in PlatformSupport.Each)
            {
                var platform = p;
                var t = new Toggle { text = PlatformSupport.Label(p), style = { marginRight = 24 }, tooltip = "Support visé par l'XP : publiée en données et buildable pour ce support." };
                t.RegisterValueChangedCallback(e =>
                {
                    if (m_Updating) return;
                    var xp = Selected();
                    if (xp == null) return;
                    var set = XpModules.TargetPlatforms(xp);
                    set = e.newValue ? set | platform : set & ~platform;
                    Say(XpCli.SetPlatforms(xp.Id, set.ToString()));
                    Show(xp);
                });
                m_Targets[p] = t;
                targets.Add(t);
            }
            root.Add(targets);
            m_SupportLines = new VisualElement();
            root.Add(m_SupportLines);
            var publish = Row();
            m_Publish = new Button(() =>
            {
                var id = XpManagerWindow.SelectedId;
                if (string.IsNullOrEmpty(id)) return;
                Say(XpDataPublisher.PublishEverywhere(id));
            }) { text = "Publier sur tous ses supports", tooltip = "Une publication par support visé, même numéro de données ; la cible change entre deux et revient à la fin. Suivi : page Hubs." };
            publish.Add(m_Publish);
            root.Add(publish);
            root.Add(Note("Les Hubs, toutes les XP en données et la file de publication : page Hubs."));

            root.Add(Title("Builds PC et navigateur"));
            m_OwnBuildsNote = Note("");
            root.Add(m_OwnBuildsNote);
            var pc = Row();
            pc.Add(Action("Build PC", "PC", XpBuild.BuildDesktop, "Exe Windows : panneaux à plat, caméra orbite, clic. Ne consomme pas de version ; revient à la cible de départ."));
            pc.Add(new Button(() => { if (m_Xp != null) Say(XpBuild.PlayDesktop(m_Xp.Id)); })
                { text = "Tester sur écran dans l'Editor", tooltip = "Variante écran en Play, sans changer de cible ni builder." });
            pc.Add(new Button(() =>
            {
                var exe = m_Xp != null ? XpBuild.LastDesktop(m_Xp.Id) : "";
                if (string.IsNullOrEmpty(exe)) Say("ERREUR aucun build PC : builder d'abord.");
                else EditorUtility.RevealInFinder(exe);
            }) { text = "Dossier du build PC" });
            root.Add(pc);
            var web = Row();
            web.Add(Action("Build web", "web", XpBuild.BuildWebGL, "WebGL : même chose dans un navigateur. Ne consomme pas de version ; revient à la cible de départ."));
            web.Add(new Button(() => { if (m_Xp != null) Say(XpWebServer.Open(m_Xp.Id)); })
                { text = "Ouvrir dans le navigateur", tooltip = $"Serveur web local (http://localhost:{XpWebServer.DefaultPort}/) sur le dernier build web." });
            web.Add(new Button(() => Say(XpWebServer.Stop())) { text = "Arrêter le serveur web" });
            web.Add(new Button(() =>
            {
                var folder = m_Xp != null ? XpBuild.LastWebGL(m_Xp.Id) : "";
                if (string.IsNullOrEmpty(folder)) Say("ERREUR aucun build web : builder d'abord.");
                else EditorUtility.RevealInFinder(Path.Combine(folder, "index.html"));
            }) { text = "Dossier du build web" });
            root.Add(web);
        }

        Button Action(string text, string label, Func<string, string> build, string tooltip) =>
            new(() =>
            {
                var id = XpManagerWindow.SelectedId;
                if (string.IsNullOrEmpty(id)) return;
                Say($"Build {label} de {id} en cours (peut basculer la cible, long)…");
                EditorApplication.delayCall += () => { Say(build(id)); Show(XpCatalog.Find(id)); };
            }) { text = text, tooltip = tooltip };

        public void Show(ExperienceDefinition xp)
        {
            m_Xp = xp;
            if (m_Info == null)
                return;
            m_SupportLines.Clear();
            if (xp == null)
            {
                m_Info.text = "";
                return;
            }
            var studio = xp.StudioRead();
            m_Updating = true;
            m_Delivery.SetValueWithoutNotify(k_DeliveryLabels[(int)studio.Delivery]);
            m_Delivery.SetEnabled(xp.Studio() != null);
            var targets = XpModules.TargetPlatforms(xp);
            foreach (var kv in m_Targets)
            {
                kv.Value.SetValueWithoutNotify((targets & kv.Key) != 0);
                kv.Value.SetEnabled(xp.Studio() != null);
            }
            m_Updating = false;

            m_Info.text = studio.Delivery switch
            {
                XpDelivery.Data => $"En données dans la bibliothèque du Hub : scène et assets publiés à part, son code part dans le Hub (dernière publication d{studio.DataVersion}).",
                XpDelivery.Host => $"C'est un Hub : il lit la bibliothèque sur {studio.DataUrl}. Ses builds casque / PC / web : page Hubs ou ci-dessous.",
                _ => "Son propre APK (page Casques), et ses propres builds PC / web ci-dessous.",
            };
            foreach (var line in XpSupports.Of(xp))
            {
                var l = new Label(XpSupports.Describe(line));
                l.AddToClassList("xp-check");
                l.AddToClassList(!line.Targeted ? "xp-check-ok"
                    : line.Level == SupportLevel.Unsupported ? "xp-check-block"
                    : line.Level == SupportLevel.Degraded || (line.Published != null && !line.PublishedUpToDate) ? "xp-check-warn" : "xp-check-ok");
                m_SupportLines.Add(l);
            }
            m_Publish.SetEnabled(studio.Delivery == XpDelivery.Data && !XpDataPublishQueue.Active);
            m_OwnBuildsNote.text = studio.Delivery switch
            {
                XpDelivery.Data => "L'XP seule, sans Hub (pour la tester) : dans le Hub, elle arrive par la publication.",
                XpDelivery.Host => "Les builds du Hub lui-même (aussi sur la page Hubs). Chaque build bascule la cible si besoin (réimport, long) et y revient.",
                _ => "Chaque build bascule la cible si besoin (réimport, long) et y revient.",
            };
        }

        ExperienceDefinition Selected() => XpCatalog.Find(XpManagerWindow.SelectedId);

        void Say(string message) => m_Say?.Invoke(message);

        static VisualElement Row()
        {
            var row = new VisualElement();
            row.AddToClassList("xp-row");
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
