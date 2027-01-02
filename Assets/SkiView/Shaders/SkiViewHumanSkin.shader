// 6d2n6 (Diego, Nov 27 2026): body-only _N6S6 (Justin 6d2n5 A2 + Colin NOTE-A2): dry base-lobe smoothness capped at _N6S6SmoothMax (face-equivalent ~0.44 perceptual);
//   wetness age-faded (t0 full -> _N6S6WetTail at _N6S6FadeS) on every wet term; coat roughness widens with age (hard core t0 only). _N6S6 0 = exact 6d2n5 (face never sets it).
// 6d2n5 (Diego, Nov 27 2026): wiring fix behind _N6S5* (all default 0 -> exact 6d2n4 aba4deee output). Root cause: the 6d2n4 view sheen used roughC 0.07 (GGX a 0.0049, ~0.18 deg lobe, <1 px)
//   and was clamped at 8 BEFORE x _N6WetViewGain, so gain only scaled already-white sub-pixel spikes. 6d2n5: own lobe roughness + radiance, clamp before gain/radiance,
//   _N6DropNrm slot age-faded (Holly bead normal, 2nd octave), _N6S5Debug 1 sheen-only / 2 world normal / 3 normal map only.
// 6d2n4 (Diego, Nov 27 2026): Holly v4e wet hook (SmoothCap 0.93 / CoatSmooth 0.94 / FilmDarken 0.85 / fill roughC + TIGHT D) + optional view sheen behind SKIVIEW_SKIN6N4_*. SKIVIEW_SKIN6N4=0 is v4e hook only (not exact 6d2n3). 6d2n3: + _N6WetFill. 6d2n: e5e254fb + per-material _N6*. Justin 6d2m brief #2, Holly v4e.
Shader "SkiView/HumanSkin"
{
    Properties
    {
        _BaseMap ("Albedo", 2D) = "white" {}
        _BaseColor ("Color", Color) = (0.86, 0.68, 0.55, 1)
        _BumpMap ("Normal", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Float) = 1
        _MetallicGlossMap ("Mask (R metallic, A smooth)", 2D) = "white" {}
        _Smoothness ("Smoothness", Range(0,1)) = 0.45
        _Metallic ("Metallic", Range(0,1)) = 0
        _SSSStrength ("SSS Strength", Range(0,2)) = 1.0
        _Thickness ("Transmittance Thickness", Range(0,2)) = 0.55
        _Wetness ("Lake Wetness", Range(0,1)) = 0.38
        _PoreScale ("Pore Scale", Float) = 180
        _PoreStrength ("Pore Strength", Range(0,1)) = 0.22
        _ClipHeadUV ("Clip Head (plane)", Float) = 0
        _TransMaskG ("Transmittance x MaskMS.G (OSPREY only; 0 = off)", Float) = 0
        _HeadClipPlane ("Head Clip Plane WS", Vector) = (0,1,0,-100000)
        _HeadClipOrigin ("Head Clip Origin & Radius WS", Vector) = (0,10000,0,0.132)
        // ---- 6d2n (Justin macro brief #2 + Holly 6d2n 1.5). EVERY toggle defaults 0 -> output identical to e5e254fb (legacy head/roster untouched).
        _N6SSS ("6d2n SSS: albedo-tinted thickness transmission (0 = legacy rust rim)", Float) = 0
        _N6ThickSel ("6d2n thickness channel (MaskMS dot)", Vector) = (0,1,0,0)
        _N6ThickFloor ("6d2n thickness floor where mask = 0", Range(0,1)) = 0
        _N6ScatterTint ("6d2n scatter tint (x albedo chroma)", Color) = (1.0, 0.45, 0.32, 1)
        _N6ScatterGain ("6d2n scatter gain", Range(0,2)) = 0.45
        _N6Cavity ("6d2n cavity/AO from MaskMS (0 = off)", Float) = 0
        _N6CavSel ("6d2n cavity channel (MaskMS dot)", Vector) = (0,0,1,0)
        _N6CavDiffuse ("6d2n cavity -> diffuse+ambient", Range(0,1)) = 0.6
        _N6CavSpec ("6d2n cavity -> spec occlusion", Range(0,1)) = 1.0
        _N6Detail ("6d2n tiling detail normal (0 = off)", Float) = 0
        _N6DetailMap ("6d2n detail normal", 2D) = "bump" {}
        _N6DetailTiling ("6d2n detail tiling", Float) = 6
        _N6DetailScale ("6d2n detail scale", Range(0,2)) = 0.35
        _N6DetailWetDamp ("PROPOSAL v5: wet damps _N6Detail strength (0 = off, identical output)", Range(0,1)) = 0
        _N6Wet ("6d2n water film: probe-driven, not NoL-gated (0 = legacy lobes)", Float) = 0
        _N6WetLobe ("6d2n-r2 masked wet sun+env lobes on the film path (0 = 6d2n film only)", Float) = 0
        _N6WetFill ("6d2n3 wet lobe on the front chest/face fill (0 = 6d2n2)", Float) = 0
        _N6WetFillGain ("6d2n3 wet fill lobe gain", Range(0,4)) = 1
        _N6WetLook ("6d2n4 wet look (0 = exact 6d2n3)", Float) = 0
        _N6WetSmooth ("6d2n4 wet smoothness in wet-mask zones", Range(0.5,0.97)) = 0.88
        _N6WetDarken ("6d2n4 albedo multiply in wet-mask zones", Range(0.7,1)) = 0.88
        _N6WetMaskGain ("6d2n4 wet-mask gain (cancels 0.5x face lock)", Range(0.5,3)) = 1.8
        _N6WetView ("6d2n4 view-facing wet sheen", Float) = 0
        _N6WetViewGain ("6d2n4 view sheen gain", Range(0,4)) = 0.70
        _N6WetViewUp ("6d2n4 view sheen tilt up, degrees", Range(-20,40)) = 8
        _N6DropNrm ("6d2n4 droplet detail normal", Float) = 0
        _N6DropNrmTiling ("6d2n4 droplet normal tiling", Range(1,64)) = 12
        _N6DropNrmScale ("6d2n4 droplet normal strength", Range(0,2)) = 0.45
        _N6S5 ("6d2n5 view sheen wiring (0 = exact 6d2n4)", Float) = 0
        _N6S5SheenI ("6d2n5 view sheen radiance", Range(0,16)) = 4
        _N6S5SheenRough ("6d2n5 view sheen perceptual roughness", Range(0.08,0.6)) = 0.26
        _N6S5SheenClamp ("6d2n5 lobe clamp (before radiance x gain)", Range(0.1,8)) = 2
        _N6S5Drop ("6d2n5 age-fade the _N6DropNrm bead slot", Float) = 0
        _N6S5Debug ("6d2n5 debug: 0 off, 1 sheen only, 2 world normal, 3 normal map only", Float) = 0
        _N6S6 ("6d2n6 body skin: matte dry + age-faded wet (0 = exact 6d2n5)", Float) = 0
        _N6S6SmoothMax ("6d2n6 body base smoothness cap (mask.a x _Smoothness)", Range(0,1)) = 0.38
        _N6S6WetTail ("6d2n6 body wetness left at _N6S6FadeS (x _Wetness)", Range(0,1)) = 0.10
        _N6S6FadeS ("6d2n6 body wet fade seconds (_WetAge)", Range(0.5,30)) = 6
        _N6S6CoatT0 ("6d2n6 body coat smoothness at age 0", Range(0,1)) = 0.93
        _N6S6CoatSoft ("6d2n6 body coat smoothness once faded", Range(0,1)) = 0.75
        _N6WetSel ("6d2n wet mask channel (MaskMS dot; legacy = A/0.70)", Vector) = (0,0,0,1)
        _N6WetSelScale ("6d2n wet mask scale", Float) = 1.4285714
        _N6FilmDarken ("6d2n film albedo darken at full wet", Range(0.5,1)) = 0.92
        _N6CoatIOR ("6d2n water IOR", Float) = 1.33
        _N6CoatSmooth ("6d2n film smoothness", Range(0,1)) = 0.92
        _N6SmoothCap ("6d2n film smoothness cap (face: 0.80)", Range(0,1)) = 1
        _N6GrazeGain ("6d2n grazing env gain (backlit sheen)", Range(0,2)) = 1
        _WetAge ("6d2n seconds since last immersion (drives droplets)", Float) = 0
        _N6Droplets ("6d2n droplets (0 = off)", Float) = 0
        _N6DropletMap ("6d2n droplet normal", 2D) = "bump" {}
        _N6DropNrmMap ("6d2n4 droplet / bead normal (neutral until Holly)", 2D) = "bump" {}
        _N6DropletTiling ("6d2n droplet tiling", Float) = 14
        _N6DropletFadeS ("6d2n droplet fade (s)", Float) = 6
        // ---- skier-realism-r1 (Colin, Dec 11 2026). _R1On 0 (default) -> exact dev16 output. Set at runtime by SkiSkierLookR1.cs (SKIVIEW_SKIERLOOK_R1=0 = off).
        _R1On ("r1 realism: skin micro-roughness + micro-normal + warm wrap + spray-band wetness (0 = dev16)", Float) = 0
        _R1RoughDry ("r1 dry skin perceptual roughness floor", Range(0.3,0.8)) = 0.56
        _R1SpecGain ("r1 dry base lobe gain", Range(0,1)) = 0.70
        _R1MicroScale ("r1 micro-normal tiling (uv)", Float) = 620
        _R1MicroStr ("r1 micro-normal strength", Range(0,0.5)) = 0.10
        _R1Wrap ("r1 terminator absorption RGB (warm shadow edge)", Vector) = (0.0, 0.14, 0.22, 0)
        _R1TermGain ("r1 red terminator band gain", Range(0,1)) = 0.22
        _R1BodyWetScale ("r1 x _Wetness outside the spray band (idle film)", Range(0,1)) = 0.15
        _R1BandWet ("r1 wetness inside the spray band", Range(0,1)) = 0.75
        _R1WetTopM ("r1 spray band top above water (m)", Float) = 0.42
        _R1WetFadeM ("r1 spray band fade height (m)", Float) = 0.30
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
            #pragma multi_compile _ LOD_FADE_CROSSFADE   // r12-mhheads: dithered LOD cross-fade (bar 9edd6347 no-pop at LOD1->LOD2, Phone-L)
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"

            // 6d2n globals (NOT in UnityPerMaterial — Shader.SetGlobalVector). Chest fill already
            // writes _SV211FillDir/Col; sun rim writes _SV211RimDir/Col. HumanSkin has no
            // GetAdditionalLight loop, so a URP layer-7 Light never reaches this shader on its own.
            float4 _SV211FillDir, _SV211FillCol;   // xyz = to-light, w = on; rgb = pre-multiplied intensity
            float4 _SV211RimDir,  _SV211RimCol;
            float _R1WaterY;   // skier-realism-r1 global: water surface Y under the skier (SkiSkierLookR1, Shader.SetGlobalFloat)
            float4 _SVSkierCover;   // w > 0 during the deep-water sit and the vest float
            float _SVWaterClipY;

            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST; float4 _BaseColor; float _BumpScale, _Smoothness, _Metallic;
            float _SSSStrength, _Thickness, _Wetness, _PoreScale, _PoreStrength, _ClipHeadUV, _TransMaskG; float4 _HeadClipPlane; float4 _HeadClipOrigin;
            float _N6SSS, _N6ThickFloor, _N6ScatterGain, _N6Cavity, _N6CavDiffuse, _N6CavSpec, _N6Detail, _N6DetailTiling, _N6DetailScale, _N6Wet, _N6WetSelScale, _N6FilmDarken, _N6CoatIOR, _N6CoatSmooth, _N6SmoothCap, _N6GrazeGain, _WetAge, _N6Droplets, _N6DropletTiling, _N6DropletFadeS, _N6WetLobe, _N6WetFill, _N6WetFillGain, _N6WetLook, _N6WetSmooth, _N6WetDarken, _N6WetMaskGain, _N6WetView, _N6WetViewGain, _N6WetViewUp, _N6DropNrm, _N6DropNrmTiling, _N6DropNrmScale, _N6S5, _N6S5SheenI, _N6S5SheenRough, _N6S5SheenClamp, _N6S5Drop, _N6S5Debug, _N6S6, _N6S6SmoothMax, _N6S6WetTail, _N6S6FadeS, _N6S6CoatT0, _N6S6CoatSoft, _N6DetailWetDamp;
            float4 _N6ThickSel, _N6ScatterTint, _N6CavSel, _N6WetSel;
            float _R1On, _R1RoughDry, _R1SpecGain, _R1MicroScale, _R1MicroStr, _R1TermGain, _R1BodyWetScale, _R1BandWet, _R1WetTopM, _R1WetFadeM; float4 _R1Wrap;   // skier-realism-r1 (same layout in all 3 passes: SRP Batcher)
            CBUFFER_END
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            TEXTURE2D(_MetallicGlossMap); SAMPLER(sampler_MetallicGlossMap);
            TEXTURE2D(_N6DetailMap); SAMPLER(sampler_N6DetailMap);
            TEXTURE2D(_N6DropletMap); SAMPLER(sampler_N6DropletMap);
            TEXTURE2D(_N6DropNrmMap); SAMPLER(sampler_N6DropNrmMap);

            struct A { float4 posOS:POSITION; float3 nOS:NORMAL; float4 tOS:TANGENT; float2 uv:TEXCOORD0; };
            struct V { float4 cs:SV_POSITION; float2 uv:TEXCOORD0; float3 ws:TEXCOORD1; float3 n:TEXCOORD2; float3 t:TEXCOORD3; float3 b:TEXCOORD4; float fog:TEXCOORD5; float4 shadowCoord:TEXCOORD6; };

            float SV_D_GGX(float NoH, float rough) {
                float a = rough * rough; float a2 = a * a; float d = NoH * NoH * (a2 - 1.0) + 1.0;
                return a2 / max(1e-4, 3.14159265 * d * d);
            }
            // 6d2n4: same GGX with a 1e-8 floor. SV_D_GGX's 1e-4 floor caps peak D at a2/1e-4, so smoothness >~0.70 cannot form a tight sheen.
            // Used only on the _N6WetLook path; 6d2n3 output is unchanged.
            float SV_D_GGX_TIGHT(float NoH, float rough) {
                float a = rough * rough; float a2 = a * a; float d = NoH * NoH * (a2 - 1.0) + 1.0;
                return a2 / max(1e-8, 3.14159265 * d * d);
            }
            float SV_V_Smith(float NoV, float NoL, float rough) {
                float a = rough * rough;
                return 0.5 / max(1e-4, NoL * (NoV * (1.0 - a) + a) + NoV * (NoL * (1.0 - a) + a));
            }
            float3 SV_F_Schlick(float3 f0, float VoH) { return f0 + (1.0 - f0) * pow(1.0 - VoH, 5.0); }
            float hash21(float2 p){ return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float poreN(float2 uv){
                float2 g = floor(uv); float2 f = frac(uv);
                float a = hash21(g), b = hash21(g + float2(1,0)), c = hash21(g + float2(0,1)), d = hash21(g + float2(1,1));
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(a,b,u.x), lerp(c,d,u.x), u.y);
            }
            V vert(A i){
                V o; VertexPositionInputs p = GetVertexPositionInputs(i.posOS.xyz);
                VertexNormalInputs nn = GetVertexNormalInputs(i.nOS, i.tOS);
                o.cs = p.positionCS; o.ws = p.positionWS; o.n = nn.normalWS; o.t = nn.tangentWS; o.b = nn.bitangentWS;
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap); o.fog = ComputeFogFactor(o.cs.z);
                o.shadowCoord = TransformWorldToShadowCoord(o.ws); return o;
            }
            half4 frag(V i) : SV_Target {
                #ifdef LOD_FADE_CROSSFADE
                LODFadeCrossFade(i.cs);   // first: dither out before any clip/lighting work
                #endif
                // Chest-deep sit and vest float: hide skin below the waterline. The lake shader alone leaves the body drawn on top.
                if (_SVSkierCover.w > 0.05 && i.ws.y < _SVWaterClipY) discard;
                // r6b5: head-only clip = world plane at mid-neck along head up (set per frame by SkierHeadClip); legacy head neck extends below it into the vest collar
                if (_ClipHeadUV > 0.5) { float3 dClip = i.ws - _HeadClipOrigin.xyz; float hClip = dot(_HeadClipPlane.xyz, dClip); float3 rClip = dClip - _HeadClipPlane.xyz * hClip; if (hClip > 0.0 && hClip < 0.30 && dot(rClip, rClip) < _HeadClipOrigin.w * _HeadClipOrigin.w) discard; }
                float4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                float4 mask = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, i.uv);
                float metallic = mask.r * _Metallic;
                float smoothBase = mask.a * _Smoothness;
                // 6d2n6 body (_N6S6): age fade + dry smoothness cap. _N6S6 0 -> s6Age 0, wk6 1, wetness == _Wetness, smoothBase unchanged (exact 6d2n5).
                float s6Age = (_N6S6 > 0.5) ? saturate(_WetAge / max(0.1, _N6S6FadeS)) : 0.0;
                float wetness = _Wetness * ((_N6S6 > 0.5) ? lerp(1.0, _N6S6WetTail, s6Age) : 1.0);
                if (_N6S6 > 0.5) smoothBase = min(smoothBase, _N6S6SmoothMax);
                // r1: water sheen only where spray hits. Idle film x _R1BodyWetScale; the band from the water line up to _R1WetTopM (shins/knees, the
                //   spray sheet height at 38 off) stays wet. Fall pulses from WetnessDriver raise _Wetness itself, so a full-body soak still reads wet.
                float r1Band = 0.0;
                if (_R1On > 0.5) { r1Band = saturate((_R1WaterY + _R1WetTopM - i.ws.y) / max(0.05, _R1WetFadeM)); wetness = max(wetness * _R1BodyWetScale, _R1BandWet * r1Band * saturate(wetness * 4.0)); }
                float3 nTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv), _BumpScale);
                float3 nMap5 = nTS;   // 6d2n5 debug 3: the normal map alone (texture vs lighting split for the shoulder bands)
                // 6d2n4: early wet mask so pores shrink and the droplet slot can scale with wetness. Identical to the later wetM when _N6WetLook=0.
                float wetM0 = 0.0;
                if (_N6Wet > 0.5)
                    wetM0 = saturate(wetness * saturate(dot(mask, _N6WetSel) * _N6WetSelScale));
                if (_N6WetLook > 0.5)
                    wetM0 = saturate(wetM0 * _N6WetMaskGain);
                float2 pu = i.uv * _PoreScale;
                float p0 = poreN(pu), px = poreN(pu + float2(0.02,0)), py = poreN(pu + float2(0,0.02));
                float poreW = (_N6WetLook > 0.5) ? lerp(1.0, 0.25, wetM0) : (0.5 + 0.5 * wetness);
                nTS.xy += float2(p0 - px, p0 - py) * _PoreStrength * poreW;
                float r1Cav = 1.0;
                if (_R1On > 0.5) {   // r1: two-octave skin micro-relief (pores + fine creases); breaks the broad sun lobe into skin-like grain. Damped where wet (film fills it).
                    float2 mu = i.uv * _R1MicroScale; float2 mv = mu * 2.71 + 17.3;
                    float m0 = poreN(mu), mx = poreN(mu + float2(0.35, 0)), my = poreN(mu + float2(0, 0.35));
                    float q0 = poreN(mv), qx = poreN(mv + float2(0.35, 0)), qy = poreN(mv + float2(0, 0.35));
                    float r1W = _R1MicroStr * (1.0 - 0.6 * saturate(wetness));
                    nTS.xy += (float2(m0 - mx, m0 - my) * 0.65 + float2(q0 - qx, q0 - qy) * 0.35) * r1W;
                    r1Cav = lerp(1.0, 0.55 + 0.45 * m0, 0.6);   // pore cavity -> specular occlusion
                }
                if (_N6Detail > 0.5) { float3 dn = UnpackNormalScale(SAMPLE_TEXTURE2D(_N6DetailMap, sampler_N6DetailMap, i.uv * _N6DetailTiling), _N6DetailScale * (1.0 - _N6DetailWetDamp * wetM0)); nTS = float3(nTS.xy + dn.xy, nTS.z * dn.z); }   // 6d2n whiteout blend
                if (_N6Droplets > 0.5) { float dw = saturate(1.0 - _WetAge / max(0.1, _N6DropletFadeS)) * wetness; float3 dd = UnpackNormalScale(SAMPLE_TEXTURE2D(_N6DropletMap, sampler_N6DropletMap, i.uv * _N6DropletTiling), dw); nTS = float3(nTS.xy + dd.xy, nTS.z * dd.z); }
                if (_N6WetLook > 0.5 && _N6DropNrm > 0.5) { float ds = _N6DropNrmScale * wetM0; if (_N6S5Drop > 0.5) ds *= saturate(1.0 - _WetAge / max(0.1, _N6DropletFadeS)); float3 dd4 = UnpackNormalScale(SAMPLE_TEXTURE2D(_N6DropNrmMap, sampler_N6DropNrmMap, i.uv * _N6DropNrmTiling), ds); nTS = float3(nTS.xy + dd4.xy, nTS.z * dd4.z); }
                nTS = normalize(nTS);
                float3 N = normalize(nTS.x * i.t + nTS.y * i.b + nTS.z * i.n);
                float3 Vd = normalize(GetWorldSpaceNormalizeViewDir(i.ws));
                Light L = GetMainLight(i.shadowCoord);
                float3 Ld = L.direction; float3 H = normalize(Ld + Vd);
                float NoL = saturate(dot(N, Ld)), NoV = saturate(dot(N, Vd)), NoH = saturate(dot(N, H)), VoH = saturate(dot(Vd, H));
                float nl = dot(N, Ld);
                float wL = saturate(nl * 0.5 + 0.5);
                float3 rimTint = float3(0.11, 0.045, 0.025);
                float3 scatCol = float3(0.85, 0.24, 0.10);
                if (_N6SSS > 0.5) {   // 6d2n: scatter colour follows the skin's own chroma (no rust on dark texels / under the hairline)
                    float lumA = max(1e-3, dot(albedo.rgb, float3(0.2126, 0.7152, 0.0722)));
                    float3 chroma = saturate(albedo.rgb / lumA * 0.5);
                    scatCol = chroma * _N6ScatterTint.rgb * 2.0;
                    rimTint = scatCol * 0.13;
                }
                float3 sss = lerp(float3(0.42, 0.36, 0.34), float3(1.0, 0.96, 0.93), smoothstep(0.0, 1.0, wL))
                           + (1.0 - abs(nl)) * rimTint * _SSSStrength;
                if (_R1On > 0.5) {   // r1: warm sub-surface terminator. Lit side (|nl| >= 0.5) is EXACTLY dev16 (keeps the r3.5 head/neck/body match);
                    //   toward the terminator G/B are absorbed (_R1Wrap.yz) and a red scatter band is added, so the shadow edge goes red-orange, not grey clay.
                    float tb = saturate(1.0 - abs(nl) * 2.0);
                    sss = sss * (1.0 - tb * _R1Wrap.rgb) + tb * _R1TermGain * _SSSStrength * float3(0.55, 0.12, 0.05);
                }
                float trans = pow(saturate(dot(Vd, -Ld + N * 0.35)), 3.5) * _Thickness * _SSSStrength;
                trans *= lerp(1.0, mask.g, _TransMaskG);   // v3e scalptint: OSPREY MaskMS.G = 0 under the hairline falloff (no rust transCol); other skins: _TransMaskG 0 = unchanged
                if (_N6SSS > 0.5) trans *= max(_N6ThickFloor, saturate(dot(mask, _N6ThickSel)));   // 6d2n: thin areas (ears/knuckles/knees) from MaskMS.G
                float3 transCol = scatCol * trans * L.color * L.shadowAttenuation * (_N6SSS > 0.5 ? _N6ScatterGain : 0.45);
                float cav = _N6Cavity > 0.5 ? saturate(dot(mask, _N6CavSel)) : 1.0;   // 6d2n: MaskMS.B cavity/AO
                float3 ambSkin = max(SampleSH(N), float3(0.15, 0.146, 0.15)) * 0.62;   // 6d2b-4 (Karthik 11:30): ambient floor 0.38 -> 0.15 (was 0.38,0.37,0.38; G ratio kept)
                float wetM = wetM0; float3 albD = albedo.rgb;
                if (_N6Wet > 0.5) { float film = (_N6WetLook > 0.5) ? _N6WetDarken : _N6FilmDarken; albD *= lerp(1.0, film, wetM); }   // 6d2n water film darkens; 6d2n4 uses _N6WetDarken
                float3 diffuse = albD * (1.0 - metallic) * (sss * L.color * lerp(0.58, 1.0, L.shadowAttenuation) + ambSkin);
                if (_N6Cavity > 0.5) diffuse *= lerp(1.0, cav, _N6CavDiffuse);
                float rough1 = max(0.08, lerp(0.44, 1.0 - smoothBase, 0.65));
                // 6d2n4 Diego add-on: only lerp the base skin lobe if SKIVIEW_SKIN6N4_SMOOTH set (_N6WetSmooth > 0.5). Holly v4e tightens the coat only.
                if (_N6WetLook > 0.5 && _N6Wet > 0.5 && _N6WetSmooth > 0.5)
                    rough1 = max(0.04, lerp(rough1, 1.0 - _N6WetSmooth, wetM));
                if (_R1On > 0.5) rough1 = max(rough1, lerp(_R1RoughDry, 0.30, saturate(wetness)));   // r1: dry skin is rough (0.5-0.6), only wet film tightens it
                float rough2 = lerp(0.30, 0.16, wetness);   // HOLLY lookfix6 v2: broader wet sun lobe (was 0.18,0.07)
                // v4e: coat roughness from _N6CoatSmooth / _N6SmoothCap (face cap 0.93 -> ~0.07). Hoisted so the fill lobe can use it (it sits outside the _N6Wet block).
                float roughC = max(0.04, 1.0 - min(_N6CoatSmooth, _N6SmoothCap));
                if (_N6WetLook > 0.5 && _N6Wet > 0.5 && _N6WetSmooth > 0.5)
                    roughC = max(0.04, lerp(roughC, 1.0 - _N6WetSmooth, wetM));
                if (_N6S6 > 0.5) roughC = max(roughC, lerp(1.0 - _N6S6CoatT0, 1.0 - _N6S6CoatSoft, sqrt(s6Age)));   // 6d2n6 body: hard coat core at t0 only
                float3 f0 = lerp(float3(0.028, 0.028, 0.028), albedo.rgb, metallic);
                float3 f0w = float3(0.042, 0.042, 0.042);
                float3 spec1 = min(SV_D_GGX(NoH, rough1) * SV_V_Smith(NoV, NoL, rough1) * SV_F_Schlick(f0, VoH) * NoL, 6.0);
                if (_R1On > 0.5) spec1 *= _R1SpecGain * r1Cav;
                float3 spec2 = min(SV_D_GGX(NoH, rough2) * SV_V_Smith(NoV, NoL, rough2) * SV_F_Schlick(f0w, VoH) * NoL * wetness, 6.0);
                float3 env = GlossyEnvironmentReflection(reflect(-Vd, N), rough1, 1.0) * SV_F_Schlick(f0, NoV);
                if (_R1On > 0.5) env *= r1Cav;
                // HOLLY lookfix6 v2: wet ENV lobe (unshadowed) so back-lit lats/forearms catch the bright sunset sky under V1.
                float wetMask = saturate(mask.a / 0.70);
                float3 envWet = GlossyEnvironmentReflection(reflect(-Vd, N), rough2, 1.0) * SV_F_Schlick(float3(0.02, 0.02, 0.02), NoV) * (wetness * wetMask);
                float3 col;
                if (_N6Wet > 0.5) {
                    // 6d2n film: dielectric water layer (IOR 1.33 -> F0 0.020) over skin. Env/probe term carries it, NOT gated by NoL, plus a
                    // grazing Fresnel so back-lit shoulders/limbs shine; sun lobe on the film keeps the shadow term. Base energy x (1 - Fc).
                    float f0c = pow((_N6CoatIOR - 1.0) / (_N6CoatIOR + 1.0), 2.0);
                    float Fc = f0c + (1.0 - f0c) * pow(1.0 - NoV, 5.0);
                    float3 envC = GlossyEnvironmentReflection(reflect(-Vd, N), roughC, 1.0) * Fc * wetM * _N6GrazeGain;
                    float3 sunC = min(SV_D_GGX(NoH, roughC) * SV_V_Smith(NoV, NoL, roughC) * SV_F_Schlick(float3(f0c, f0c, f0c), VoH) * NoL * wetM, 8.0);
                    float so = _N6Cavity > 0.5 ? lerp(1.0, cav, _N6CavSpec) : 1.0;
                    float base = 1.0 - Fc * wetM;
                    col = (diffuse + spec1 * L.color * L.shadowAttenuation * so + env * 0.35 * so) * base + (sunC * L.color * L.shadowAttenuation + envC) * so + transCol;
                    // 6d2n-r2: the _N6 branch had dropped the legacy wet lobes (spec2 broad sun lobe + envWet), leaving only an IOR-1.33 film (F0 0.02)
                    //   x MaskMS.R, so wet=dry/t0/t6 barely moved a face-on plate (Colin: mean|diff| 4.0-4.5 = run noise). Same lobes, gated by the
                    //   masked film wetness wetM (forehead/lip 0.5x lock kept). _N6WetLobe 0 = exact 6d2n output.
                    if (_N6WetLobe > 0.5) {
                        float3 spec2M = min(SV_D_GGX(NoH, rough2) * SV_V_Smith(NoV, NoL, rough2) * SV_F_Schlick(f0w, VoH) * NoL * wetM, 6.0);
                        float3 envWetM = GlossyEnvironmentReflection(reflect(-Vd, N), rough2, 1.0) * SV_F_Schlick(float3(0.02, 0.02, 0.02), NoV) * wetM;
                        col += (spec2M * L.color * L.shadowAttenuation + envWetM) * so;
                    }
                } else {
                    float so = _N6Cavity > 0.5 ? lerp(1.0, cav, _N6CavSpec) : 1.0;
                    col = diffuse + (spec1 + spec2) * L.color * L.shadowAttenuation * so + (env * 0.35 + envWet) * so + transCol;
                }
                // 6d2n: chest fill (existing SunsetLook211 contract) + skier-only sun rim/back light.
                if (_SV211FillDir.w > 0.5)
                {
                    float3 Fd = normalize(_SV211FillDir.xyz);
                    float3 fH = normalize(Fd + Vd);
                    float fNoL = saturate(dot(N, Fd));
                    float fVoH = saturate(dot(Vd, fH));
                    float fNoH = saturate(dot(N, fH));
                    float3 fDiff = albD * (1.0 - metallic) * fNoL * _SV211FillCol.rgb;   // 6d2n Diego: albD == albedo.rgb unless _N6Wet (film darken)
                    float3 fSpec = min(SV_D_GGX(fNoH, rough1) * SV_V_Smith(NoV, fNoL, rough1) * SV_F_Schlick(f0, fVoH) * fNoL, 4.0) * _SV211FillCol.rgb;
                    col += fDiff + fSpec;
                    // 6d2n3: the face-cam plates are back-lit (sun 170 deg from the view), so every wet lobe that rides the sun (spec2/sunC) sits on
                    //   faces turned away from the camera, and the env lobes are F0 0.02 x a dark lake: wet=t0 vs dry moved the face 8.9 vs 6.6 noise.
                    //   The only front light is this fill, so the masked wet film gets a broad sheen from it too. _N6WetFill 0 = 6d2n2 output.
                    if (_N6WetFill > 0.5 && _N6Wet > 0.5)
                    {
                        // v4e: tight coat roughness (roughC), not the broad rough2 lobe (Holly README 3b, exact line).
                        // 6d2n4 extra (SKIVIEW_SKIN6N4): SV_D_GGX_TIGHT so the 0.07 coat can form a highlight (see ggx-floor.json).
                        float fD = (_N6WetLook > 0.5) ? SV_D_GGX_TIGHT(fNoH, roughC) : SV_D_GGX(fNoH, roughC);
                        col += min(fD * SV_V_Smith(NoV, fNoL, roughC) * SV_F_Schlick(f0w, fVoH) * fNoL * wetM, 6.0) * _SV211FillCol.rgb * _N6WetFillGain;
                    }
                }
                if (_SV211RimDir.w > 0.5)
                {
                    float3 Rd = normalize(_SV211RimDir.xyz);
                    float rWrap = saturate(dot(N, Rd) * 0.5 + 0.5);
                    float rBack = saturate(dot(N, Rd));
                    float rFres = pow(1.0 - NoV, 2.2);
                    col += albD * _SV211RimCol.rgb * (0.35 * rWrap + 0.65 * rBack) * (0.45 + 0.55 * rFres);
                    float3 rH = normalize(Rd + Vd);
                    col += min(SV_D_GGX(saturate(dot(N, rH)), rough2) * (_N6Wet > 0.5 ? wetM : wetness) * rBack, 4.0) * _SV211RimCol.rgb;   // 6d2n Diego: masked film wetness when opted in
                }
                // 6d2n4: view-facing tight sheen. Independent of _SV211FillDir, so Rel / Dev / dump-dev and Neutral all show wet at the face cam
                // (the 6d2n3 fill lobe never fired: chestfill was off and FillDir is never set on the on-path). Light is V tilted _N6WetViewUp toward world +Y.
                float3 sheen5 = float3(0, 0, 0);   // 6d2n5: the view-sheen contribution, kept for debug 1
                if (_N6WetLook > 0.5 && _N6WetView > 0.5 && wetM > 0.001)
                {
                    float rad = _N6WetViewUp * 0.01745329251;
                    float3 LdV = normalize(Vd * cos(rad) + float3(0, 1, 0) * sin(rad));
                    float3 HV = normalize(LdV + Vd);
                    float vNoL = saturate(dot(N, LdV));
                    float vNoH = saturate(dot(N, HV));
                    float vVoH = saturate(dot(Vd, HV));
                    if (_N6S5 > 0.5)
                    {
                        // 6d2n5: roughC (0.07) made a <1 px lobe and min(...,8) saturated it before the gain, so VIEW_GAIN could not show. Own roughness
                        //   (perceptual, default 0.26 -> a 0.068), lobe clamped BEFORE radiance x gain, so gain scales every lit pixel linearly. Radiance
                        //   _N6S5SheenI stands in for the bright sky behind the face cam that the water film mirrors (the probe sees the dark lake).
                        float roughS = clamp(_N6S5SheenRough, 0.08, 0.6);
                        float lobe = SV_D_GGX_TIGHT(vNoH, roughS) * SV_V_Smith(NoV, vNoL, roughS) * SV_F_Schlick(float3(0.04, 0.04, 0.04), vVoH).x * vNoL * wetM;
                        sheen5 = min(lobe, _N6S5SheenClamp) * _N6S5SheenI * _N6WetViewGain * float3(1.0, 0.97, 0.93);
                    }
                    else
                    {
                        float roughV = roughC;   // same tightness as Holly's v4e coat (~0.07 at face cap 0.93)
                        sheen5 = min(SV_D_GGX_TIGHT(vNoH, roughV) * SV_V_Smith(NoV, vNoL, roughV) * SV_F_Schlick(float3(0.04, 0.04, 0.04), vVoH) * vNoL * wetM, 8.0) * _N6WetViewGain;
                    }
                    col += sheen5;
                }
                if (_N6S5Debug > 0.5)   // 6d2n5 debug (unfogged; tonemap still applies): 1 sheen only, 2 world normal, 3 normal map only
                {
                    if (_N6S5Debug < 1.5) return half4(sheen5, albedo.a);
                    if (_N6S5Debug < 2.5) return half4(N * 0.5 + 0.5, albedo.a);
                    return half4(normalize(nMap5) * 0.5 + 0.5, albedo.a);
                }
                col = MixFog(col, i.fog);
                return half4(col, albedo.a);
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
            #pragma multi_compile _ LOD_FADE_CROSSFADE   // r12-mhheads: dithered LOD cross-fade (bar 9edd6347 no-pop at LOD1->LOD2, Phone-L)
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            float4 _SVSkierCover;
            float _SVWaterClipY;
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST; float4 _BaseColor; float _BumpScale, _Smoothness, _Metallic;
            float _SSSStrength, _Thickness, _Wetness, _PoreScale, _PoreStrength, _ClipHeadUV, _TransMaskG; float4 _HeadClipPlane; float4 _HeadClipOrigin;
            float _N6SSS, _N6ThickFloor, _N6ScatterGain, _N6Cavity, _N6CavDiffuse, _N6CavSpec, _N6Detail, _N6DetailTiling, _N6DetailScale, _N6Wet, _N6WetSelScale, _N6FilmDarken, _N6CoatIOR, _N6CoatSmooth, _N6SmoothCap, _N6GrazeGain, _WetAge, _N6Droplets, _N6DropletTiling, _N6DropletFadeS, _N6WetLobe, _N6WetFill, _N6WetFillGain, _N6WetLook, _N6WetSmooth, _N6WetDarken, _N6WetMaskGain, _N6WetView, _N6WetViewGain, _N6WetViewUp, _N6DropNrm, _N6DropNrmTiling, _N6DropNrmScale, _N6S5, _N6S5SheenI, _N6S5SheenRough, _N6S5SheenClamp, _N6S5Drop, _N6S5Debug, _N6S6, _N6S6SmoothMax, _N6S6WetTail, _N6S6FadeS, _N6S6CoatT0, _N6S6CoatSoft, _N6DetailWetDamp;
            float4 _N6ThickSel, _N6ScatterTint, _N6CavSel, _N6WetSel;
            float _R1On, _R1RoughDry, _R1SpecGain, _R1MicroScale, _R1MicroStr, _R1TermGain, _R1BodyWetScale, _R1BandWet, _R1WetTopM, _R1WetFadeM; float4 _R1Wrap;   // skier-realism-r1 (same layout in all 3 passes: SRP Batcher)
            CBUFFER_END
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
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
                #ifdef LOD_FADE_CROSSFADE
                LODFadeCrossFade(i.cs);   // first: dither out before any clip/lighting work
                #endif
                if (_SVSkierCover.w > 0.05 && i.ws.y < _SVWaterClipY) discard;
                if (_ClipHeadUV > 0.5) { float3 dClip = i.ws - _HeadClipOrigin.xyz; float hClip = dot(_HeadClipPlane.xyz, dClip); float3 rClip = dClip - _HeadClipPlane.xyz * hClip; if (hClip > 0.0 && hClip < 0.30 && dot(rClip, rClip) < _HeadClipOrigin.w * _HeadClipOrigin.w) discard; }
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
            #pragma multi_compile _ LOD_FADE_CROSSFADE   // r12-mhheads: dithered LOD cross-fade (bar 9edd6347 no-pop at LOD1->LOD2, Phone-L)
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            float4 _SVSkierCover;
            float _SVWaterClipY;
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST; float4 _BaseColor; float _BumpScale, _Smoothness, _Metallic;
            float _SSSStrength, _Thickness, _Wetness, _PoreScale, _PoreStrength, _ClipHeadUV, _TransMaskG; float4 _HeadClipPlane; float4 _HeadClipOrigin;
            float _N6SSS, _N6ThickFloor, _N6ScatterGain, _N6Cavity, _N6CavDiffuse, _N6CavSpec, _N6Detail, _N6DetailTiling, _N6DetailScale, _N6Wet, _N6WetSelScale, _N6FilmDarken, _N6CoatIOR, _N6CoatSmooth, _N6SmoothCap, _N6GrazeGain, _WetAge, _N6Droplets, _N6DropletTiling, _N6DropletFadeS, _N6WetLobe, _N6WetFill, _N6WetFillGain, _N6WetLook, _N6WetSmooth, _N6WetDarken, _N6WetMaskGain, _N6WetView, _N6WetViewGain, _N6WetViewUp, _N6DropNrm, _N6DropNrmTiling, _N6DropNrmScale, _N6S5, _N6S5SheenI, _N6S5SheenRough, _N6S5SheenClamp, _N6S5Drop, _N6S5Debug, _N6S6, _N6S6SmoothMax, _N6S6WetTail, _N6S6FadeS, _N6S6CoatT0, _N6S6CoatSoft, _N6DetailWetDamp;
            float4 _N6ThickSel, _N6ScatterTint, _N6CavSel, _N6WetSel;
            float _R1On, _R1RoughDry, _R1SpecGain, _R1MicroScale, _R1MicroStr, _R1TermGain, _R1BodyWetScale, _R1BandWet, _R1WetTopM, _R1WetFadeM; float4 _R1Wrap;   // skier-realism-r1 (same layout in all 3 passes: SRP Batcher)
            CBUFFER_END
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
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
                #ifdef LOD_FADE_CROSSFADE
                LODFadeCrossFade(i.cs);   // first: dither out before any clip/lighting work
                #endif
                if (_SVSkierCover.w > 0.05 && i.ws.y < _SVWaterClipY) discard;
                if (_ClipHeadUV > 0.5) { float3 dClip = i.ws - _HeadClipOrigin.xyz; float hClip = dot(_HeadClipPlane.xyz, dClip); float3 rClip = dClip - _HeadClipPlane.xyz * hClip; if (hClip > 0.0 && hClip < 0.30 && dot(rClip, rClip) < _HeadClipOrigin.w * _HeadClipOrigin.w) discard; }
                return 0;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
