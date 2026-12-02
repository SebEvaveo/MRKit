// Lueur de nuit (Kit, 2026-11-10) : feux, lampes, torches sans vraie lumière (coût quasi nul sur Quest).
// Quad additif à dégradé radial, allumé par le global _GodModeNight (0 jour -> 1 nuit) que publie DayNightCycle.
//   Face caméra (_Billboard = 1) : flamme et halo ; à plat (_Billboard = 0) : flaque de lumière au sol.
// Scintillement décalé par feu (position de l'objet). Alpha du framebuffer conservé : sur le passthrough, la lueur
// s'ajoute à la pièce réelle.
Shader "MRKit/Kit/NightGlow"
{
    Properties
    {
        [HDR] _Color ("Couleur", Color) = (1, 0.63, 0.25, 1)
        _Intensity ("Intensité", Float) = 1
        _Falloff ("Dureté du dégradé", Range(0.3, 8)) = 2
        _Flicker ("Scintillement", Range(0, 1)) = 0.3
        _FlickerSpeed ("Vitesse du scintillement", Float) = 1
        [Toggle] _Billboard ("Face caméra", Float) = 1
        [Toggle] _ForceOn ("Toujours allumé (aperçu)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "NightGlow"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One, Zero One
            ZWrite Off
            ZTest LEqual
            Cull Off
            Offset -1, -1
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Intensity, _Falloff, _Flicker, _FlickerSpeed, _Billboard, _ForceOn;
            CBUFFER_END
            float _GodModeNight;
            // decoupe a la fenetre de la table pendant un zoom (Kit BoardZoomPan, 2026-11-24), sur le centre de la lueur
            float4x4 _GMBoardClip;
            float _GMBoardClipOn;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float phase : TEXCOORD1;
                float3 centerWS : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 centerWS = TransformObjectToWorld(float3(0, 0, 0));
                if (_Billboard > 0.5)
                {
                    // face caméra, taille = échelle monde de l'objet (le quad mesure 1 × 1)
                    float sx = length(float3(UNITY_MATRIX_M[0].x, UNITY_MATRIX_M[1].x, UNITY_MATRIX_M[2].x));
                    float sy = length(float3(UNITY_MATRIX_M[0].y, UNITY_MATRIX_M[1].y, UNITY_MATRIX_M[2].y));
                    float3 centerVS = TransformWorldToView(centerWS);
                    o.positionCS = TransformWViewToHClip(centerVS + float3(v.positionOS.x * sx, v.positionOS.y * sy, 0));
                }
                else
                {
                    o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                }
                o.uv = v.uv;
                o.centerWS = centerWS;
                o.phase = frac(sin(dot(centerWS.xz, float2(12.9898, 78.233)) * 43758.5453)) * 6.2831853;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                if (_GMBoardClipOn > 0.5)
                {
                    float3 q = mul(_GMBoardClip, float4(i.centerWS, 1.0)).xyz;
                    clip(1.0 - max(abs(q.x), abs(q.z)));
                }
                float on = max(saturate(_GodModeNight), _ForceOn);
                float d = length(i.uv - 0.5) * 2.0;
                float glow = pow(saturate(1.0 - d), _Falloff);
                float t = _Time.y * _FlickerSpeed;
                float flicker = 1.0 + _Flicker * (0.5 * sin(t * 7.3 + i.phase) + 0.3 * sin(t * 13.1 + i.phase * 2.0)
                                                  + 0.2 * sin(t * 23.7 + i.phase * 3.0));
                half3 c = _Color.rgb * (_Intensity * glow * on * max(flicker, 0.0));
                return half4(c, 0);
            }
            ENDHLSL
        }
    }
}
