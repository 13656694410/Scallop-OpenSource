Shader "Unity2DGems/2D/Pixel Water Reflection"
{
    Properties
    {
        _MainTex("Sprite Atlas", 2D) = "white" {}
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            Tags { "LightMode"="Universal2D" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "PixelWaterSurfaceCommon.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            float4 _MainTex_TexelSize;
            float4 _ReflectionLight;

            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 color      : COLOR;
                float2 uv         : TEXCOORD0;
                float4 uvBounds   : TEXCOORD1; // xy = minUV, zw = maxUV inside sprite atlas
                float4 data       : TEXCOORD2; // x = normalized distance, y = submergedStoneFlag, z = emissiveLampFlag, w = bankClipDist
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color      : COLOR;
                float2 uv         : TEXCOORD0;
                float4 uvBounds   : TEXCOORD1;
                float4 data       : TEXCOORD2;
                float3 worldPos   : TEXCOORD3;
            };

            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS);
                o.worldPos   = TransformObjectToWorld(i.positionOS);
                o.color      = i.color;
                o.uv         = i.uv;
                o.uvBounds   = i.uvBounds;
                o.data       = i.data;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                if (i.data.y < 0.5) clip(i.data.w);

                float2 p = (floor(SurfaceGrid(i.worldPos) * 16.0) + 0.5) / 16.0;
                float4 mask = SurfaceMask(p);
                float4 field = SurfaceField(p);
                float2 occupied = SurfaceOccupancy(p);
                float puddle = SurfacePuddle(p, mask.r);

                // Reflect simultaneously in open water AND temporary rain puddles!
                float surface = max(mask.r * mask.g, puddle) * (1.0 - occupied.g);
                if (i.data.y > 0.5)
                    surface = mask.r * mask.g * field.g * (1.0 - occupied.g);
                clip(surface - 0.001);

                // Integer-texel horizontal ripple displacement preserves crisp pixel-art edges
                float shift = round(sin(p.y * 13.0 + _SurfaceWeather.y * 1.5) * 0.7 + sin(p.y * 5.0 - _SurfaceWeather.y) * 0.45);
                float2 uv = i.uv + float2(shift * _MainTex_TexelSize.x, 0.0);
                clip(uv - i.uvBounds.xy);
                clip(i.uvBounds.zw - uv);

                half4 source = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv) * i.color;
                float3 rgb;
                float alpha;

                if (i.data.y > 0.5)
                {
                    rgb = lerp(source.rgb * SurfaceColor(float3(0.61, 0.90, 0.82)), SurfaceColor(float3(0.12, 0.52, 0.55)), 0.38) * _ReflectionLight.rgb;
                    alpha = source.a * surface * exp(-field.r * 31.875 / 6.0) * 0.58;
                }
                else
                {
                    rgb = source.rgb * SurfaceColor(float3(0.50, 0.68, 0.76)) * _ReflectionLight.rgb;
                    float lamp = i.data.z * step(0.6, source.r) * step(source.g * 0.92, source.r) * step(source.b * 1.4, source.g) * step(0.45, i.data.x);
                    rgb = lerp(rgb, source.rgb * 0.9, lamp * _ReflectionLight.a);
                    alpha = source.a * surface * lerp(0.51, 0.29, saturate(i.data.x));
                    alpha *= 0.90 + 0.10 * sin(p.y * 23.0 + _SurfaceWeather.y * 1.6);
                    alpha = lerp(alpha, source.a * surface * 0.65, lamp * _ReflectionLight.a);
                }

                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
