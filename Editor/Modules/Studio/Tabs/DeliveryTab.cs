using System;
using System.Collections.Generic;
using System.IO;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Haut de la page « Builds » de l'XP sélectionnée : comment elle est livrée, puis un tableau, une ligne par
    /// support (casque, PC, web) : visé ou non, jouable / dégradé / injouable, données publiées (en bibliothèque du Hub)
    /// avec « Publier », dernier build avec « Builder » et le geste qui suit (installer, tester, ouvrir, dossier).
    /// Publications et builds passent par la file (<see cref="XpDataPublishQueue"/>), qui bascule la cible si besoin
    /// et y revient. Le détail de l'APK casque (options, casques branchés, vérifications, historique) suit sur la page.
    /// Les Hubs et toutes les XP en données : espace « Hubs et publication » de la fenêtre.
    /// </summary>
    public sealed class DeliveryTab : IXpTab
    {
        static readonly string[] k_DeliveryLabels = { "Son propre APK", "Dans la bibliothèque du Hub (données)", "C'est le Hub (APK unique)" };
        static readonly Color k_Ok = new(0.45f, 0.78f, 0.45f), k_Warn = new(0.95f, 0.72f, 0.3f), k_Bad = new(0.92f, 0.4f, 0.4f),
            k_Dim = new(0.55f, 0.57f, 0.63f), k_Text = new(0.87f, 0.88f, 0.91f);

        DropdownField m_Delivery;
        Label m_Info;
        VisualElement m_Table;
        bool m_Updating;
        ExperienceDefinition m_Xp;
        Action<string> m_Say;

        public void Build(VisualElement root, Action<string> say)
        {
            m_Say = say;
            root.Add(Title("Livraison et supports"));
            var row = new VisualElement();
            row.AddToClassList("xp-row");
            m_Delivery = new DropdownField("Livraison", new List<string>(k_DeliveryLabels), 0) { style = { minWidth = 420 } };
            m_Delivery.RegisterValueChangedCallback(e =>
            {
                if (m_Updating || m_Xp == null) return;
                Say(XpBuild.SetDelivery(m_Xp.Id, ((XpDelivery)Array.IndexOf(k_DeliveryLabels, e.newValue)).ToString()));
                Show(m_Xp);
                root.panel?.visualTree.Q<ListView>("xp-list")?.RefreshItems();
            });
            row.Add(m_Delivery);
            root.Add(row);
            m_Info = new Label { style = { whiteSpace = WhiteSpace.Normal, opacity = 0.75f, marginBottom = 6 } };
            root.Add(m_Info);
            m_Table = new VisualElement();
            root.Add(m_Table);
        }

        public void Show(ExperienceDefinition xp)
        {
            m_Xp = xp;
            if (m_Table == null) return;
            m_Table.Clear();
            if (xp == null) { m_Info.text = "Sélectionner une XP."; return; }
            var studio = xp.StudioRead();
            m_Updating = true;
            m_Delivery.SetValueWithoutNotify(k_DeliveryLabels[(int)studio.Delivery]);
            m_Updating = false;
            m_Delivery.SetEnabled(xp.Studio() != null);
            var data = studio.Delivery == XpDelivery.Data;
            m_Info.text = studio.Delivery switch
            {
                XpDelivery.Data => "Scène et assets publiés à part, ouverts depuis le Hub ; son code part dans le Hub. « Builder » fait l'XP seule, pour la tester sans Hub.",
                XpDelivery.Host => $"Ce Hub lit la bibliothèque sur {studio.DataUrl}. Tous les Hubs et les XP publiées : espace « Hubs et publication » en haut de la fenêtre.",
                _ => "L'XP se builde seule, un build par support.",
            };

            var busy = XpDataPublishQueue.Active;
            m_Table.Add(Header(data));
            foreach (var line in XpSupports.Of(xp))
                m_Table.Add(Line(xp, line, data, busy));
            if (busy)
                m_Table.Add(new Label("Un travail est en cours dans la file : suivi dans l'espace « Hubs et publication ».") { style = { color = k_Warn, marginTop = 4 } });
        }

        static VisualElement Header(bool data)
        {
            var h = Cells();
            h.Add(Cell("Support", 90, true));
            h.Add(Cell("Visé", 50, true));
            h.Add(Cell("État", 260, true));
            if (data) h.Add(Cell("Données (bibliothèque du Hub)", 320, true));
            h.Add(Cell("Dernier build (casque : un APK par marque)", 360, true));
            return h;
        }

        VisualElement Line(ExperienceDefinition xp, XpSupports.Line l, bool data, bool busy)
        {
            var r = Cells();
            r.style.borderTopWidth = 1;
            r.style.borderTopColor = new Color(1, 1, 1, 0.06f);
            r.Add(Cell(PlatformSupport.Label(l.Platform), 90, true));

            var platform = l.Platform;
            var target = new Toggle { value = l.Targeted, style = { width = 50 }, tooltip = "Support visé par l'XP." };
            target.SetEnabled(xp.Studio() != null);
            target.RegisterValueChangedCallback(e =>
            {
                var set = XpModules.TargetPlatforms(xp);
                Say(XpCli.SetPlatforms(xp.Id, (e.newValue ? set | platform : set & ~platform).ToString()));
                Show(xp);
            });
            r.Add(target);

            var (stateText, stateColor) = !l.Targeted ? ("non visé", k_Dim)
                : l.Level == SupportLevel.Unsupported ? ($"injouable : {l.Note}", k_Bad)
                : l.Level == SupportLevel.Degraded ? ($"jouable, dégradé : {l.Note}", k_Warn) : ("jouable", k_Ok);
            var state = Cell(stateText, 260);
            state.style.color = stateColor;
            state.tooltip = stateText;
            r.Add(state);

            var playable = l.Targeted && l.Level != SupportLevel.Unsupported;
            if (data)
            {
                var box = Box(320);
                var (text, color) = l.Published == null ? ("jamais publiée", k_Dim)
                    : l.PublishedUpToDate ? ($"✔ d{l.Published.version}, {l.Published.published}", k_Ok)
                    : ($"⚠ d{l.Published.version} : code changé, republier", k_Warn);
                box.Add(new Label(text) { style = { color = color, flexGrow = 1, flexShrink = 1, unityTextAlign = TextAnchor.MiddleLeft, overflow = Overflow.Hidden } });
                var publish = new Button(() => Queue("publication", XpDataPublishQueue.JobKind.Publish, xp.Id, platform)) { text = "Publier" };
                publish.SetEnabled(playable && !busy);
                box.Add(publish);
                r.Add(box);
            }

            if (platform == XpPlatform.Headset)
            {
                var headsets = HeadsetBuilds.Cell(xp, playable && !busy, Say, () => Show(xp));
                headsets.style.width = 520;
                r.Add(headsets);
                return r;
            }
            var build = Box(360);
            build.Add(new Label(string.IsNullOrEmpty(l.LastBuild) ? "aucun" : l.LastBuild)
                { style = { color = string.IsNullOrEmpty(l.LastBuild) ? k_Dim : k_Text, flexGrow = 1, flexShrink = 1, unityTextAlign = TextAnchor.MiddleLeft, overflow = Overflow.Hidden } });
            var builder = new Button(() => Queue("build", XpDataPublishQueue.JobKind.Build, xp.Id, platform))
            {
                text = "Builder",
                tooltip = platform == XpPlatform.Headset ? "APK avec les options plus bas (VR, IL2CPP rapide…)." : "Ne consomme pas de version ; la cible revient à celle de départ.",
            };
            builder.SetEnabled(playable && !busy);
            build.Add(builder);
            r.Add(build);
            r.Add(Extra(xp, platform));
            return r;
        }

        /// <summary>Le geste qui suit un build : installer l'APK, tester sur écran, ouvrir le build web.</summary>
        VisualElement Extra(ExperienceDefinition xp, XpPlatform p)
        {
            var box = Box(0);
            switch (p)
            {
                case XpPlatform.Desktop:
                    box.Add(new Button(() => Say(XpBuild.PlayDesktop(xp.Id))) { text = "Tester sur écran", tooltip = "En Play dans l'Editor, sans builder." });
                    box.Add(Reveal(() => XpBuild.LastDesktop(xp.Id)));
                    break;
                case XpPlatform.Phone:
                    box.Add(new Button(() => Say(XpBuild.PlayPhone(xp.Id))) { text = "Tester dans l'Editor", tooltip = "Shell téléphone en Play (sans caméra AR sur PC)." });
                    box.Add(Reveal(() => XpBuild.LastPhone(xp.Id)));
                    break;
                case XpPlatform.Web:
                    box.Add(new Button(() => Say(XpWebServer.Open(xp.Id))) { text = "Ouvrir", tooltip = $"Serveur local http://localhost:{XpWebServer.DefaultPort}/ sur le dernier build web." });
                    box.Add(Reveal(() =>
                    {
                        var f = XpBuild.LastWebGL(xp.Id);
                        return string.IsNullOrEmpty(f) ? f : Path.Combine(f, "index.html");
                    }));
                    break;
            }
            return box;
        }

        Button Reveal(Func<string> path) => new(() =>
        {
            var p = path();
            if (string.IsNullOrEmpty(p)) Say("ERREUR aucun build : builder d'abord.");
            else EditorUtility.RevealInFinder(p);
        }) { text = "Dossier" };

        void Queue(string what, XpDataPublishQueue.JobKind kind, string id, XpPlatform p)
        {
            Say(XpDataPublishQueue.BeginJobs($"{what} {PlatformSupport.Label(p)} de {id}", new[] { (kind, id, p) }));
            Show(XpCatalog.Find(id));
        }

        void Say(string message) => m_Say?.Invoke(message);

        static VisualElement Cells() =>
            new() { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, minHeight = 26, paddingTop = 2, paddingBottom = 2 } };

        static VisualElement Box(float width)
        {
            var b = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, paddingRight = 8 } };
            if (width > 0) b.style.width = width;
            return b;
        }

        static Label Cell(string text, float width, bool bold = false) => new(text)
        {
            style =
            {
                width = width, unityTextAlign = TextAnchor.MiddleLeft, overflow = Overflow.Hidden, textOverflow = TextOverflow.Ellipsis,
                unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal, paddingRight = 8,
            },
        };

        static Label Title(string text)
        {
            var l = new Label(text);
            l.AddToClassList("xp-title");
            return l;
        }
    }
}
