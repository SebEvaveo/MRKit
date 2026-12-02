// DEBUG: the environment depth used by the occlusion, painted over the view.
// One colour band per 50 cm: red < 0.5 m, orange, yellow, green, cyan, blue, violet > 3 m; a thin
// dark line every 10 cm. No colour = no depth data there (nothing will be occluded).
// Checks: both eyes show the same colour on the same object; a hand is red/orange, the far wall
// blue/violet; bands follow real surfaces and do not slide when the head turns.
Shader "MRKit/Sandbox/EnvironmentDepthDebug"
{
    Properties
    {
        _Opacity ("Opacity", Range(0, 1)) = 0.55
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Overlay" }

        Pass
        {
            Name "EnvironmentDepthDebug"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZTest Always ZWrite Off Cull Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragDebug
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "SandboxEnvDepth.hlsl"

            float _Opacity;

            half4 FragDebug(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 camera, dir;
                float distance;
                if (!ReconstructEnvironment(input, camera, dir, distance))
                    return half4(0, 0, 0, 0);

                static const half3 bands[7] =
                {
                    half3(1, 0, 0), half3(1, 0.5, 0), half3(1, 1, 0), half3(0, 1, 0),
                    half3(0, 1, 1), half3(0, 0.3, 1), half3(0.7, 0.2, 1)
                };
                half3 colour = bands[min((int)(distance / 0.5), 6)];
                half tick = frac(distance / 0.1) < 0.08 ? 0.35 : 1.0;
                return half4(colour * tick, _Opacity);
            }
            ENDHLSL
        }
    }
}
