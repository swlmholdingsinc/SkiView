Shader "SkiView/EyeCornea"
{
    Properties
    {
        _EyeTex ("Iris Atlas (optional)", 2D) = "black" {}
        _ScleraColor ("Sclera", Color) = (0.95, 0.96, 0.97, 1)
        _IrisColor ("Iris", Color) = (0.28, 0.42, 0.58, 1)
        _PupilRadius ("Pupil Radius", Range(0.05,0.25)) = 0.13
        _IrisRadius ("Iris Radius", Range(0.25,0.45)) = 0.39
        _LimbalWidth ("Limbal Width", Range(0.01,0.1)) = 0.045
        _Parallax ("Cornea Parallax", Range(0,0.1)) = 0.045
        _Wetness ("Tear Film", Range(0,1)) = 1
        _UseEyeTex ("Use Eye Tex", Range(0,1)) = 0
        _IrisUVScale ("Iris UV Scale (1.38 = legacy)", Range(0.5,2)) = 1.38
        _IrisHard ("Iris hard mask for a baked atlas (0 = legacy soft ramp; 1 also forces the atlas on)", Range(0,1)) = 0
        _EyeTexDecode ("r3.3: decode an sRGB atlas stored in a non-sRGB GPU format (RGBA64); 0 = legacy bit for bit", Range(0,1)) = 0
        _CorneaEnvIn ("r3.5: the cornea sky reflection drawn here instead, off the pupil (C# sets 1/(1-cornea alpha) with the cornea env OFF); 0 = legacy bit for bit", Range(0,2)) = 0
        _LimbalDark ("r3.5: limbal ring darkening (0.55 = legacy)", Range(0,1)) = 0.55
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
            float4 _ScleraColor, _IrisColor, _EyeTex_ST; float _PupilRadius, _IrisRadius, _LimbalWidth, _Parallax, _Wetness, _UseEyeTex, _IrisUVScale, _IrisHard, _EyeTexDecode, _CorneaEnvIn, _LimbalDark;
            CBUFFER_END
            TEXTURE2D(_EyeTex); SAMPLER(sampler_EyeTex);
            struct A { float4 posOS:POSITION; float3 nOS:NORMAL; float4 tOS:TANGENT; float2 uv:TEXCOORD0; };
            struct V { float4 cs:SV_POSITION; float2 uv:TEXCOORD0; float3 ws:TEXCOORD1; float3 n:TEXCOORD2; float3 t:TEXCOORD3; float3 b:TEXCOORD4; float3 posOS:TEXCOORD5; float fog:TEXCOORD6; float4 shadowCoord:TEXCOORD7; };
            float hash(float2 p){ return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453); }
            float SV_D_GGX(float NoH, float rough){ float a = max(rough*rough,1e-5); float a2=a*a; float d=NoH*NoH*(a2-1.0)+1.0; return a2/max(1e-5, 3.14159*d*d); }
            float SV_V_Smith(float NoV, float NoL, float rough){ float a=max(rough*rough,1e-5); return 0.5/max(1e-4, NoL*(NoV*(1.0-a)+a)+NoV*(NoL*(1.0-a)+a)); }
            V vert(A i){
                V o; VertexPositionInputs p = GetVertexPositionInputs(i.posOS.xyz);
                VertexNormalInputs nn = GetVertexNormalInputs(i.nOS, i.tOS);
                o.cs = p.positionCS; o.ws = p.positionWS; o.n = nn.normalWS; o.t = nn.tangentWS; o.b = nn.bitangentWS;
                o.posOS = i.posOS.xyz; o.uv = i.uv; o.fog = ComputeFogFactor(o.cs.z); o.shadowCoord = TransformWorldToShadowCoord(o.ws); return o;
            }
            half4 frag(V i) : SV_Target {
                float3 N = normalize(i.n); float3 Vd = normalize(GetWorldSpaceNormalizeViewDir(i.ws));
                Light L = GetMainLight(i.shadowCoord);
                // Object-space anterior pole: eyes look along local +Z (Unity/Blender eye spheres centered at origin)
                float2 irisUV = (i.uv - 0.5) * _IrisUVScale + 0.5;
                float3 safeT = dot(i.t, i.t) > 1e-6 ? normalize(i.t) : normalize(cross(abs(N.y) < 0.92 ? float3(0,1,0) : float3(1,0,0), N));
                float3 safeB = dot(i.b, i.b) > 1e-6 ? normalize(i.b) : normalize(cross(N, safeT));
                float3x3 TBN = float3x3(safeT, safeB, N);
                float3 viewTS = mul(TBN, Vd);
                float2 uv = irisUV;
                float2 d = uv - 0.5;
                float r0 = length(d);
                float irisMask = saturate((0.48 - r0) / 0.48);
                uv = uv - viewTS.xy * _Parallax * irisMask;
                d = uv - 0.5; float r = length(d); float ang = atan2(d.y, d.x);
                float pupil = saturate((_PupilRadius - r) / max(1e-3, _PupilRadius * 0.15));
                float inIris = saturate((_IrisRadius - r) / max(1e-3, _IrisRadius - _PupilRadius));
                bool useTex = _UseEyeTex > 0.5 || _IrisHard > 0.5;   // r3.2: _IrisHard 0 = legacy bit for bit
                if (_IrisHard > 0.5) inIris = 1.0 - smoothstep(_IrisRadius - _LimbalWidth * 0.5, _IrisRadius + _LimbalWidth * 0.25, r);   // an atlas iris is a disc, not the procedural pupil->iris ramp (the ramp fades it to sclera over r 0.07..0.14)
                float limbal = smoothstep(_IrisRadius - _LimbalWidth, _IrisRadius, r) * (1.0 - smoothstep(_IrisRadius, _IrisRadius + _LimbalWidth * 0.5, r));
                float fibers = 0.55 + 0.25 * sin(ang * 28.0) + 0.15 * sin(ang * 61.0 + 1.7) + 0.1 * sin(ang * 11.0);
                float collar = smoothstep(0.18, 0.22, r) * smoothstep(0.30, 0.24, r);
                float3 iris = _IrisColor.rgb * (0.65 + 0.45 * fibers) * (1.0 + 0.35 * collar);
                if (useTex) {
                    float3 et = SAMPLE_TEXTURE2D(_EyeTex, sampler_EyeTex, uv).rgb;
                    if (_EyeTexDecode > 0.5) et = lerp(et / 12.92, pow(abs((et + 0.055) / 1.055), 2.4), step(0.04045, et));   // r3.3: RGBA64 has no sRGB variant, so the sampler returns the stored sRGB code values
                    iris = lerp(iris, et * _IrisColor.rgb * 1.15, saturate(inIris));
                }
                float2 sunUV = normalize(float2(dot(L.direction, i.t), dot(L.direction, i.b)) + float2(1e-4, 1e-4));
                float caustic = saturate(dot(normalize(d + float2(1e-4, 1e-4)), -sunUV)) * saturate(inIris - pupil);
                iris += float3(0.35, 0.28, 0.12) * caustic * caustic * 0.35;
                float3 sclera = _ScleraColor.rgb * (0.92 + 0.08 * hash(uv * 40.0));
                sclera *= lerp(1.0, 0.82, saturate((uv.y - 0.55) * 3.0));
                sclera *= lerp(1.0, 0.68, saturate((i.uv.y - 0.56) * 4.0)); // r6b6 upper-lid AO
                // Back-hemisphere (nOS.z < 0) stays sclera-dark / hidden in socket
                float front = saturate(dot(N, Vd) * 3.0 + 0.35);
                float3 baseCol = lerp(sclera, iris, saturate(inIris) * front);
                baseCol = lerp(baseCol, float3(0.02, 0.02, 0.025), pupil * front);
                baseCol *= (1.0 - limbal * _LimbalDark * front);   // r3.5: 0.55 legacy; the ring centre is 74% sclera (inIris 0.26 at r = _IrisRadius), so 0.55 left it brighter than the iris
                float3 H = normalize(L.direction + Vd);
                float NoH = saturate(dot(N, H)); float NoV = saturate(dot(N, Vd)); float NoL = saturate(dot(N, L.direction));
                float rough = 0.012;
                float D = SV_D_GGX(NoH, rough);
                float Vis = SV_V_Smith(NoV, NoL, rough);
                float F = 0.025 + (1.0 - 0.025) * pow(1.0 - NoV, 5.0);
                float3 catchlight = min(D * Vis * F * L.color * L.shadowAttenuation * 2.5 * _Wetness * NoL, 6.0);
                float3 env = GlossyEnvironmentReflection(reflect(-Vd, N), rough, 1.0) * F * _Wetness;
                float3 eyeLight = max(SampleSH(N), float3(0.52, 0.52, 0.54)) * 0.85 + L.color * lerp(0.55, 1.0, L.shadowAttenuation) * (0.28 + 0.52 * NoL);
                float3 col = baseCol * eyeLight + catchlight * 0.65 + env * (0.04 * (1.0 - saturate(inIris) * 0.72));
                [branch] if (_CorneaEnvIn > 0.0)   // r3.5: = the URP Lit cornea's indirect specular (smooth 0.76 -> perceptual roughness 0.24, F0 0.04, grazing 0.80, Pow4 Fresnel, preserveSpec),
                {                                  // which veiled the pupil with sky (dev6 solve: +0.012/0.020/0.034 scene). Same sky on iris + sclera, none on the pupil.
                    float fr = 1.0 - NoV; fr *= fr; fr *= fr;
                    col += GlossyEnvironmentReflection(reflect(-Vd, N), 0.24, 1.0) * (0.04 + 0.76 * fr) * _CorneaEnvIn * (1.0 - pupil * front);
                }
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
            float4 _ScleraColor, _IrisColor, _EyeTex_ST; float _PupilRadius, _IrisRadius, _LimbalWidth, _Parallax, _Wetness, _UseEyeTex, _IrisUVScale, _IrisHard, _EyeTexDecode, _CorneaEnvIn, _LimbalDark;
            CBUFFER_END
            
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
            float4 _ScleraColor, _IrisColor, _EyeTex_ST; float _PupilRadius, _IrisRadius, _LimbalWidth, _Parallax, _Wetness, _UseEyeTex, _IrisUVScale, _IrisHard, _EyeTexDecode, _CorneaEnvIn, _LimbalDark;
            CBUFFER_END
            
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
                
                return 0;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
