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

        public const string HandTrackingPermission = "com.picovr.permission.HAND_TRACKING";

        public string Id => ModuleId;

        /// <summary>Module du casque PICO pour toute XP lancée sur un PICO, même si sa fiche ne le liste pas.</summary>
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void RegisterPlatform() =>
            PlatformModules.Register(ModuleId, IsPicoRuntime, () => new PlatformPicoModule());

        /// <summary>Runtime OpenXR du casque : celui de PICO.</summary>
        public static bool IsPicoRuntime() =>
            !UnityEngine.Application.isEditor &&
            (UnityEngine.XR.OpenXR.OpenXRRuntime.name ?? "").IndexOf("pico", System.StringComparison.OrdinalIgnoreCase) >= 0;

        public void Install(MRContext ctx, ICollection<IStartupStep> steps)
        {
            if (ctx.TryGet<RequiredPermissions>(out var permissions))
            {
                permissions.Add(PicoRoomSource.SpatialDataPermission);
                // Permission d'exécution sur PICO : sans elle, le suivi des mains ne remonte rien (déclarée par le
                // manifeste quand le build PICO coche le suivi des mains, mais jamais demandée par le SDK).
                permissions.Add(HandTrackingPermission);
            }
            if (ctx.TryGet<MRHost>(out var host))
            {
                RoomSources.Register(host.Ensure<PicoRoomSource>());
                host.Ensure<PicoPassthrough>();
                host.Ensure<PicoAimHands>();
                host.Ensure<PicoFloorOrigin>();
            }
        }
    }
}
