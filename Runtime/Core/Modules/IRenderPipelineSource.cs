using UnityEngine.Rendering;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>Config de module qui impose un pipeline de rendu à l'XP (le build le pose le temps de construire).</summary>
    public interface IRenderPipelineSource
    {
        RenderPipelineAsset RenderPipeline { get; }
    }
}
