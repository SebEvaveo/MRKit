using System.Collections.Generic;
using System.IO;
using System.Linq;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using Evaveo.MRKit.Flow;
using UnityEngine;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Ce que le Gestionnaire d'XP montre par support (multi-support étape 6, 2026-12-09) : visé ou non, jouable, dernière
    /// publication en données (version, date, code inchangé depuis), dernier build ; et pour les Hubs (fiches « APK
    /// unique ») les XP qu'ils proposent sur chaque support. Lecture seule : les actions restent dans <c>XpCli</c> /
    /// <c>XpBuild</c> / <c>XpDataPublisher</c>.
    /// </summary>
    public static class XpSupports
    {
        public sealed class Line
        {
            public XpPlatform Platform;
            public bool Targeted;
            public SupportLevel Level;
            public string Note;
            public XpDataEntry Published;
            /// <summary>Le code dont dépend l'XP n'a pas changé depuis cette publication.</summary>
            public bool PublishedUpToDate;
            public string LastBuild;
            /// <summary>Faux pour un Hub (fiche « APK unique ») : il n'est jamais publié en données.</summary>
            public bool Data = true;
        }

        /// <summary>Entrée publiée de <paramref name="id"/> pour <paramref name="platform"/> (null si jamais publiée).</summary>
        public static XpDataEntry PublishedEntry(string id, XpPlatform platform) =>
            PublishedEntry(XpDataPublisher.OutputRoot, id, platform);

        public static XpDataEntry PublishedEntry(string root, string id, XpPlatform platform)
        {
            var path = Path.Combine(root, XpDataPublisher.TargetOf(platform).ToString(), XpData.ManifestFile);
            if (!File.Exists(path)) return null;
            try
            {
                return JsonUtility.FromJson<XpDataManifest>(File.ReadAllText(path))?.xps.FirstOrDefault(x => x != null && x.id == id);
            }
            catch (System.ArgumentException)
            {
                return null;
            }
        }

        public static List<Line> Of(ExperienceDefinition def)
        {
            var lines = new List<Line>();
            if (def == null) return lines;
            var targets = XpModules.TargetPlatforms(def);
            var supports = XpModules.Supports(def);
            var stamp = XpDataPublisher.CodeStamp(def.Id);
            foreach (var p in PlatformSupport.Each)
            {
                var s = supports.Where(m => m.Platform == p).ToList();
                var level = s.Any(m => m.Level == SupportLevel.Unsupported) ? SupportLevel.Unsupported
                    : s.Any(m => m.Level == SupportLevel.Degraded) ? SupportLevel.Degraded : SupportLevel.Full;
                var published = PublishedEntry(def.Id, p);
                lines.Add(new Line
                {
                    Platform = p,
                    Targeted = (targets & p) != 0,
                    Level = level,
                    Note = string.Join(", ", s.Where(m => m.Level != SupportLevel.Full).Select(m => m.ModuleId)),
                    Published = published,
                    PublishedUpToDate = published != null && published.stamp == stamp,
                    LastBuild = LastBuild(def.Id, p),
                    Data = def.StudioRead()?.Delivery != XpDelivery.Host,
                });
            }
            return lines;
        }

        static string LastBuild(string id, XpPlatform p)
        {
            var path = p switch
            {
                XpPlatform.Headset => XpBuild.LastApk(id),
                XpPlatform.Desktop => XpBuild.LastDesktop(id),
                XpPlatform.Web => XpBuild.LastWebGL(id),
                XpPlatform.Phone => XpBuild.LastPhone(id),
                _ => "",
            };
            if (string.IsNullOrEmpty(path)) return "";
            var name = p == XpPlatform.Web ? Path.GetFileName(path) : Path.GetFileName(Path.GetDirectoryName(path)) + "/" + Path.GetFileName(path);
            var date = p == XpPlatform.Web ? Directory.GetLastWriteTime(path) : File.GetLastWriteTime(path);
            return $"{name}, {date:yyyy-MM-dd HH:mm}";
        }

        /// <summary>Une ligne lisible par support (« PC : visé, jouable — publié d3 le …, à jour — build … »).</summary>
        public static string Describe(Line l)
        {
            var state = !l.Targeted ? "non visé"
                : l.Level == SupportLevel.Unsupported ? $"injouable ({l.Note})"
                : l.Level == SupportLevel.Degraded ? $"jouable, dégradé ({l.Note})" : "jouable";
            var data = !l.Data ? "Hub" : l.Published == null ? "jamais publié"
                : $"publié d{l.Published.version} le {l.Published.published}{(l.PublishedUpToDate ? "" : ", code changé depuis : republier")}";
            var build = string.IsNullOrEmpty(l.LastBuild) ? "" : $" — build {l.LastBuild}";
            return $"{PlatformSupport.Label(l.Platform)} : {state} — {data}{build}";
        }

        /// <summary>Fiches « APK unique » (les Hubs).</summary>
        public static List<ExperienceDefinition> Hubs() => XpDataPublisher.AllXps()
            .Where(d => d != null && d.StudioRead() is { } s && s.Delivery == XpDelivery.Host).ToList();

        /// <summary>XP en données qui visent <paramref name="p"/> : ce qu'un Hub de ce support peut proposer.</summary>
        public static List<string> OfferedOn(XpPlatform p) => XpDataPublisher.DataXps()
            .Where(d => (XpModules.TargetPlatforms(d) & p) != 0).Select(d => d.Id).OrderBy(i => i).ToList();
    }
}
