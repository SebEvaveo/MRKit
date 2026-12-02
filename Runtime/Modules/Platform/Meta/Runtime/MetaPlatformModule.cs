using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Platform.Meta
{
    /// <summary>Casque Meta Quest : demande USE_SCENE au démarrage (étape « permissions »). Pas d'étape propre.</summary>
    public sealed class MetaPlatformModule : IMRModule
    {
        public const string ModuleId = "Platform.Meta";

        public string Id => ModuleId;

        public void Install(MRContext ctx, ICollection<IStartupStep> steps)
        {
            if (ctx.TryGet<RequiredPermissions>(out var permissions)) permissions.Add(MetaScene.ScenePermission);
        }
    }
}
