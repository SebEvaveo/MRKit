using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Erases the Experis site outside the zoomed zone, in screen space, after everything is drawn.
/// <para>
/// The other way of doing this (<c>ExperisBoard</c> in <c>Materials</c> mode) puts every opaque material of the site
/// on <c>GodMode/ExperisSiteClip</c>, which cuts the site per pixel but costs the authored look: the clip shader is a
/// simple lit, so normal maps, specular and everything the ArtLook materials carry are gone while the zoom is on.
/// This pass leaves the materials alone: it reads the depth, turns each pixel back into a world position, and
/// multiplies the colour <b>and the alpha</b> of the framebuffer down to zero past the fade distance. On the headset
/// an alpha of zero is what the compositor shows the passthrough through, so the far part of the site really leaves
/// the room instead of turning grey.
/// </para>
/// <para>
/// Costs: it needs the camera depth texture, which this project's URP asset does not ask for, so declaring it here
/// adds a depth pass on Quest. It is also screen space: anything standing in front of the faded area at a world
/// position inside the fade (the media panel, a hand) is erased with it, which is why the pass is bounded in height
/// as well (<c>_ExperisClipHalfSize.zw</c>, the site's slab above the table).
/// </para>
/// <para>Driven entirely by the globals <c>ExperisBoard</c> already sets; inert while <see cref="Enabled"/> is false.</para>
/// </summary>
public sealed class ExperisZoneFadeFeature : ScriptableRendererFeature
{
    /// <summary>Set by <c>ExperisBoard</c> while it is zoomed in screen-fade mode. Off: the pass is not recorded.</summary>
    public static bool Enabled;

    [Tooltip("Shader GodMode/ExperisZoneFade.")]
    [SerializeField]
    Shader m_Shader;

    [Tooltip("When the fade runs. Before transparents: UI, labels and hands are drawn after it and never cut, and the " +
             "erased pixels have their depth pushed back so nothing invisible occludes them.")]
    [SerializeField]
    RenderPassEvent m_Event = RenderPassEvent.BeforeRenderingTransparents;

    Material m_Material;
    ExperisZoneFadePass m_Pass;

    public override void Create()
    {
        if (m_Shader == null)
            return;
        if (m_Material == null)
            m_Material = CoreUtils.CreateEngineMaterial(m_Shader);
        m_Pass = new ExperisZoneFadePass(m_Material) { renderPassEvent = m_Event };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (!Enabled || m_Pass == null || m_Material == null)
            return;
        if (renderingData.cameraData.cameraType != CameraType.Game && renderingData.cameraData.cameraType != CameraType.SceneView)
            return;
        // The depth is the whole input of the effect: without it there is nothing to turn into a world position.
        m_Pass.ConfigureInput(ScriptableRenderPassInput.Depth);
        renderer.EnqueuePass(m_Pass);
    }

    protected override void Dispose(bool disposing)
    {
        CoreUtils.Destroy(m_Material);
        m_Material = null;
        m_Pass = null;
    }

    sealed class ExperisZoneFadePass : ScriptableRenderPass
    {
        class PassData
        {
            public Material Material;
            public TextureHandle Depth;
        }

        static readonly Vector4 k_FullScreen = new(1f, 1f, 0f, 0f);

        readonly Material m_Material;

        public ExperisZoneFadePass(Material material) => m_Material = material;

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();
            if (!resources.cameraDepthTexture.IsValid() || !resources.activeColorTexture.IsValid())
                return;

            using var builder = renderGraph.AddRasterRenderPass<PassData>("Experis Zone Fade", out var passData);
            // Every field is set here: the pass data comes from a pool and must never carry a handle from last frame.
            passData.Material = m_Material;
            passData.Depth = resources.cameraDepthTexture;

            builder.UseTexture(resources.cameraDepthTexture);
            builder.SetRenderAttachment(resources.activeColorTexture, 0);
            builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.Write);
            builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                Blitter.BlitTexture(context.cmd, data.Depth, k_FullScreen, data.Material, 0));
        }
    }
}
