using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Platform.Meta
{
    /// <summary>Casque Meta Quest : demande USE_SCENE au démarrage (étape « permissions »). Pas d'étape propre.</summary>
    public sealed class MetaPlatformModule : IMRModule
    {
        public const string ModuleId = "Platform.Meta";

        public string Id => ModuleId;

        /// <summary>Module du Quest pour toute XP lancée sur un Quest, même si sa fiche ne le liste pas.</summary>
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void RegisterPlatform() =>
            PlatformModules.Register(ModuleId, IsMetaRuntime, () => new MetaPlatformModule());

        /// <summary>Runtime OpenXR du casque : celui de Meta (« Oculus »).</summary>
        public static bool IsMetaRuntime()
        {
            if (UnityEngine.Application.isEditor) return false;
            var name = UnityEngine.XR.OpenXR.OpenXRRuntime.name ?? "";
            return name.IndexOf("oculus", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("meta", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public void Install(MRContext ctx, ICollection<IStartupStep> steps)
        {
            if (ctx.TryGet<RequiredPermissions>(out var permissions)) permissions.Add(MetaScene.ScenePermission);
        }
    }
}
