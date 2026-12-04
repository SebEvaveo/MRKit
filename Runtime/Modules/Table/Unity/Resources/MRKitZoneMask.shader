// Draws a zone's shape into BoardZoneMask's mask, seen from above (Kit, Table module). Drawn several times, shifted
// around the shape (BlendOp Max): the mask is 1 over the shape and its margin. Clip shaders of an XP read it while
// zoomed (_GMZoneMaskOn, _GMZoneMask, _GMZoneWorldToMask): the board is cut along the zone instead of the window.
// Not a visual: nothing is drawn on screen, only into the mask.
Shader "Hidden/MRKit/ZoneMask"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            ZWrite Off
            ZTest Always
            Cull Off
            BlendOp Max
            Blend One One

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4x4 _GMZoneMaskMatrix;   // world -> mask clip space (with the ring's shift)
            float _GMZoneMaskValue;

            float4 vert(float4 positionOS : POSITION) : SV_POSITION
            {
                float4 p = mul(_GMZoneMaskMatrix, mul(UNITY_MATRIX_M, float4(positionOS.xyz, 1)));
            #if UNITY_UV_STARTS_AT_TOP
                p.y = -p.y;
            #endif
                return p;
            }

            half4 frag() : SV_Target
            {
                return _GMZoneMaskValue;
            }
            ENDHLSL
        }
    }
}
