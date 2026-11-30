Shader "Unity2DGems/2D/Sprite Directional Sun Lit"
{
    Properties
    {
        _MainTex("Diffuse", 2D) = "white" {}
        _MaskTex("Mask", 2D) = "white" {}
        _NormalMap("Normal Map", 2D) = "bump" {}
        _NormalStrength("Normal Relief Strength", Range(0, 1)) = 1
        _SunGain("Directional Sun Gain", Range(0, 2)) = 1
        _FloorWaterEdge("Enable Shoreline Clip & Damp Lip", Float) = 0
        _FloorConnectionEnabled("Enable RGBA32 Sand & Cliff Contacts", Float) = 0

        [HideInInspector] _Color("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor("RendererColor", Color) = (1,1,1,1)
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ _FLOOR_WATER_EDGE
            #pragma multi_compile USE_SHAPE_LIGHT_TYPE_0 __
            #pragma multi_compile USE_SHAPE_LIGHT_TYPE_1 __

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/LightingUtility.hlsl"

            #if defined(_FLOOR_WATER_EDGE)
            #include "FloorShoreClip.hlsl"
            #include "FloorConnections.hlsl"
            #endif

            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 tangent    : TANGENT;
                float4 color      : COLOR;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS  : SV_POSITION;
                half4  color       : COLOR;
                float2 uv          : TEXCOORD0;
                half2  lightingUV  : TEXCOORD1;
                float3 positionWS  : TEXCOORD2;
                half3  normalWS    : TEXCOORD3;
                half3  tangentWS   : TEXCOORD4;
                half3  bitangentWS : TEXCOORD5;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_MainTex);   SAMPLER(sampler_MainTex);
            TEXTURE2D(_MaskTex);   SAMPLER(sampler_MaskTex);
            TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);

            half4 _MainTex_ST;
            float4 _Color;
            half4 _RendererColor;
            half _NormalStrength;
            half _SunGain;

            // Global sun vectors driven by any day-night controller (xyz = normalized world light dir)
            float4 _GemsSunDirection;
            half4  _GemsSunRadiance;
            half4  _GemsSunAmbientOffset;

            #if USE_SHAPE_LIGHT_TYPE_0
            SHAPE_LIGHT(0)
            #endif
            #if USE_SHAPE_LIGHT_TYPE_1
            SHAPE_LIGHT(1)
            #endif

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/CombinedShapeLightShared.hlsl"

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                o.positionCS = TransformObjectToHClip(v.positionOS);
                o.positionWS = TransformObjectToWorld(v.positionOS);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.lightingUV = half2(ComputeScreenPos(o.positionCS / o.positionCS.w).xy);
                o.normalWS = -GetViewForwardDir();
                o.tangentWS = TransformObjectToWorldDir(v.tangent.xyz);
                o.bitangentWS = cross(o.normalWS, o.tangentWS) * v.tangent.w;
                o.color = v.color * _Color * _RendererColor;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half4 main = i.color * SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);

                #if defined(_FLOOR_WATER_EDGE)
                bool cliffRim;
                ApplyFloorConnections(main.rgb, i.positionWS, cliffRim);
                if (!cliffRim)
                    main.rgb = ApplyFloorShoreClipAndDampLip(main.rgb, i.positionWS);
                #endif

                half4 mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, i.uv);
                SurfaceData2D surfaceData;
                InputData2D inputData;
                InitializeSurfaceData(main.rgb, main.a, mask, surfaceData);
                InitializeInputData(i.uv, i.lightingUV, inputData);

                half4 lit = CombinedShapeLightShared(surfaceData, inputData);

                half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, i.uv));
                normalTS = normalize(lerp(half3(0.0, 0.0, 1.0), normalTS, _NormalStrength));
                half3 normalWS = normalize(i.tangentWS * normalTS.x + i.bitangentWS * normalTS.y + i.normalWS * normalTS.z);

                half facing = saturate(dot(normalWS, _GemsSunDirection.xyz));
                half3 direct = _GemsSunRadiance.rgb * (_SunGain * facing) - _GemsSunAmbientOffset.rgb;
                lit.rgb = max(0.0, lit.rgb + main.rgb * direct);
                return lit;
            }
            ENDHLSL
        }
    }
}
