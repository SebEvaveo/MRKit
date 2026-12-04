using System;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Platform.Pico
{
    /// <summary>Réglages du module Platform.Pico (aucun pour l'instant : sa présence suffit ; réglages fins sur <see cref="PicoRoomSource"/>).</summary>
    [Serializable]
    public sealed class PlatformPicoConfig : ModuleConfig
    {
        public override string ModuleId => PlatformPicoModule.ModuleId;
        public override int CurrentVersion => 1;
        public override IMRModule CreateModule() => new PlatformPicoModule();
    }
}
