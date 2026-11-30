Shader "Hidden/Unity2DGems/OrthographicTiltShift"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float4 _TiltFocusParams; // x = focusY, y = sharpHalfHeight, z = falloff, w = maxScreenRadius
            float4 _TiltTexelSize;   // xy = 1/screenSize, z = projectionFlippedFlag
            float  _TiltFarCornerRadius;

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                float height = input.positionCS.y * _TiltTexelSize.y;
                #if UNITY_UV_STARTS_AT_TOP
                height = 1.0 - height;
                #endif

                float dist = abs(height - _TiltFocusParams.x) - _TiltFocusParams.y;
                half4 center = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uv);

                float radius = smoothstep(0.0, _TiltFocusParams.z, dist) * _TiltFocusParams.w;
                if (height < _TiltFocusParams.x)
                    radius *= 0.72; // Softer foreground defocus keeps bottom UI/ground readable

                // Parabolic top-corner vignette leaves the focal plane slightly earlier like a real tilt-shift lens
                float side = abs(2.0 * input.positionCS.x * _TiltTexelSize.x - 1.0);
                float viewportHeight = lerp(height, 1.0 - height, _TiltTexelSize.z);
                float farStart = _TiltFocusParams.x + _TiltFocusParams.y * (0.80 - 0.35 * side * side);
                radius += _TiltFarCornerRadius * smoothstep(farStart, farStart + _TiltFocusParams.z, viewportHeight);

                if (radius <= 0.001) return center;

                float2 stepUv = _TiltTexelSize.xy * radius;
                half4 sum = center * 4.0;
                [unroll]
                for (int i = 0; i < 8; ++i)
                {
                    float s, c;
                    sincos(i * (PI / 4.0), s, c);
                    float2 dir = float2(c, s);
                    sum += 2.0 * SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + dir * (stepUv * 0.5));
                    sum += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + dir * stepUv);
                }
                return sum / 28.0;
            }
            ENDHLSL
        }
    }
}
