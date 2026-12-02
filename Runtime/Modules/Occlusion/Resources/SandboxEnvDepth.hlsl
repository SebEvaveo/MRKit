// Shared by SandboxEnvDepth (writes the depth) and SandboxEnvDepthDebug (shows it in colour),
// so the debug view displays exactly what the occlusion uses. The depth math itself lives in
// SandboxEnvDepthCore.hlsl, shared with every pass that rewrites the depth buffer.
#ifndef SANDBOX_ENV_DEPTH_INCLUDED
#define SANDBOX_ENV_DEPTH_INCLUDED
#include "SandboxEnvDepthCore.hlsl"

struct Attributes
{
    uint vertexID : SV_VertexID;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct Varyings
{
    float4 positionCS : SV_POSITION;
    // This pixel's clip-space position, as the rasteriser interpolates it. Inverting UNITY_MATRIX_VP
    // from it needs no screen-UV convention (Y flip, _ScaleBiasRt, render-to-texture): the geometry
    // uses that same matrix. Screen-UV reconstruction is what flipped the occlusion vertically.
    float2 clipXY : TEXCOORD0;
    UNITY_VERTEX_OUTPUT_STEREO
};

Varyings Vert(Attributes input)
{
    Varyings output;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
    output.positionCS = GetFullScreenTriangleVertexPosition(input.vertexID, UNITY_RAW_FAR_CLIP_VALUE);
    output.clipXY = output.positionCS.xy / output.positionCS.w;
    return output;
}

// Distance (m) along this pixel's eye ray to the real surface, false where there is no data.
bool ReconstructEnvironment(Varyings input, out float3 camera, out float3 dir, out float distance)
{
    // Any finite depth gives a point on this eye's ray; 0.5 avoids an infinite far plane.
    camera = GetCameraPositionWS();
    float4 onRay = mul(UNITY_MATRIX_I_VP, float4(input.clipXY, 0.5, 1.0));
    dir = normalize(onRay.xyz / onRay.w - camera);
    return EnvironmentDistance(camera, dir, unity_StereoEyeIndex, distance);
}
#endif
