Shader "SkiView/CrowdW304"
{
    Properties
    {
        _BaseMap ("Albedo", 2D) = "white" {}
        _BaseColor ("Color", Color) = (1,1,1,1)
        _SwayAmp ("Sway Amp", Float) = 0.012
        _SwayFreq ("Sway Freq", Float) = 0.6
        _CheerPulse ("Cheer Pulse", Range(0,1)) = 0.35
        _AOStrength ("AO Strength", Range(0,1)) = 0.55
        _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float4 _W3CrowdFill; float4 _W3CrowdFillDir;   // w3dev4: Nightfire cool fill (set by SkiViewNightfireFill; zero everywhere else)
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST; half4 _BaseColor; half _SwayAmp; half _SwayFreq; half _CheerPulse; half _AOStrength;
            CBUFFER_END
            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(half4, _CrowdTint)
                UNITY_DEFINE_INSTANCED_PROP(half, _CrowdPhase)
            UNITY_INSTANCING_BUFFER_END(Props)
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half3 normalWS : TEXCOORD1; float3 positionWS : TEXCOORD2; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Varyings vert(Attributes v)
            {
                Varyings o; UNITY_SETUP_INSTANCE_ID(v); UNITY_TRANSFER_INSTANCE_ID(v, o);
                half phase = UNITY_ACCESS_INSTANCED_PROP(Props, _CrowdPhase);
                float3 pos = v.positionOS.xyz;
                float sway = sin(_Time.y * _SwayFreq + phase) * _SwayAmp * v.color.g;
                float cheer = _CheerPulse * v.color.r;
                pos.x += sway; pos.z += sway * 0.4;
                pos.y += cheer * (0.05 + 0.04 * sin(_Time.y * 9.0 + phase));
                pos.xz += cheer * 0.015 * sin(_Time.y * 11.0 + phase);
                VertexPositionInputs vi = GetVertexPositionInputs(pos);
                VertexNormalInputs ni = GetVertexNormalInputs(v.normalOS);
                o.positionCS = vi.positionCS; o.positionWS = vi.positionWS; o.normalWS = ni.normalWS;
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap); o.color = v.color; return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half4 tint = UNITY_ACCESS_INSTANCED_PROP(Props, _CrowdTint);
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                half3 albedo = tex.rgb * _BaseColor.rgb * lerp(half3(1,1,1), tint.rgb, i.color.b);
                albedo *= lerp(1.0h, i.color.a, _AOStrength);
                Light main = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half ndl = saturate(dot(normalize(i.normalWS), main.direction));
                half3 lit = albedo * (main.color * (ndl * main.shadowAttenuation) + SampleSH(normalize(i.normalWS)));
                half3 nrm = normalize(i.normalWS);
                lit += albedo * _W3CrowdFill.rgb * (0.6h + 0.4h * saturate(dot(nrm, normalize(_W3CrowdFillDir.xyz + float3(0,0.0001,0)))));
                return half4(lit, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vertS
            #pragma fragment fragS
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST; half4 _BaseColor; half _SwayAmp; half _SwayFreq; half _CheerPulse; half _AOStrength;
            CBUFFER_END
            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(half4, _CrowdTint)
                UNITY_DEFINE_INSTANCED_PROP(half, _CrowdPhase)
            UNITY_INSTANCING_BUFFER_END(Props)
            float3 _LightDirection;
            struct A { float4 positionOS:POSITION; float3 normalOS:NORMAL; float4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS:SV_POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 GetShadowPositionHClip(float3 positionWS, float3 normalWS)
            {
                float4 pos = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, _LightDirection));
                #if UNITY_REVERSED_Z
                pos.z = min(pos.z, UNITY_NEAR_CLIP_VALUE);
                #else
                pos.z = max(pos.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return pos;
            }
            V vertS(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_TRANSFER_INSTANCE_ID(v, o);
                half phase = UNITY_ACCESS_INSTANCED_PROP(Props, _CrowdPhase);
                float3 pos = v.positionOS.xyz;
                float sway = sin(_Time.y * _SwayFreq + phase) * _SwayAmp * v.color.g;
                float cheer = _CheerPulse * v.color.r;
                pos.x += sway; pos.z += sway * 0.4;
                pos.y += cheer * (0.05 + 0.04 * sin(_Time.y * 9.0 + phase));
                pos.xz += cheer * 0.015 * sin(_Time.y * 11.0 + phase);
                float3 nWS = TransformObjectToWorldNormal(v.normalOS);
                float3 pWS = TransformObjectToWorld(pos);
                o.positionCS = GetShadowPositionHClip(pWS, nWS); return o;
            }
            half4 fragS(V i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
    FallBack Off
}
