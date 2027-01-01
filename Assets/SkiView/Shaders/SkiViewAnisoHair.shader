// r12-ponysway (Sol, Dec 5 2026): vertex sway of the LINNET card ponytail, off unless _PonySway = 1 (see r12-ponytail-sway/PROPOSAL.md). Otherwise output is bit-identical to 52ab6682.
// 6d2n (Diego, Nov 27 2026): 8bca2835 + _UseVertexColor / _AmbFloor / _StrandAlongV (defaults = legacy). Holly 6d2n 3.3/3.4 + v4-6d2n README step 6.
Shader "SkiView/AnisoHair"
{
    Properties
    {
        _BaseMap ("Albedo", 2D) = "white" {}
        _BaseColor ("Color", Color) = (0.22, 0.14, 0.08, 1)
        _BumpMap ("Normal", 2D) = "bump" {}
        _MaskMS ("Mask (A = smoothness)", 2D) = "white" {}
        _Shift ("Primary Shift", Range(-0.2,0.2)) = -0.05
        _Shift2 ("Secondary Shift", Range(-0.2,0.2)) = 0.09
        _SpecExp1 ("Primary Exp", Float) = 48
        _SpecExp2 ("Secondary Exp", Float) = 16
        _SpecIntensity ("Spec Intensity", Range(0,4)) = 0.28
        _Wetness ("Wetness", Range(0,1)) = 0.55
        _HairWetDarken ("PROPOSAL v5: hair albedo multiply at full _Wetness (1 = off, identical output)", Range(0.5,1)) = 1
        _HairWetSpecExpGain ("PROPOSAL v5: extra primary exponent gain x _Wetness (0 = off, identical output)", Range(0,2)) = 0
        _AlphaClip ("Alpha Clip", Float) = 0
        _Cutoff ("Cutoff", Range(0,1)) = 0.35
        // ---- 6d2n (Holly 6d2n 3.3/3.4): defaults = 8bca2835 output
        _UseVertexColor ("6d2n per-card vertex colour: R root->tip value, G clump jitter, B depth AO (0 = off)", Float) = 0
        _AlphaToMask ("6d2n alpha-to-coverage (set by C# only when the target has MSAA)", Float) = 0
        _AmbFloor ("6d2n ambient floor (legacy 0.44; Holly OSPREY 0.25-0.30)", Range(0,1)) = 0.44
        // ---- r12-ponysway: _PonySway 0 = identical output (default). _PonyWeightSrc 0 = head-space distance from _SkiPonyTie/_SkiPonyAxis, 1 = vertex colour A root 0 -> tip 1 (Holly r3 / KESTREL bake). Shader default is 0; C# sets 1 for LINNET and KESTREL unless a manifest float overrides (including 0).
        _PonySway ("r12 ponytail sway enable (0 = off, identical output; C# sets 1 on the hair CARDS material only)", Float) = 0
        _PonyWeightSrc ("r12 sway weight source: 0 head-space distance (override / unbaked), 1 vertex colour A (bake)", Float) = 0
        _StrandAlongV ("6d2n strands run along UV V: T = cross(N, T) (1 = OSPREY cards, 0 = cap re-UV'd along U / legacy)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="AlphaTest" "RenderPipeline"="UniversalPipeline" }
        HLSLINCLUDE
        // r12-ponysway. Globals are written once per frame by SkiViewGame.PonySway12.cs (skier only). All zero = no sway.
        float4 _SkiPonySway;   // xyz: tip offset, world space (m)
        float4 _SkiPonyTie;    // xyz: tie point, world;  w: |axis|^2 (world)
        float4 _SkiPonyAxis;   // xyz: axis / |axis|^2 (world; dot(q, .) = t in 0..1 tie->tip);  w: StartT (rigid fraction)
        float4 _SkiPonyGate;   // x: lateral gate lo (m), y: hi (m), z: 1/(hi-lo), w: 1/(1-StartT)
        // World-space displacement for one vertex. ws = skinned world position BEFORE displacement. on / src = the material floats.
        // on < 0.5 returns at once (uniform branch): the cap, head and every other AnisoHair user pay one compare.
        float3 SV_PonySway(float3 ws, float vcA, float on, float src)
        {
            [branch] if (on < 0.5) return float3(0.0, 0.0, 0.0);
            float w = vcA;                                                       // src 1: Holly r3 bake, root 0 -> tip 1, 0 on cap and hairline fuzz
            [branch] if (src < 0.5)                                              // src 0: skinned hair is 100% Head, so world -> tie/axis space IS head space
            {
                float3 q = ws - _SkiPonyTie.xyz;
                float t = dot(q, _SkiPonyAxis.xyz);
                float lat = sqrt(max(dot(q, q) - t * t * _SkiPonyTie.w, 0.0));
                w = saturate((t - _SkiPonyAxis.w) * _SkiPonyGate.w) * saturate((_SkiPonyGate.y - lat) * _SkiPonyGate.z);
            }
            w *= w;                                                              // cantilever bend: offset grows ~ s^2 from the rigid root
            return _SkiPonySway.xyz * w;
        }
        ENDHLSL
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            ZWrite On
            Cull Off
            AlphaToMask [_AlphaToMask]
            HLSLPROGRAM

            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ LOD_FADE_CROSSFADE   // r12-mhheads: dithered LOD cross-fade (bar 9edd6347 no-pop at LOD1->LOD2, Phone-L)
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            float4 _SVSkierCover;
            float _SVWaterClipY;

            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST; float4 _BaseColor; float _Shift, _Shift2, _SpecExp1, _SpecExp2, _SpecIntensity, _Wetness, _AlphaClip, _Cutoff; float _UseVertexColor, _AmbFloor, _AlphaToMask, _StrandAlongV, _HairWetDarken, _HairWetSpecExpGain, _PonySway, _PonyWeightSrc;
            CBUFFER_END
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_MaskMS); SAMPLER(sampler_MaskMS);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            struct A { float4 posOS:POSITION; float3 nOS:NORMAL; float4 tOS:TANGENT; float2 uv:TEXCOORD0; float4 vc:COLOR; };
            struct V { float4 cs:SV_POSITION; float2 uv:TEXCOORD0; float3 ws:TEXCOORD1; float3 n:TEXCOORD2; float3 t:TEXCOORD3; float fog:TEXCOORD4; float4 shadowCoord:TEXCOORD5; float4 vc:TEXCOORD6; };
            float3 SV_ShiftTangent(float3 T, float3 N, float shift){ return normalize(T + N * shift); }
            float SV_StrandSpec(float3 T, float3 H, float expn){
                float ToH = dot(T, H); float sinTH = sqrt(max(0.0, 1.0 - ToH * ToH));
                float dirAtten = smoothstep(-1.0, 0.0, ToH);
                return dirAtten * pow(sinTH, expn);
            }
            V vert(A i){
                V o; VertexPositionInputs p = GetVertexPositionInputs(i.posOS.xyz);
                p.positionWS += SV_PonySway(p.positionWS, i.vc.a, _PonySway, _PonyWeightSrc); p.positionCS = TransformWorldToHClip(p.positionWS);   // r12-ponysway
                VertexNormalInputs nn = GetVertexNormalInputs(i.nOS, i.tOS);
                o.cs = p.positionCS; o.ws = p.positionWS; o.n = nn.normalWS; o.t = nn.tangentWS;
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap); o.fog = ComputeFogFactor(o.cs.z);
                o.shadowCoord = TransformWorldToShadowCoord(o.ws); o.vc = i.vc; return o;
            }
            half4 frag(V i) : SV_Target {
                #ifdef LOD_FADE_CROSSFADE
                LODFadeCrossFade(i.cs);   // first: dither out before any clip/lighting work
                #endif
                if (_SVSkierCover.w > 0.05 && i.ws.y < _SVWaterClipY) discard;
                float4 albedoTex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                float outA = 1.0;
                if (_AlphaToMask > 0.5) { float aw = max(fwidth(albedoTex.a), 1e-4); outA = saturate((albedoTex.a - _Cutoff) / aw + 0.5); clip(albedoTex.a - 0.02); }   // 6d2n A2C: sharpened coverage (MSAA targets only)
                else if (_AlphaClip > 0.5) clip(albedoTex.a - _Cutoff);
                float lum = dot(albedoTex.rgb, float3(0.33, 0.34, 0.33));
                float strand = clamp(lerp(0.82, 1.12, lum), 0.78, 1.15) * (0.95 + 0.05 * sin(i.uv.x * 180.0 + sin(i.uv.y * 24.0) * 2.0));
                float3 baseRgb = _BaseColor.rgb * strand * lerp(1.0, _HairWetDarken, _Wetness);
                float vAO = 1.0;
                if (_UseVertexColor > 0.5) { baseRgb *= i.vc.r * (1.0 + (i.vc.g - 0.5) * 0.08); vAO = i.vc.b; }   // 6d2n: card value / clump jitter / depth AO
                float3 N = normalize(i.n + float3(0, 1e-5, 0));
                float3 fallbackT = cross(N, abs(N.y) < 0.92 ? float3(0, 1, 0) : float3(1, 0, 0));
                float3 T = dot(i.t, i.t) > 1e-6 ? normalize(i.t) : normalize(fallbackT);
                if (_StrandAlongV > 0.5) T = normalize(cross(N, T));   // 6d2n Holly v4: card strands run along V, so the Kajiya-Kay tangent turns 90 deg about N
                float shiftNoise = (frac(sin(i.uv.y * 140.17) * 43758.5) - 0.5) * 0.08;
                float shiftG = SAMPLE_TEXTURE2D(_MaskMS, sampler_MaskMS, i.uv).g;   // hair v8: MaskMS.G = per-strand shift map (128 = none)
                shiftNoise += (shiftG - 0.5) * 0.16 * step(0.02, shiftG) * step(shiftG, 0.98);   // G 0 (old maps) / 1 (white default, ponytail) = unchanged
                float3 Vd = normalize(GetWorldSpaceNormalizeViewDir(i.ws) + float3(0, 0, 1e-5));
                Light L = GetMainLight(i.shadowCoord); float3 H = normalize(L.direction + Vd + float3(0, 1e-5, 0));
                float3 T1 = SV_ShiftTangent(T, N, _Shift + shiftNoise);
                float3 T2 = SV_ShiftTangent(T, N, _Shift2 + shiftNoise);
                float smooth = SAMPLE_TEXTURE2D(_MaskMS, sampler_MaskMS, i.uv).a;   // r6b21: MaskMS.A smoothness (white default = unchanged)
                float s1 = SV_StrandSpec(T1, H, _SpecExp1 * (1.0 + (0.5 + _HairWetSpecExpGain) * _Wetness) * lerp(0.5, 1.0, smooth));
                float s2 = SV_StrandSpec(T2, H, _SpecExp2 * lerp(0.5, 1.0, smooth));
                float wrap = lerp(0.58, 1.12, saturate(dot(N, L.direction) * 0.5 + 0.5));
                float shA = lerp(0.72, 1.0, L.shadowAttenuation);
                float backScatter = pow(saturate(dot(Vd, -L.direction)), 2.0) * 0.34;
                float3 diff = baseRgb * (wrap * shA + backScatter) * L.color;
                float3 rim = baseRgb * pow(1.0 - saturate(dot(N, Vd)), 3.0) * 0.20 * L.color;
                float3 spec = (s1 * float3(1,0.98,0.94) * 0.38 + s2 * baseRgb * 1.15) * _SpecIntensity * L.color * shA * (0.55 + 0.35 * _Wetness) * lerp(0.35, 1.0, smooth);
                float3 ambHair = max(SampleSH(N), float3(0.44, 0.42, 0.39) * (_AmbFloor / 0.44)) * baseRgb * 0.74;   // 6d2n: floor scales with _AmbFloor (0.44 = legacy)
                diff *= vAO; ambHair *= vAO; spec *= lerp(1.0, vAO, 0.5);
                float3 col = diff + spec + rim + ambHair;
                col = MixFog(col, i.fog);
                return half4(col, outA);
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
            Cull Off
            HLSLPROGRAM
            #pragma vertex vsh
            #pragma fragment fsh
            #pragma multi_compile _ LOD_FADE_CROSSFADE   // r12-mhheads: dithered LOD cross-fade (bar 9edd6347 no-pop at LOD1->LOD2, Phone-L)
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST; float4 _BaseColor; float _Shift, _Shift2, _SpecExp1, _SpecExp2, _SpecIntensity, _Wetness, _AlphaClip, _Cutoff; float _UseVertexColor, _AmbFloor, _AlphaToMask, _StrandAlongV, _HairWetDarken, _HairWetSpecExpGain, _PonySway, _PonyWeightSrc;
            CBUFFER_END
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            float3 _LightDirection; float3 _LightPosition;
            struct A { float4 pos : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; float4 vc : COLOR; };
            struct V { float4 cs : SV_POSITION; float2 uv : TEXCOORD0; float3 ws : TEXCOORD1; };
            V vsh(A v)
            {
                V o; float3 ws = TransformObjectToWorld(v.pos.xyz); ws += SV_PonySway(ws, v.vc.a, _PonySway, _PonyWeightSrc); o.ws = ws; o.uv = v.uv;   // r12-ponysway: same offset in every pass (no depth / shadow mismatch)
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
                #ifdef LOD_FADE_CROSSFADE
                LODFadeCrossFade(i.cs);   // first: dither out before any clip/lighting work
                #endif
                if (_AlphaClip > 0.5) clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv * _BaseMap_ST.xy + _BaseMap_ST.zw).a - _Cutoff);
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
            Cull Off
            HLSLPROGRAM
            #pragma vertex vsh
            #pragma fragment fsh
            #pragma multi_compile _ LOD_FADE_CROSSFADE   // r12-mhheads: dithered LOD cross-fade (bar 9edd6347 no-pop at LOD1->LOD2, Phone-L)
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST; float4 _BaseColor; float _Shift, _Shift2, _SpecExp1, _SpecExp2, _SpecIntensity, _Wetness, _AlphaClip, _Cutoff; float _UseVertexColor, _AmbFloor, _AlphaToMask, _StrandAlongV, _HairWetDarken, _HairWetSpecExpGain, _PonySway, _PonyWeightSrc;
            CBUFFER_END
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            float3 _LightDirection; float3 _LightPosition;
            struct A { float4 pos : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; float4 vc : COLOR; };
            struct V { float4 cs : SV_POSITION; float2 uv : TEXCOORD0; float3 ws : TEXCOORD1; };
            V vsh(A v)
            {
                V o; float3 ws = TransformObjectToWorld(v.pos.xyz); ws += SV_PonySway(ws, v.vc.a, _PonySway, _PonyWeightSrc); o.ws = ws; o.uv = v.uv;   // r12-ponysway: same offset in every pass (no depth / shadow mismatch)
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
                #ifdef LOD_FADE_CROSSFADE
                LODFadeCrossFade(i.cs);   // first: dither out before any clip/lighting work
                #endif
                if (_AlphaClip > 0.5) clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv * _BaseMap_ST.xy + _BaseMap_ST.zw).a - _Cutoff);
                return 0;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
