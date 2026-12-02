// Writes the Meta environment depth (the real room, hands included) into the camera depth buffer,
// before any opaque is drawn. Every ZTest-ing shader - the board's URP Lit materials included -
// is then hidden behind real objects, without touching those materials.
//
// AR Foundation 6 only exposes the depth as textures + matrices (ARShaderOcclusion) and expects
// each shader to sample it; this pass does it once for the whole screen instead.
//
// The depth texture is seen from the depth sensor's pose, not the eye: for each pixel the point on
// the eye ray is found by a few fixed-point steps (guess distance -> reproject -> sample -> rescale).
//
// Spaces: _EnvironmentDepthProjectionMatrices are built by ARShaderOcclusion from the raw sensor
// poses, i.e. in TRACKING space (the camera's parent), not Unity world space. World points go
// through _SandboxWorldToTracking first (set every frame by SandboxEnvironmentDepth); skipping it
// shifts every test by the rig offset (floor height, origin moves) and occlusion looks inverted.
Shader "MRKit/Sandbox/EnvironmentDepthWrite"
{
    Properties
    {
    }

    HLSLINCLUDE
    #include "SandboxEnvDepth.hlsl"

    // The push-back is the global _SandboxDepthBias (SandboxEnvironmentDepth sets it), shared with every pass that
    // rewrites the depth through EnvironmentDeviceDepth: all of them agree on where the real world is.
    float Frag(Varyings input) : SV_Depth
    {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

        float3 camera = GetCameraPositionWS();
        float4 onRay = mul(UNITY_MATRIX_I_VP, float4(input.clipXY, 0.5, 1.0));
        float3 dir = normalize(onRay.xyz / onRay.w - camera);
        float deviceDepth;
        EnvironmentDeviceDepth(camera, dir, unity_StereoEyeIndex, deviceDepth);
        return deviceDepth;
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Background" }

        Pass
        {
            Name "EnvironmentDepth"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZTest Always ZWrite On ColorMask 0 Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            ENDHLSL
        }

        // Same thing in URP's depth prepass, so depth priming (ZTest Equal) keeps working.
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZTest Always ZWrite On ColorMask R Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }
}
