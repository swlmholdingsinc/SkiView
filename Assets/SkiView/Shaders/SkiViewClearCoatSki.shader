Shader "SkiView/ClearCoatSki"
{
    Properties
    {
        _BaseMap ("Albedo", 2D) = "white" {}
        _BaseColor ("Color", Color) = (1,1,1,1)
        _BumpMap ("Normal", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Float) = 1
        _MetallicGlossMap ("Mask (R metallic, A smooth)", 2D) = "white" {}
        _Metallic ("Metallic", Range(0,1)) = 0.65
        _Smoothness ("Smoothness", Range(0,1)) = 0.72
        _ClearCoat ("Clear Coat", Range(0,1)) = 1
        _ClearCoatRoughness ("Clear Coat Roughness", Range(0,1)) = 0.055
        _Aniso ("Carbon Anisotropy", Range(0,1)) = 0.55
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM

            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST; float4 _BaseColor; float _BumpScale, _Metallic, _Smoothness, _ClearCoat, _ClearCoatRoughness, _Aniso;
            CBUFFER_END
            float4 _SVSkierCover;
            float _SVWaterClipY;
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            TEXTURE2D(_MetallicGlossMap); SAMPLER(sampler_MetallicGlossMap);
            struct A { float4 posOS:POSITION; float3 nOS:NORMAL; float4 tOS:TANGENT; float2 uv:TEXCOORD0; };
            struct V { float4 cs:SV_POSITION; float2 uv:TEXCOORD0; float3 ws:TEXCOORD1; float3 n:TEXCOORD2; float3 t:TEXCOORD3; float3 b:TEXCOORD4; float fog:TEXCOORD5; float4 shadowCoord:TEXCOORD6; };
            float SV_D_GGX(float NoH, float rough){ float a = max(rough * rough, 1e-4); float a2 = a * a; float d = NoH * NoH * (a2 - 1.0) + 1.0; return a2 / max(1e-4, 3.14159 * d * d); }
            float SV_V_Smith(float NoV, float NoL, float rough){ float a = max(rough * rough, 1e-4); return 0.5 / max(1e-4, NoL * (NoV * (1.0 - a) + a) + NoV * (NoL * (1.0 - a) + a)); }
            float3 SV_F_Schlick(float3 f0, float VoH){ return f0 + (1.0 - f0) * pow(1.0 - VoH, 5.0); }
            V vert(A i){
                V o; VertexPositionInputs p = GetVertexPositionInputs(i.posOS.xyz);
                VertexNormalInputs nn = GetVertexNormalInputs(i.nOS, i.tOS);
                o.cs = p.positionCS; o.ws = p.positionWS; o.n = nn.normalWS; o.t = nn.tangentWS; o.b = nn.bitangentWS;
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap); o.fog = ComputeFogFactor(o.cs.z);
                o.shadowCoord = TransformWorldToShadowCoord(o.ws); return o;
            }
            half4 frag(V i) : SV_Target {
                if (_SVSkierCover.w > 0.05 && i.ws.y < _SVWaterClipY) discard;
                float4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                float4 mask = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, i.uv);
                float metallic = mask.r * _Metallic; float smooth = mask.a * _Smoothness;
                float3 nTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv), _BumpScale);
                float3 N = normalize(nTS.x * i.t + nTS.y * i.b + nTS.z * i.n);
                float3 Vd = normalize(GetWorldSpaceNormalizeViewDir(i.ws));
                Light L = GetMainLight(i.shadowCoord); float3 H = normalize(L.direction + Vd);
                float NoL = saturate(dot(N, L.direction)), NoV = saturate(dot(N, Vd)), NoH = saturate(dot(N, H)), VoH = saturate(dot(Vd, H));
                float rough = max(0.04, lerp(0.28, 1.0 - smooth, 0.7));
                float3 f0 = lerp(float3(0.04, 0.04, 0.04), albedo.rgb, metallic);
                float3 Tg = normalize(i.t - N * dot(i.t, N)); float3 Bg = cross(N, Tg);
                float at = max(rough * rough * (1.0 + _Aniso), 1e-3), ab = max(rough * rough * (1.0 - _Aniso), 1e-3);
                float ToH = dot(Tg, H), BoH = dot(Bg, H); float dd = ToH*ToH/(at*at) + BoH*BoH/(ab*ab) + NoH*NoH;
                float Daniso = 1.0 / max(1e-5, 3.14159 * at * ab * dd * dd); // r6b6 anisotropic GGX carbon base
                float3 baseSpec = min(Daniso * SV_V_Smith(NoV, NoL, rough) * SV_F_Schlick(f0, VoH) * NoL, 6.0);
                float3 diff = albedo.rgb * (1.0 - metallic) * (SampleSH(N) * 0.5 + L.color * L.shadowAttenuation * NoL);
                float F0c = 0.04;
                float Fc = F0c + (1.0 - F0c) * pow(1.0 - NoV, 5.0);
                float3 coatSpec = min(SV_D_GGX(NoH, _ClearCoatRoughness) * SV_V_Smith(NoV, NoL, _ClearCoatRoughness) * Fc * NoL * _ClearCoat, 6.0);
                float3 env = GlossyEnvironmentReflection(reflect(-Vd, N), _ClearCoatRoughness, 1.0) * Fc * _ClearCoat;
                float3 col = diff + (baseSpec * (1.0 - Fc * _ClearCoat) + coatSpec) * L.color * L.shadowAttenuation + env;
                col = MixFog(col, i.fog);
                return half4(col, 1);
            }
            ENDHLSL
        }
    
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back
            HLSLPROGRAM
            #pragma vertex vsh
            #pragma fragment fsh
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST; float4 _BaseColor; float _BumpScale, _Metallic, _Smoothness, _ClearCoat, _ClearCoatRoughness, _Aniso;
            CBUFFER_END
            float4 _SVSkierCover;
            float _SVWaterClipY;
            
            float3 _LightDirection; float3 _LightPosition;
            struct A { float4 pos : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; };
            struct V { float4 cs : SV_POSITION; float2 uv : TEXCOORD0; float3 ws : TEXCOORD1; };
            V vsh(A v)
            {
                V o; float3 ws = TransformObjectToWorld(v.pos.xyz); o.ws = ws; o.uv = v.uv;
                #if 1
                float3 nw = TransformObjectToWorldNormal(v.n);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 ld = normalize(_LightPosition - ws);
                #else
                float3 ld = _LightDirection;
                #endif
                float4 cs = TransformWorldToHClip(ApplyShadowBias(ws, nw, ld));
                #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.cs = cs;
                #else
                o.cs = TransformWorldToHClip(ws);
                #endif
                return o;
            }
            half4 fsh(V i) : SV_Target
            {
                if (_SVSkierCover.w > 0.05 && i.ws.y < _SVWaterClipY) discard;
                return 0;
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back
            HLSLPROGRAM
            #pragma vertex vsh
            #pragma fragment fsh
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST; float4 _BaseColor; float _BumpScale, _Metallic, _Smoothness, _ClearCoat, _ClearCoatRoughness, _Aniso;
            CBUFFER_END
            float4 _SVSkierCover;
            float _SVWaterClipY;
            
            float3 _LightDirection; float3 _LightPosition;
            struct A { float4 pos : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; };
            struct V { float4 cs : SV_POSITION; float2 uv : TEXCOORD0; float3 ws : TEXCOORD1; };
            V vsh(A v)
            {
                V o; float3 ws = TransformObjectToWorld(v.pos.xyz); o.ws = ws; o.uv = v.uv;
                #if 0
                float3 nw = TransformObjectToWorldNormal(v.n);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 ld = normalize(_LightPosition - ws);
                #else
                float3 ld = _LightDirection;
                #endif
                float4 cs = TransformWorldToHClip(ApplyShadowBias(ws, nw, ld));
                #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.cs = cs;
                #else
                o.cs = TransformWorldToHClip(ws);
                #endif
                return o;
            }
            half4 fsh(V i) : SV_Target
            {
                if (_SVSkierCover.w > 0.05 && i.ws.y < _SVWaterClipY) discard;
                return 0;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
