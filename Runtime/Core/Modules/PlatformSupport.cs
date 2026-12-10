using System;
using System.Collections.Generic;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>Support sur lequel une XP tourne (conception multi-support, docs/kit/multi-support.md).</summary>
    [Flags]
    public enum XpPlatform
    {
        None = 0,
        /// <summary>Casque (Android : Quest, Pico).</summary>
        Headset = 1,
        /// <summary>Navigateur (WebGL).</summary>
        Web = 2,
        /// <summary>PC (Windows standalone, souris / clavier).</summary>
        Desktop = 4,
        /// <summary>Téléphone Android en réalité augmentée (ARCore, tactile).</summary>
        Phone = 8,
        All = Headset | Web | Desktop | Phone,
    }

    /// <summary>Ce qu'un module attend de l'appareil. Un support en fournit un ensemble (<see cref="PlatformSupport.Provides"/>).</summary>
    [Flags]
    public enum Capability
    {
        None = 0,
        /// <summary>Rig XR suivi (tête, manettes, OpenXR).</summary>
        XrRig = 1 << 0,
        /// <summary>Scan de la pièce (plans, meubles, permission USE_SCENE).</summary>
        RoomScan = 1 << 1,
        /// <summary>Suivi des mains.</summary>
        HandTracking = 1 << 2,
        /// <summary>Profondeur d'environnement (occlusion).</summary>
        EnvironmentDepth = 1 << 3,
        /// <summary>Sockets UDP / TCP du réseau local (<c>LanLink</c>).</summary>
        LanNet = 1 << 4,
        /// <summary>Fichiers locaux en accès synchrone (cache, hors ligne).</summary>
        LocalFiles = 1 << 5,
        /// <summary>Plans horizontaux détectés par la caméra (AR Foundation : ARCore), sans scan de pièce.</summary>
        PlaneDetection = 1 << 6,
    }

    /// <summary>Verdict d'un module sur un support.</summary>
    public enum SupportLevel
    {
        /// <summary>Tout ce qu'il attend est fourni.</summary>
        Full,
        /// <summary>Il manque ce qu'il sait remplacer : il tourne avec son repli (ex. réseau → solo).</summary>
        Degraded,
        /// <summary>Il manque ce qu'il exige : l'XP n'est pas jouable sur ce support.</summary>
        Unsupported,
    }

    /// <summary>Verdict d'un module sur un support, avec les capacités manquantes.</summary>
    public readonly struct ModuleSupport
    {
        public readonly string ModuleId;
        public readonly XpPlatform Platform;
        public readonly SupportLevel Level;
        /// <summary>Capacités exigées et absentes (<see cref="SupportLevel.Unsupported"/>).</summary>
        public readonly Capability MissingRequired;
        /// <summary>Capacités remplacées par le repli (<see cref="SupportLevel.Degraded"/>).</summary>
        public readonly Capability Replaced;
        public readonly string FallbackNote;

        public ModuleSupport(string moduleId, XpPlatform platform, SupportLevel level, Capability missingRequired,
            Capability replaced, string fallbackNote)
        {
            ModuleId = moduleId;
            Platform = platform;
            Level = level;
            MissingRequired = missingRequired;
            Replaced = replaced;
            FallbackNote = fallbackNote;
        }

        public override string ToString() => Level switch
        {
            SupportLevel.Unsupported => $"{ModuleId} | {PlatformSupport.Label(Platform)} | exige {MissingRequired}",
            SupportLevel.Degraded => $"{ModuleId} | {PlatformSupport.Label(Platform)} | repli : " +
                                     (string.IsNullOrEmpty(FallbackNote) ? Replaced.ToString() : FallbackNote),
            _ => $"{ModuleId} | {PlatformSupport.Label(Platform)} | ok",
        };
    }

    /// <summary>
    /// Ce que chaque support fournit et ce qu'un module y devient (Kit, 2026-12-09). Logique pure : le Doctor, le
    /// Gestionnaire et la publication décident par capacité, pas par <c>#if</c> ni <c>DesktopMode.Active</c> épars.
    /// </summary>
    public static class PlatformSupport
    {
        public static readonly XpPlatform[] Each = { XpPlatform.Headset, XpPlatform.Phone, XpPlatform.Desktop, XpPlatform.Web };   // téléphone après le casque : même cible Android, pas de bascule entre eux

        /// <summary>Capacités fournies par un support (un seul drapeau).</summary>
        public static Capability Provides(XpPlatform platform) => platform switch
        {
            XpPlatform.Headset => Capability.XrRig | Capability.RoomScan | Capability.HandTracking |
                                  Capability.EnvironmentDepth | Capability.LanNet | Capability.LocalFiles | Capability.PlaneDetection,
            XpPlatform.Desktop => Capability.LanNet | Capability.LocalFiles,
            XpPlatform.Web => Capability.None,
            XpPlatform.Phone => Capability.PlaneDetection | Capability.LanNet | Capability.LocalFiles,
            _ => throw new ArgumentException("un seul support attendu : " + platform, nameof(platform)),
        };

        public static string Label(XpPlatform platform) => platform switch
        {
            XpPlatform.Headset => "casque",
            XpPlatform.Desktop => "PC",
            XpPlatform.Web => "web",
            XpPlatform.Phone => "téléphone",
            _ => platform.ToString(),
        };

        /// <summary>
        /// Verdict d'un module : <paramref name="requires"/> manquant = non jouable ; <paramref name="degrades"/>
        /// manquant = repli. Une capacité dans les deux compte comme exigée.
        /// </summary>
        public static ModuleSupport Check(string moduleId, Capability requires, Capability degrades, string fallbackNote,
            XpPlatform platform)
        {
            var provided = Provides(platform);
            var missingRequired = requires & ~provided;
            if (missingRequired != Capability.None)
                return new ModuleSupport(moduleId, platform, SupportLevel.Unsupported, missingRequired, Capability.None, fallbackNote);
            var replaced = degrades & ~requires & ~provided;
            return replaced != Capability.None
                ? new ModuleSupport(moduleId, platform, SupportLevel.Degraded, Capability.None, replaced, fallbackNote)
                : new ModuleSupport(moduleId, platform, SupportLevel.Full, Capability.None, Capability.None, fallbackNote);
        }

        public static ModuleSupport Check(ModuleDescriptor d, XpPlatform platform) =>
            Check(d.Id, d.Requires, d.Degrades, d.FallbackNote, platform);

        /// <summary>Supports où tous les modules donnés sont jouables (pleinement ou en repli).</summary>
        public static XpPlatform Playable(IEnumerable<ModuleDescriptor> modules)
        {
            var result = XpPlatform.None;
            foreach (var p in Each)
            {
                var ok = true;
                foreach (var d in modules)
                    if (d != null && Check(d, p).Level == SupportLevel.Unsupported) { ok = false; break; }
                if (ok) result |= p;
            }
            return result;
        }
    }
}
