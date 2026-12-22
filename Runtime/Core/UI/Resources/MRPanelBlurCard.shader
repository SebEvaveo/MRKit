// Fond flou d'un panneau (MRPanelBlur) : un quad juste derriere la carte, aux coins arrondis, qui REMPLACE ce qui est
// derriere par l'image floutee (alpha compris). Dessine avant les panneaux ; ecrit sa profondeur, donc rien de
// transparent place derriere ne repasse net par-dessus.
Shader "MRKit/UI/Panel Blur Card"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-100" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend Off
            ZWrite On
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D_X(_MRPanelBlurTex);
            float _MRPanelBlurOn;
            float4 _MRCard;    // largeur, hauteur, rayon des coins (memes unites)

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                clip(_MRPanelBlurOn - 0.5);
                float2 q = abs((i.uv - 0.5) * _MRCard.xy) - (_MRCard.xy * 0.5 - _MRCard.z);
                clip(_MRCard.z - length(max(q, 0.0)) - min(max(q.x, q.y), 0.0));
                return SAMPLE_TEXTURE2D_X_LOD(_MRPanelBlurTex, sampler_LinearClamp, GetNormalizedScreenSpaceUV(i.positionCS), 0);
            }
            ENDHLSL
        }
    }
}
