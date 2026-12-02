// The real room's depth (Meta environment depth, hands included) along any eye ray: the one source of truth for every
// shader that needs to know where the real world is. Used by SandboxEnvDepth.hlsl (occlusion write + debug view) and
// by any fullscreen pass that rewrites the depth buffer (e.g. Experis' zone fade): such a pass must put back the real
// world's depth where it erases virtual content, never the far plane, or the real hand stops hiding the UI drawn after.
// No struct, no vertex shader here: includers keep their own (blit library, fullscreen triangle...).
#ifndef SANDBOX_ENV_DEPTH_CORE_INCLUDED
#define SANDBOX_ENV_DEPTH_CORE_INCLUDED
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

TEXTURE2D_ARRAY(_EnvironmentDepthTexture);
SAMPLER(sampler_EnvironmentDepthTexture);
float4x4 _EnvironmentDepthProjectionMatrices[2];
float4x4 _SandboxWorldToTracking;
float2 _NdcLinearConversionParameters;
int _IsOcclusionOn;
// 1 = read the depth texture bottom-up. Default 0: Meta's reference shader (meta.xr.sdk.core,
// EnvironmentOcclusion.cginc) samples uv = (xy / w + 1) * 0.5 unflipped on Quest. Kept as a live
// toggle (DEPTH: FLIP V) for testing only.
float _SandboxDepthFlipV;
// Editor self-test: > 0.5 replaces the sensor with a horizontal world plane at y = _SandboxSyntheticY.
float _SandboxDepthSynthetic;
// Reprojection steps (1..6), from SandboxEnvironmentDepth's Inspector.
float _SandboxDepthIterations;
float _SandboxSyntheticY;
// Push-back (m) applied to the real surface, the same for every pass (SandboxEnvironmentDepth sets it).
float _SandboxDepthBias;

float LinearFromSymmetricNdc(float ndc)
{
    return _NdcLinearConversionParameters.x / (ndc + _NdcLinearConversionParameters.y);
}

// Distance (m) from camera along dir (normalised, world space) to the real surface; false where there is no data.
// The depth texture is seen from the depth sensor's pose, not the eye: the point on the eye ray is found by a few
// fixed-point steps (guess distance -> reproject -> sample -> rescale).
bool EnvironmentDistance(float3 camera, float3 dir, uint eye, out float distance)
{
    distance = 1.0;
    if (_SandboxDepthSynthetic > 0.5)
    {
        distance = (_SandboxSyntheticY - camera.y) / dir.y;
        return dir.y < -1e-4 && distance > 0.0;
    }
    if (_IsOcclusionOn == 0)
        return false;

    bool valid = false;
    int iterations = clamp((int)_SandboxDepthIterations, 1, 6);
    [unroll]
    for (int i = 0; i < 6; i++)
    {
        if (i >= iterations)
            break;
        float4 tracking = mul(_SandboxWorldToTracking, float4(camera + dir * distance, 1.0));
        float4 ds = mul(_EnvironmentDepthProjectionMatrices[eye], tracking);
        float2 duv = ds.xy / ds.w * 0.5 + 0.5;
        duv.y = _SandboxDepthFlipV > 0.5 ? 1.0 - duv.y : duv.y;
        if (any(duv < 0.0) || any(duv > 1.0))
            break;

        float envNdc = SAMPLE_TEXTURE2D_ARRAY_LOD(_EnvironmentDepthTexture, sampler_EnvironmentDepthTexture, duv, eye, 0).r;
        if (envNdc >= 0.9999)
            break;

        float envLinear = LinearFromSymmetricNdc(envNdc * 2.0 - 1.0);
        float pointLinear = LinearFromSymmetricNdc(ds.z / ds.w);
        if (pointLinear <= 0.0)
            break;

        distance *= envLinear / pointLinear;
        valid = true;
    }
    return valid;
}

// Raw device depth of the real surface (pushed back by _SandboxDepthBias) on the eye ray camera + dir * t; false where
// there is no data. Same value the occlusion pass writes, so passes that call it agree with it pixel for pixel.
bool EnvironmentDeviceDepth(float3 camera, float3 dir, uint eye, out float deviceDepth)
{
    deviceDepth = UNITY_RAW_FAR_CLIP_VALUE;
    float distance;
    if (!EnvironmentDistance(camera, dir, eye, distance))
        return false;
    float4 clip = mul(UNITY_MATRIX_VP, float4(camera + dir * (distance + _SandboxDepthBias), 1.0));
    deviceDepth = clip.z / clip.w;
    return true;
}
#endif
