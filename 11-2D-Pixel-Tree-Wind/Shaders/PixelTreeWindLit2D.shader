// Complete drop-in URP 2D Sprite-Lit shader integrating PixelTreeWind.hlsl across all 3 passes
// (Universal2D, NormalsRendering, UniversalForward) + OpenGL _NormalMap & dynamic macro normal
// rotation for both swaying pixel trees, synchronized fruit attachments, and tumbling 2D leaves.
Shader "Unity2DGems/2D/Pixel Tree Wind Lit"
{
    Properties
    {
        _MainTex("Diffuse", 2D) = "white" {}
        _MaskTex("Mask", 2D) = "white" {}
        _NormalMap("Normal Map", 2D) = "bump" {}
        _NormalStrength("Normal Detail Strength", Range(0, 2)) = 0.85
        [PerRendererData] _NormalXSign("Normal X Direction", Float) = 1
        _MacroBaseNormal("Macro Base Normal (Tangent Space)", Vector) = (0, 0, 1, 0)

        _TreeWindScale("Canopy Wind Scale", Range(0, 2)) = 1
        [PerRendererData] _TreeWindHeightPlane("Tree Height Plane", Vector) = (0, 1, 0, 3)
        [PerRendererData] _TreeWindUvBounds("Tree Atlas UV Bounds", Vector) = (0, 0, 0, 0)
        [PerRendererData] _TreeWindRoot("Tree Root & Pixel UV", Vector) = (0, 0, 0, 0)
        [PerRendererData] _TreeWindCluster("Tree Cluster & Impulse", Vector) = (0, 0, 0, 0)

        [HideInInspector] _Color("Tint", Color) = (1, 1, 1, 1)
        [HideInInspector] _RendererColor("RendererColor", Color) = (1, 1, 1, 1)
        [HideInInspector] _Flip("Flip", Vector) = (1, 1, 1, 1)
        [HideInInspector] _AlphaTex("External Alpha", 2D) = "white" {}
        [HideInInspector] _EnableExternalAlpha("Enable External Alpha", Float) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        HLSLINCLUDE
        half3 RotateDetailNormalOntoMacro(half3 detailTS, half3 macroBase, half strength)
        {
            half3 d = normalize(half3(detailTS.xy * strength, max(detailTS.z, 0.001h)));
            half3 b = dot(macroBase, macroBase) > 0.0001h ? normalize(macroBase) : half3(0.0h, 0.0h, 1.0h);
            half3 helper = abs(b.y) < 0.999h ? half3(0.0, 1.0, 0.0) : half3(0.0, 0.0, 1.0);
            half3 right = normalize(cross(helper, b));
            half3 up = cross(b, right);
            return normalize(right * d.x + up * d.y + b * d.z);
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex CombinedShapeLightVertex
            #pragma fragment CombinedShapeLightFragment
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"
            #pragma multi_compile _ DEBUG_DISPLAY

            struct Attributes
            {
                float3 positionOS   : POSITION;
                float4 tangent      : TANGENT;
                float4 color        : COLOR;
                float2 uv           : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS   : SV_POSITION;
                half4  color        : COLOR;
                float2 uv           : TEXCOORD0;
                half2  lightingUV   : TEXCOORD1;
                float3 positionWS   : TEXCOORD2;
                half3  normalWS     : TEXCOORD3;
                half3  tangentWS    : TEXCOORD4;
                half3  bitangentWS  : TEXCOORD5;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/CombinedShapeLightShared.hlsl"
            #include "PixelTreeWind.hlsl"

            TEXTURE2D(_MainTex);    SAMPLER(sampler_MainTex);
            TEXTURE2D(_MaskTex);    SAMPLER(sampler_MaskTex);
            TEXTURE2D(_NormalMap);  SAMPLER(sampler_NormalMap);
            half4 _MainTex_ST;
            float4 _Color;
            half4 _RendererColor;
            half _NormalStrength, _NormalXSign;
            half4 _MacroBaseNormal;

            Varyings CombinedShapeLightVertex(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                SetUpSpriteInstanceProperties();
                TreeWindExpandCanopyVertex(v.positionOS, v.uv);
                v.positionOS = UnityFlipSprite(v.positionOS, unity_SpriteProps.xy);
                float3 posWS = TransformObjectToWorld(v.positionOS);
                TreeWindOffsetAttachmentWorld(posWS, _TreeWindHeightPlane);

                o.positionWS = posWS;
                o.positionCS = TransformWorldToHClip(posWS);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.lightingUV = half2(ComputeScreenPos(o.positionCS / o.positionCS.w).xy);
                o.normalWS = -GetViewForwardDir();
                o.tangentWS = TransformObjectToWorldDir(v.tangent.xyz);
                o.bitangentWS = cross(o.normalWS, o.tangentWS) * v.tangent.w;

                o.color = v.color * _Color * _RendererColor * unity_SpriteColor;
                return o;
            }

            half4 CombinedShapeLightFragment(Varyings i) : SV_Target
            {
                float2 sampleUv = i.uv;
                if (!TreeWindSampleUv(i.positionWS, _TreeWindHeightPlane, sampleUv))
                {
                    clip(-1);
                    return 0;
                }

                half4 main = i.color * SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, sampleUv);
                half4 mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, sampleUv);

                SurfaceData2D surfaceData;
                InputData2D inputData;
                InitializeSurfaceData(main.rgb, main.a, mask, surfaceData);
                InitializeInputData(sampleUv, i.lightingUV, inputData);
                return CombinedShapeLightShared(surfaceData, inputData);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "NormalsRendering" }

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex NormalsRenderingVertex
            #pragma fragment NormalsRenderingFragment
            #pragma multi_compile_instancing

            struct Attributes
            {
                float3 positionOS   : POSITION;
                float4 color        : COLOR;
                float2 uv           : TEXCOORD0;
                float4 tangent      : TANGENT;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS   : SV_POSITION;
                half4  color        : COLOR;
                float2 uv           : TEXCOORD0;
                half3  normalWS     : TEXCOORD1;
                half3  tangentWS    : TEXCOORD2;
                half3  bitangentWS  : TEXCOORD3;
                float3 positionWS   : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            #include "PixelTreeWind.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/NormalsRenderingShared.hlsl"

            TEXTURE2D(_MainTex);    SAMPLER(sampler_MainTex);
            TEXTURE2D(_NormalMap);  SAMPLER(sampler_NormalMap);
            half4 _NormalMap_ST;
            half _NormalStrength, _NormalXSign;
            half4 _MacroBaseNormal;

            Varyings NormalsRenderingVertex(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                SetUpSpriteInstanceProperties();
                TreeWindExpandCanopyVertex(v.positionOS, v.uv);
                v.positionOS = UnityFlipSprite(v.positionOS, unity_SpriteProps.xy);
                float3 posWS = TransformObjectToWorld(v.positionOS);
                TreeWindOffsetAttachmentWorld(posWS, _TreeWindHeightPlane);

                o.positionWS = posWS;
                o.positionCS = TransformWorldToHClip(posWS);
                o.uv = TRANSFORM_TEX(v.uv, _NormalMap);
                o.color = v.color * unity_SpriteColor;
                o.normalWS = -GetViewForwardDir();
                o.tangentWS = TransformObjectToWorldDir(v.tangent.xyz);
                o.bitangentWS = cross(o.normalWS, o.tangentWS) * v.tangent.w;
                return o;
            }

            half4 NormalsRenderingFragment(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                SetUpSpriteInstanceProperties();

                float2 sampleUv = i.uv;
                if (!TreeWindSampleUv(i.positionWS, _TreeWindHeightPlane, sampleUv))
                {
                    clip(-1);
                    return 0;
                }

                half4 mainTex = i.color * SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, sampleUv);
                half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, sampleUv));
                normalTS = RotateDetailNormalOntoMacro(normalTS, _MacroBaseNormal.xyz, _NormalStrength);
                normalTS.x *= _NormalXSign;

                return NormalsRenderingShared(mainTex, normalTS, i.tangentWS, i.bitangentWS, i.normalWS);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" "Queue" = "Transparent" "RenderType" = "Transparent" }

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex UnlitVertex
            #pragma fragment UnlitFragment
            #pragma multi_compile_instancing

            struct Attributes
            {
                float3 positionOS   : POSITION;
                float4 color        : COLOR;
                float2 uv           : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS   : SV_POSITION;
                float4 color        : COLOR;
                float2 uv           : TEXCOORD0;
                float3 positionWS   : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            #include "PixelTreeWind.hlsl"

            TEXTURE2D(_MainTex);    SAMPLER(sampler_MainTex);
            float4 _MainTex_ST;
            float4 _Color;
            half4 _RendererColor;

            Varyings UnlitVertex(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                SetUpSpriteInstanceProperties();
                TreeWindExpandCanopyVertex(v.positionOS, v.uv);
                v.positionOS = UnityFlipSprite(v.positionOS, unity_SpriteProps.xy);
                float3 posWS = TransformObjectToWorld(v.positionOS);
                TreeWindOffsetAttachmentWorld(posWS, _TreeWindHeightPlane);

                o.positionWS = posWS;
                o.positionCS = TransformWorldToHClip(posWS);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.color = v.color * _Color * _RendererColor * unity_SpriteColor;
                return o;
            }

            float4 UnlitFragment(Varyings i) : SV_Target
            {
                float2 sampleUv = i.uv;
                if (!TreeWindSampleUv(i.positionWS, _TreeWindHeightPlane, sampleUv))
                {
                    clip(-1);
                    return 0;
                }
                return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, sampleUv) * i.color;
            }
            ENDHLSL
        }
    }

    Fallback "Sprites/Default"
}
