#ifndef UNITY2DGEMS_FACADE_MACRO_NORMAL_HLSL
#define UNITY2DGEMS_FACADE_MACRO_NORMAL_HLSL

// Camera-facing is +Z in 2D tangent space.
// A vertical wall facade leans toward screen -Y, while roof slopes tilt along their macro normal.
// Rotates fine pixel brick/shingle detail normals onto the macro architectural surface basis.
half3 RotateDetailOntoMacroNormal(half3 detailNormalTS, half3 macroBaseNormal, half detailStrength)
{
    half3 detail = normalize(half3(detailNormalTS.xy * detailStrength, max(detailNormalTS.z, 0.001h)));
    half3 basis  = normalize(macroBaseNormal);
    half3 helper = abs(basis.y) < 0.999h ? half3(0.0, 1.0, 0.0) : half3(0.0, 0.0, 1.0);
    half3 right  = normalize(cross(helper, basis));
    half3 up     = cross(basis, right);
    return normalize(right * detail.x + up * detail.y + basis * detail.z);
}

#endif
