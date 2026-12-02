// Rig hand meshes (Packages/com.evaveo.mrkit/Runtime/Core/Rig/Materials/Passthrough.mat, HandsV2.mat): draw no colour, only depth, so the real hand
// seen in passthrough hides the virtual content behind it — exactly, on every surface, unlike the sensor depth (low
// resolution, pushed back 4 cm so the real table does not z-fight the board).
// The hand mesh has one sub-mesh and two materials, so it is drawn twice:
//  - Passthrough.mat, queue 1999: before the opaques (board, site, keys' sockets are later anyway);
//  - HandsV2.mat, queue 2501: after any fullscreen pass that rewrites the depth before the transparents (Experis zone
//    fade) and before every UI (UI Toolkit panels 3000, MRKey 3100): the hand hides the UI exactly like the board.
// The mesh must follow the real hand: no XRHandSkeletonPokeDisplacer on the rig (it pulls the visual hand back onto
// what it pokes, so the occlusion slid off the real finger on panels and keys only).
// The template's passthrough hand shaders were deleted with MRTabletopAssets, which left these materials on Unity's
// error shader (magenta shards around the hands on device).
Shader "MRKit/Rig/HandDepthOnly"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry-1" }

        Pass
        {
            ZWrite On ColorMask 0 Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }
}
