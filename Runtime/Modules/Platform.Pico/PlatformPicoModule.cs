using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;
using Evaveo.MRKit.Permissions;
using Evaveo.MRKit.Table;

namespace Evaveo.MRKit.Platform.Pico
{
    /// <summary>
    /// Casque PICO (4 / 4 Ultra) : autorisation SPATIAL_DATA (étape « permissions ») et scan de pièce Scene Capture lu
    /// par <see cref="PicoRoomSource"/>, enregistrée dans <see cref="RoomSources"/> à la place des boîtes AR Foundation.
    /// </summary>
    public sealed class PlatformPicoModule : IMRModule
    {
        public const string ModuleId = "Platform.Pico";

        public string Id => ModuleId;

        public void Install(MRContext ctx, ICollection<IStartupStep> steps)
        {
            if (ctx.TryGet<RequiredPermissions>(out var permissions)) permissions.Add(PicoRoomSource.SpatialDataPermission);
            if (ctx.TryGet<MRHost>(out var host))
            {
                RoomSources.Register(host.Ensure<PicoRoomSource>());
                host.Ensure<PicoPassthrough>();
            }
        }
    }
}
