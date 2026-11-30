#ifndef UNITY2DGEMS_ATMOSPHERE_SHADOW_TINT_INCLUDED
#define UNITY2DGEMS_ATMOSPHERE_SHADOW_TINT_INCLUDED

// Global vector owned by WorldAtmosphereController:
//   rgb = dawn/dusk shadow tint color (e.g., cool indigo at dawn, deep violet at dusk)
//   a   = mix factor (0 = unset / keep original shadow color, 1 = full tint)
half4 _WorldShadowTint;

/// <summary>
/// Use in standard alpha-blended ground or building shadow shaders.
/// Example: return half4(ApplyAtmosphereShadowTint(input.color.rgb), input.color.a);
/// </summary>
inline half3 ApplyAtmosphereShadowTint(half3 baseShadowRgb)
{
    return lerp(baseShadowRgb, _WorldShadowTint.rgb, _WorldShadowTint.a);
}

/// <summary>
/// Use in multiplicative contact shadow shaders (Blend DstColor Zero) so tinted
/// ambient occlusion stays clean without muddying pixel-art edges.
/// </summary>
inline half4 ApplyMultiplyContactShadowTint(half shade)
{
    half3 keep = saturate(_WorldShadowTint.rgb * 2.5h) * _WorldShadowTint.a;
    return half4(1.0h - shade * (1.0h - keep), 1.0h);
}

#endif
