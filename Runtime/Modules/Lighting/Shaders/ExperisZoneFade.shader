// Fullscreen companion of ExperisZoneFadeFeature: erases whatever stands outside the zoomed zone of the Experis
// board, without touching a single material of the site.
//
// The source texture of the blit is the camera depth. Each pixel is turned back into a world position, then into
// board space, and kept or faded by its distance to the centre of the board (the focused zone) in the metric of the
// board's own rectangle. The result is written as a multiply on both colour and alpha:
//   dst.rgb *= k   and   dst.a *= k
// so a faded pixel ends up black AND transparent. On Quest the compositor shows the passthrough wherever the alpha
// is zero, which is what makes the far part of the site actually leave the room; keeping the colour premultiplied
// avoids the grey ghost an alpha-only fade would leave behind.
Shader "MRKit/ExperisZoneFade"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        // Runs before the transparents (UI, labels, hands): they are drawn after the fade and never cut by it. The
        // depth of an erased pixel becomes the real room's (Kit environment depth), so an invisible tree no longer
        // hides the UI drawn behind it while the real hand still does.
        ZWrite On ZTest Always Cull Off
        Blend Zero SrcColor, Zero SrcAlpha

        Pass
        {
            Name "ExperisZoneFade"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            // Vert, Varyings and _BlitTexture (here: the camera depth) come from the blit library, which is what
            // makes the fullscreen triangle work under single-pass instanced stereo. Full precision: _BlitTexture
            // is a depth buffer, and a half would band the reconstructed positions.
            #define USE_FULL_PRECISION_BLIT_TEXTURE
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            // The real room's depth (hands included), the same the Kit's occlusion writes.
            #include "Packages/com.evaveo.mrkit/Runtime/Modules/Occlusion/Resources/SandboxEnvDepthCore.hlsl"

            // Set by ExperisBoard, shared with GodMode/ExperisSiteClip: world -> board, the half size of the board
            // (xy) and the slab of board-space height the fade applies to (zw), and where the fade starts.
            float4x4 _ExperisClipWorldToBoard;
            float4 _ExperisClipHalfSize;
            float _ExperisClipFade;

            #if UNITY_REVERSED_Z
                #define EXPERIS_FAR_DEPTH 0.0
            #else
                #define EXPERIS_FAR_DEPTH 1.0
            #endif

            // Fade of one depth sample: 0 = kept, 1 = erased, -1 = not the site (outside the slab), -2 = no depth.
            float FadeAt(float2 uv, out float depth)
            {
                depth = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uv).r;
                #if UNITY_REVERSED_Z
                    if (depth <= 0)
                        return -2;
                #else
                    if (depth >= 1)
                        return -2;
                #endif
                float3 positionWS = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
                float3 p = mul(_ExperisClipWorldToBoard, float4(positionWS, 1)).xyz;
                // Only the slab the site occupies above the table: a panel or a hand floating over the far edge of
                // the board is not part of the site and must not be erased with it.
                if (p.y < _ExperisClipHalfSize.z || p.y > _ExperisClipHalfSize.w)
                    return -1;
                float2 q = abs(p.xz) / _ExperisClipHalfSize.xy;
                float d = max(q.x, q.y);   // 0 at the focused zone, 1 at the edge of the board.
                return saturate((d - _ExperisClipFade) / max(1e-4, 1 - _ExperisClipFade));
            }

            half4 Frag(Varyings input, out float outDepth : SV_Depth) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float depth;
                float fade = FadeAt(input.texcoord, depth);
                outDepth = depth;   // Untouched unless the pixel is erased below.
                if (_ExperisClipHalfSize.x <= 0)
                    return half4(1, 1, 1, 1);

                // The depth read here is resolved (one sample per pixel) while the colour is multisampled: on the
                // silhouette of a building or a leaf the colour still holds part of the site where the depth already
                // says "background", which left a thin outline of the erased site. The strongest fade of the 3x3
                // neighbourhood covers those edge pixels.
                float2 texel = _ScreenSize.zw;
                [unroll] for (int y = -1; y <= 1; y++)
                {
                    [unroll] for (int x = -1; x <= 1; x++)
                    {
                        if (x == 0 && y == 0)
                            continue;
                        float unused;
                        fade = max(fade, FadeAt(input.texcoord + float2(x, y) * texel, unused));
                    }
                }
                // No depth here nor around: on the headset the room shows through such pixels (alpha 0) and the UI
                // is drawn after this pass, so the only colour they can hold is the fringe of an alpha-tested leaf
                // (alpha to coverage under MSAA colours samples the depth pre-pass clipped away): the green dust that
                // stayed over the erased site. Erased too, it is nothing anyway.
                if (fade <= -2)
                    return half4(0, 0, 0, 0);
                if (fade < 0)
                    return half4(1, 1, 1, 1);

                half k = (half)(1 - fade);
                if (k < 0.5h)
                {
                    // Mostly gone: what shows there now is the real room (alpha 0 = passthrough), so the depth becomes
                    // the room's, not the far plane. Pushing it to the far plane also erased the real HAND standing
                    // over the board (its depth reconstructs inside the site's slab too): the UI drawn afterwards was
                    // no longer hidden by the hand. The far plane only where the sensor has no data.
                    float3 camera = GetCameraPositionWS();
                    float3 positionWS = ComputeWorldSpacePosition(input.texcoord, depth, UNITY_MATRIX_I_VP);
                    float3 dir = normalize(positionWS - camera);
                    float real;
                    outDepth = EnvironmentDeviceDepth(camera, dir, unity_StereoEyeIndex, real) ? real : EXPERIS_FAR_DEPTH;
                }
                return half4(k, k, k, k);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
