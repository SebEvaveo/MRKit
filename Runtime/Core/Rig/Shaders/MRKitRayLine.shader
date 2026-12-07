// Rayon des interacteurs du Kit (LineRenderer, couleur par sommet). Premier passage : couleur fondue normalement.
// Second passage : alpha seul, renforcé, pour que les casques qui composent le passthrough d'après l'alpha de
// l'image (PICO) n'effacent pas un rayon semi-transparent.
Shader "MRKit/RayLine"
{
    Properties
    {
        _AlphaBoost ("Renfort de l'alpha (passthrough)", Range(1, 8)) = 4
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        ZWrite Off
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        float _AlphaBoost;
        struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; UNITY_VERTEX_OUTPUT_STEREO };
        Varyings vert (Attributes v)
        {
            Varyings o;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
            o.color = v.color;
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "Color"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            half4 frag (Varyings i) : SV_Target { return i.color; }
            ENDHLSL
        }
        Pass
        {
            Name "Alpha"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend One One
            BlendOp Max
            ColorMask A
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            half4 frag (Varyings i) : SV_Target { return half4(0, 0, 0, saturate(i.color.a * _AlphaBoost)); }
            ENDHLSL
        }
    }
}
