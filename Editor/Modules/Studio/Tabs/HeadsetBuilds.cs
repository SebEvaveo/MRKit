using System;
using System.IO;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Case « casque » d'un tableau de builds : une ligne par marque (Quest, PICO), car chacune a son APK. Dernier APK,
    /// « Builder » (par la file, <see cref="XpBuild.BuildFor"/> : la fiche garde son casque), « Installer » (chaque
    /// casque branché reçoit l'APK de sa marque). PICO demande le module Platform.Pico : sans lui, la ligne le dit.
    /// </summary>
    static class HeadsetBuilds
    {
        static readonly XrHeadset[] k_All = { XrHeadset.Quest, XrHeadset.Pico };

        public static VisualElement Cell(ExperienceDefinition def, bool enabled, Action<string> say, Action refresh)
        {
            var box = new VisualElement();
            foreach (var headset in k_All)
            {
                var h = headset;
                var row = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
                row.Add(new Label(h == XrHeadset.Pico ? "PICO" : "Quest") { style = { width = 50, unityFontStyleAndWeight = FontStyle.Bold } });
                var apk = XpBuild.LastApk(def.Id, h);
                var problem = XpBuild.HeadsetProblem(def, h);
                var text = problem ?? (string.IsNullOrEmpty(apk) ? "aucun APK" : $"{Path.GetFileName(apk)}, {File.GetLastWriteTime(apk):yyyy-MM-dd HH:mm}");
                row.Add(new Label(text)
                {
                    tooltip = problem != null ? "Ajouter le module Platform.Pico (page Modules) pour un APK PICO." : apk,
                    style =
                    {
                        flexGrow = 1, flexShrink = 1, overflow = Overflow.Hidden, textOverflow = TextOverflow.Ellipsis, unityTextAlign = TextAnchor.MiddleLeft,
                        color = problem != null || string.IsNullOrEmpty(apk) ? new Color(0.55f, 0.57f, 0.63f) : new Color(0.87f, 0.88f, 0.91f),
                    },
                });
                var build = new Button(() =>
                {
                    say(XpDataPublishQueue.BeginJobs($"APK {h} de {def.Id}",
                        new (XpDataPublishQueue.JobKind, string, XpPlatform, XrHeadset?)[] { (XpDataPublishQueue.JobKind.Build, def.Id, XpPlatform.Headset, h) }));
                    refresh();
                }) { text = "Builder", tooltip = $"APK {h} (options VR / IL2CPP de la page Builds). La fiche garde son casque." };
                build.SetEnabled(enabled && problem == null);
                row.Add(build);
                box.Add(row);
            }
            var any = !string.IsNullOrEmpty(XpBuild.LastApk(def.Id, XrHeadset.Quest)) || !string.IsNullOrEmpty(XpBuild.LastApk(def.Id, XrHeadset.Pico));
            var installAll = new Button(() => say(XpBuild.Install(def.Id)))
                { text = "Installer sur les casques branchés", tooltip = "Chaque casque coché reçoit le dernier APK de sa marque (Quest ou PICO).", style = { alignSelf = Align.FlexStart } };
            installAll.SetEnabled(any);
            box.Add(installAll);
            return box;
        }
    }
}
