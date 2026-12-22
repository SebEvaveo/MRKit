// Flou derriere les panneaux (MRPanelBlur) : reduction de l'image deja rendue (avec la piece reelle si le casque la
// donne), puis flou « dual Kawase ». Passe 0 : image + piece ; 1 : reduction ; 2 : agrandissement.
Shader "MRKit/UI/Panel Blur"
{
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

    float _MRBlurOffset;

    half4 Tap(float2 uv) { return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, UnityStereoTransformScreenSpaceTex(uv), 0); }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off Blend Off

        Pass
        {
            Name "Compose"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment frag

            TEXTURE2D(_MRRoomTex); SAMPLER(sampler_MRRoomTex);
            float _MRRoomOn;
            float4x4 _MRRoomInvVP[2];        // ecran -> monde, un par oeil
            float4x4 _MRRoomWorldToCamera;   // x a droite, y en haut, z devant
            float4 _MRRoomIntrinsics;        // focale xy, centre zw, en fraction de l'image
            float4 _MRRoomParams;            // x distance supposee (m), y luminosite, z image retournee

            half3 Room(float2 uv)
            {
                float4x4 inv = _MRRoomInvVP[unity_StereoEyeIndex];
                float4 a = mul(inv, float4(uv * 2.0 - 1.0, -1.0, 1.0));
                float4 b = mul(inv, float4(uv * 2.0 - 1.0, 1.0, 1.0));
                a.xyz /= a.w;
                b.xyz /= b.w;
                float3 world = a.xyz + normalize(b.xyz - a.xyz) * _MRRoomParams.x;
                float3 c = mul(_MRRoomWorldToCamera, float4(world, 1.0)).xyz;
                float2 p = c.xy / max(c.z, 0.05) * _MRRoomIntrinsics.xy + _MRRoomIntrinsics.zw;
                if (_MRRoomParams.z > 0.5) p.y = 1.0 - p.y;
                return SAMPLE_TEXTURE2D_LOD(_MRRoomTex, sampler_MRRoomTex, saturate(p), 0).rgb * _MRRoomParams.y;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 t = _BlitTexture_TexelSize.xy;
                half4 c = 0.25 * (Tap(uv + t * float2(-1, -1)) + Tap(uv + t * float2(1, -1)) + Tap(uv + t * float2(-1, 1)) + Tap(uv + t * float2(1, 1)));
                // Sans image de la piece, l'alpha reste : le casque montre la vraie piece, nette, a travers.
                if (_MRRoomOn > 0.5) c = half4(c.rgb + Room(uv) * (1.0 - saturate(c.a)), 1.0);
                return c;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Down"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment frag
            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 h = _BlitTexture_TexelSize.xy * _MRBlurOffset;
                return (Tap(uv) * 4.0 + Tap(uv + float2(-h.x, -h.y)) + Tap(uv + float2(h.x, -h.y)) + Tap(uv + float2(-h.x, h.y)) + Tap(uv + h)) / 8.0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Up"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment frag
            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 h = _BlitTexture_TexelSize.xy * 0.5 * _MRBlurOffset;
                half4 c = Tap(uv + float2(-2.0 * h.x, 0)) + Tap(uv + float2(2.0 * h.x, 0)) + Tap(uv + float2(0, -2.0 * h.y)) + Tap(uv + float2(0, 2.0 * h.y));
                c += 2.0 * (Tap(uv + float2(-h.x, h.y)) + Tap(uv + h) + Tap(uv + float2(h.x, -h.y)) + Tap(uv - h));
                return c / 12.0;
            }
            ENDHLSL
        }
    }
}
