// SKI VIEW lake water (URP 17.3.0 flagship mobile, self-written, SV_U_colin_waterpkg_v04 â€” Colin Reid).
// Clear light-teal shallow shelf -> rich blue-dominant deep blue-green open water (Beer-Lambert absorption),
// turquoise Saguaro shallows over tan sand, soft camera-depth shoreline fade, two world-space scrolling normal maps
// at irrational rotated scales (0.037 / 0.163 @ 37 deg -> zero cadence/tiling, zero mesh seams), HDR-compressed
// reflection with clamped grazing Fresnel (<= 0.42), flagship planar reflection ON by default via _SKIVIEW_PLANAR_REFLECTION.
// Open-water mobile budget: 3 texture reads (_CameraDepthTexture, _NormalMapA, _NormalMapB) + env cubemap (+1 planar RT on High).
Shader "SkiView/Water"
{
    Properties
    {
        _ShallowColor ("Shallow", Color) = (0.10, 0.50, 0.48, 1)
        _DeepColor ("Deep", Color) = (0.012, 0.072, 0.148, 1)
        _DepthFade ("Depth fade (m)", Float) = 2.0
        _BedClarity ("Lake bed visibility depth (m, 0 = bed never shows)", Range(0, 3)) = 1.45
        _SkiViewAuthoredColor ("Authored Color (Skip Load Lerp)", Float) = 0
        _BedTint ("Lakebed Refraction Tint", Color) = (0.14, 0.48, 0.46, 1)
        _ShoreFade ("Shoreline Soft Fade (m)", Range(0.05, 2.0)) = 0.45
        _FoamColor ("Foam", Color) = (0.94, 0.96, 0.98, 1)
        _WaveA ("Wave A (dir.xy, steep, length)", Vector) = (1, 0.3, 0.008, 9.0)
        _WaveB ("Wave B", Vector) = (-0.35, 1, 0.006, 5.3)
        _WaveC ("Wave C", Vector) = (0.8, -0.55, 0.005, 3.1)
        _WaveD ("Wave D", Vector) = (-0.95, -0.25, 0.004, 1.9)
        _NormalMapA ("Normal Map A (primary swell)", 2D) = "bump" {}
        _NormalMapB ("Normal Map B (capillary ripples)", 2D) = "bump" {}
        _NormalScaleA ("Normal Scale A (world 1/m)", Float) = 0.043
        _NormalScaleB ("Normal Scale B (world 1/m)", Float) = 0.217
        _NormalSpeedA ("Normal Speed A (xy)", Vector) = (0.017, 0.011, 0, 0)
        _NormalSpeedB ("Normal Speed B (xy)", Vector) = (-0.023, 0.018, 0, 0)
        _NormalStrength ("Normal Map Strength", Range(0, 1)) = 0.70
        _RippleStrength ("Ripple normal strength", Float) = 0.08
        _GlassyRipple ("Ripple strength in glassy lanes (x)", Range(0,1)) = 0.22
        _BreezeScale ("Breeze patch scale (1/m)", Float) = 0.014
        _ReflDistort ("Reflection distortion", Float) = 0.22
        _ReflTint ("Reflection tint", Color) = (0.66, 0.80, 0.94, 1)
        _ReflBlur ("Cubemap Reflection Blur (0..1)", Range(0, 1)) = 0.13
        _ReflMax ("Max Fresnel Reflection", Range(0.1, 0.80)) = 0.44
        _SunSharpness ("Sun glint sharpness", Float) = 1100
        _SunSpec ("Sun glint strength (per lake)", Float) = 0.85
        _WakeHeight ("Wake crest slope", Float) = 0.85
        _FoamTex ("Foam texture (R density, tileable)", 2D) = "gray" {}
        _ShoreFoamStrength ("Shoreline Contact Foam Strength", Range(0, 1)) = 0.25
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-10" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Water"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On
            Cull Back
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _SKIVIEW_PLANAR_REFLECTION
            #pragma multi_compile _ _SKIVIEW_COLIN_PLANAR_REFL
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _ShallowColor, _DeepColor, _BedTint, _FoamColor, _ReflTint;
            float4 _WaveA, _WaveB, _WaveC, _WaveD;
            float4 _NormalSpeedA, _NormalSpeedB;
            float _DepthFade, _BedClarity, _ShoreFade;
            float _NormalScaleA, _NormalScaleB, _NormalStrength;
            float _RippleStrength, _GlassyRipple, _BreezeScale;
            float _ReflDistort, _ReflBlur, _ReflMax;
            float _SunSharpness, _SunSpec, _WakeHeight;
                            float _ShoreFoamStrength;
            CBUFFER_END

            TEXTURE2D(_NormalMapA); SAMPLER(sampler_NormalMapA);
            TEXTURE2D(_NormalMapB); SAMPLER(sampler_NormalMapB);
            TEXTURE2D(_FoamTex); SAMPLER(sampler_FoamTex);
            #ifdef _SKIVIEW_COLIN_PLANAR_REFL
            TEXTURE2D(_PlanarReflTex); SAMPLER(sampler_PlanarReflTex);
            float _ColinPlanarReflOn, _ColinPlanarReflFlipY;
            #endif
            #ifdef _SKIVIEW_PLANAR_REFLECTION
            TEXTURE2D(_PlanarReflectionTex); SAMPLER(sampler_PlanarReflectionTex);
            float _PlanarReflectionOn, _PlanarReflectionFlipY;
            #endif

            float _SVTime;
            float _SVWaterDebug;
            float4 _WakePts[40];
            float _WakeCount;
            float4 _SkiPts[24];
            float _SkiCount;
            float4 _SVSplash[6];
            float4 _BoatPos, _BoatFwd;
            float _WakeLambda;
            float _WakeAmp;
            float _SVW1On, _SVW1Tier, _SVW1FoamGlint, _SVW1DualCrest, _SVW1PropWash;
            float4 _SVW1CutPos;
            float _SVW2On, _SVW2Surf, _SVW2Wake, _SVW2Tier;
            float4 _SVW2Absorb, _SVW2WakeK, _SVW2WindDir;
            float4 _SVSkierCover;
            float _SVBuoyKeepN;
            float4 _SVBuoyKeep[24];
            static float gW2Curl = 0, gW2Face = 0, gW2Froth = 0, gW2Trail = 0, gW2Wash = 0;

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 screenPos : TEXCOORD1;
                float fogFactor : TEXCOORD2;
            };

            float3 Gerstner(float4 w, float3 p, inout float3 tangent, inout float3 binormal, float t)
            {
                float k = 2 * PI / w.w;
                float c = sqrt(9.8 / k);
                float2 d = normalize(w.xy);
                float f = k * (dot(d, p.xz) - c * t);
                float a = w.z / k;
                tangent += float3(-d.x * d.x * (w.z * sin(f)), d.x * (w.z * cos(f)), -d.x * d.y * (w.z * sin(f)));
                binormal += float3(-d.x * d.y * (w.z * sin(f)), d.y * (w.z * cos(f)), -d.y * d.y * (w.z * sin(f)));
                return float3(d.x * (a * cos(f)), a * sin(f), d.y * (a * cos(f)));
            }
            float3 Waves(float3 p, out float3 n, float t)
            {
                float3 tg = float3(1, 0, 0), bn = float3(0, 0, 1);
                float3 o = p;
                o += Gerstner(_WaveA, p, tg, bn, t);
                o += Gerstner(_WaveB, p, tg, bn, t);
                o += Gerstner(_WaveC, p, tg, bn, t);
                o += Gerstner(_WaveD, p, tg, bn, t);
                n = normalize(cross(bn, tg));
                return o;
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                float3 n;
                ws = Waves(ws, n, _SVTime);
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                o.screenPos = ComputeScreenPos(o.positionCS);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float hash21(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float vnoise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(hash21(i), hash21(i + float2(1, 0)), f.x), lerp(hash21(i + float2(0, 1)), hash21(i + float2(1, 1)), f.x), f.y);
            }
            // value-noise gradient (central differences) - cheap isotropic ripple slope

            float SegDist(float2 p, float2 a, float2 b, out float h, out float2 dir)
            {
                float2 pa = p - a, ba = b - a;
                h = saturate(dot(pa, ba) / max(dot(ba, ba), 1e-4));
                float2 q = pa - ba * h;
                float d = length(q);
                dir = d > 1e-4 ? q / d : float2(0, 0);
                return d;
            }

            // pass 10 wake model. Out: x foam coverage (ski spray), y turbulence (ripple boost), zw wake slope (world xz);
            // washOut = prop-wash trough mask, capOut = crest-cap foam (before break-up), slickOut = glassy centre lane,
            // trackOut = (signed lateral offset m, path distance behind the transom m, water-anchored along-track coordinate m)
            float4 Wake(float2 p, out float bubblesOut, out float washOut, out float capOut, out float slickOut, out float3 trackOut)
            {
                float foam = 0, turb = 0, bubbles = 0, wash = 0, caps = 0, slick = 0; float2 slope = 0; trackOut = 0;
                int n = (int)_WakeCount;
                float2 stern = _BoatPos.xz + _BoatFwd.xz * _BoatFwd.w;   // WakeEmitter (transom, waterline)
                // nearest point on the wake path (polyline transom -> oldest point): one (distance, age, speed, path length) per
                // pixel. Evaluating every segment separately drew a ring around each path point (capsule end caps).
                float2 prev = stern; float prevAge = 0, prevV = _BoatPos.w, cum = 0;
                float bd = 1e6, ba = 0, bv = 0, bs = 0, bside = 1; float2 bdir = 0;
                [loop] for (int i = 0; i < n; i++)
                {
                    float2 q = _WakePts[i].xz;
                    float age = max(0, _SVTime - _WakePts[i].w);
                    float h; float2 dir;
                    float d = SegDist(p, prev, q, h, dir);
                    float2 sg = q - prev; float L = length(sg);
                    if (d < bd)
                    {
                        bd = d; ba = lerp(prevAge, age, h); bv = lerp(prevV, _WakePts[i].y, h); bdir = dir; bs = cum + h * L;
                        bside = (sg.x * dir.y - sg.y * dir.x) >= 0 ? 1 : -1;
                    }
                    cum += L; prev = q; prevAge = age; prevV = _WakePts[i].y;
                }
                if (n > 0)
                {
                    float d = bd, a = ba, v = bv, s = bs; float2 dir = bdir;
                    float spd = saturate(v / 15.0);
                    // every term decays with distance behind the transom AND with age, so old path segments die out even when
                    // the boat idles, and nothing survives past ~60 m (no lane lines across the lake)
                    float life = exp(-a / 6.0) * smoothstep(75.0, 40.0, s) * saturate((9.5 - a) * 0.5);   // code-audit: fade to 0 before the 40-pt (10 s) buffer drops its oldest point (slow-turn tail popped at ~19 %)
                    // water-anchored along-track coordinate: the time the boat passed this spot x a fixed speed (foam stays put on
                    // the water instead of sliding with the boat)
                    trackOut = float3(d * bside, s, (_SVTime - a) * 15.0);
                    // prop wash / trough: boat-wide churn from the transom (half width 1.1 m -> ~4 m), most violent in the first
                    // 10 m, fading over 40-60 m; the glassy "slick" lane opens down its centre after ~6 m
                    float ww = 1.1 + s * 0.05;
                    float xw = d / ww;
                    float band = exp(-xw * xw * xw * xw * xw * xw);
                    wash = band * exp(-s / 24.0) * smoothstep(70.0, 35.0, s) * life * spd;
                    float xs = d / (ww * 0.24);
                    slick = exp(-xs * xs) * smoothstep(8.0, 20.0, s) * exp(-s / 55.0) * life * spd;
                    bubbles = exp(-(d * d) / (ww * ww * 1.6)) * exp(-s / 20.0) * life * spd * 0.6;   // aerated jade trail after the churn calms
                    // WAVE1: longer aerated trail, slightly tighter near-stern wash (shipping lines above unchanged when off)
                    if (_SVW1On > 0.5 && _SVW1PropWash > 0.5)
                    {
                        float lifeW = exp(-s / 32.0) * smoothstep(80.0, 40.0, s) * life * spd;
                        bubbles = max(bubbles, exp(-(d * d) / (ww * ww * 2.1)) * exp(-s / 28.0) * life * spd * 0.85);
                        wash = max(wash, band * lifeW * 0.85);
                    }
                    // V-wake on the Kelvin angle (19.5 deg half-angle, tan = 0.354): crests diverge, wander a little (they are
                    // not rulers), widen and flatten with distance
                    float wob = (vnoise(float2(s * 0.035, bside * 7.3 + 1.7)) - 0.5) * s * 0.07;
                    float arm = 0.9 + s * 0.354 + wob;
                    float cw = 0.45 + s * 0.045;
                    float decay = exp(-s / 22.0) * life * spd;
                    // WAVE1: when on, pull the inner crest off the 0.78Ã— arm so two foam lines read as a pair;
                    // shipping path keeps arm*0.78. _WakeAmp (Game) scales height only when Wave 1 is on.
                    float arm2 = arm * ((_SVW1On > 0.5 && _SVW1DualCrest > 0.5) ? 0.58 : 0.78);
                    float x1 = (d - arm) / cw, x2 = (d - arm2) / (cw * 0.8);
                    float g1 = exp(-x1 * x1), g2 = exp(-x2 * x2);
                    // Transverse crests at Î» = 2Ï€ UÂ² / g (MIT OCW 2.20 L21 Â§6.8). U is the path speed at
                    // this sample (_WakePts.y, m/s); _WakeLambda is the C# fallback from the live boat speed.
                    // crest in [0,1] peaks every Î». Adding âˆ‚h/âˆ‚s would steepen the normal, so amp is scaled
                    // to keep max |âˆ‡h| at or below today's lateral-only bound (see README-211-wake-drop.md):
                    // today's conservative max |dh/dd| at s=4, life=spd=1 is 0.511 * H; max |h_shape| is 0.42;
                    // max |crest'| is Ï€/Î»; scale = 1 / sqrt(1 + (2.153/Î»)Â²) with 0.42*Ï€/0.511 = 2.153.
                    float wakeH = _WakeAmp > 0.0 ? _WakeAmp : _WakeHeight;
                    float lam = v > 0.5 ? (2.0 * PI * v * v / 9.81) : _WakeLambda;
                    // No usable Î» (editor, or an idle sample with no C# fallback): keep today's unmodulated ridge.
                    float hasLam = lam >= 1.0 ? 1.0 : 0.0;
                    lam = max(lam, 1.0);
                    float kCrest = 2.0 * PI / lam;
                    float crest = hasLam > 0.0 ? 0.5 * (1.0 + cos(kCrest * s)) : 1.0;
                    float slopeScale = hasLam > 0.0 ? rsqrt(1.0 + (2.153 / lam) * (2.153 / lam)) : 1.0;
                    float amp = decay * smoothstep(0.0, 4.0, s) * wakeH * slopeScale * crest;
                    // asymmetric rolling crest: steep outer face, long gentle back
                    float x1s = x1 > 0 ? x1 * 1.8 : x1 * 0.7;
                    float g1s = exp(-x1s * x1s);
                    float dh = amp * (-2 * x1s * g1s / cw * 0.30 - 2 * x2 * g2 / (cw * 0.8) * 0.12);
                    float hShape = g1s * 0.30 + g2 * 0.12;
                    float dhs = hasLam * decay * smoothstep(0.0, 4.0, s) * wakeH * slopeScale * (-0.5 * kCrest * sin(kCrest * s)) * hShape;
                    // bside = sign of cross(segment, dir); segment points along +s (stern toward older samples)
                    float2 along = bside > 0.0 ? float2(dir.y, -dir.x) : float2(-dir.y, dir.x);
                    slope = dir * dh + along * dhs;
                    // foam caps on the crest lips: white in the first ~15 m, breaking into patches (frag) and gone by ~45 m
                    float cb = (d - arm - cw * 0.1) / (0.3 + s * 0.015);   // a narrow lip, not the whole crest
                    float capI = exp(-cb * cb) * smoothstep(1.0, 4.0, s) * exp(-s / 18.0) * smoothstep(48.0, 25.0, s) * life * spd;
                    caps = (capI + g2 * exp(-s / 6.0) * life * spd * 0.3) * crest;
                    // WAVE1: second crisp cap on the inner arm + along-track streak breaks (water-anchored).
                    // Off: the line above is the store 211 caps assignment (bit-exact). On: Colin's dual crest, still on the store Î» crests.
                    if (_SVW1On > 0.5 && _SVW1DualCrest > 0.5)
                    {
                        float capW = 0.22 + s * 0.012;
                        float cb1 = (d - arm - cw * 0.08) / capW;
                        float capOuter = exp(-cb1 * cb1) * smoothstep(1.0, 4.0, s) * exp(-s / 18.0) * smoothstep(48.0, 25.0, s) * life * spd;
                        float cb2 = (d - arm2) / (capW * 1.05);
                        float capInner = exp(-cb2 * cb2) * smoothstep(2.0, 6.0, s) * exp(-s / 16.0) * smoothstep(42.0, 22.0, s) * life * spd * 0.85;
                        float lamW1 = _WakeLambda > 1.0 ? _WakeLambda : 8.0;   // renamed: the store block above already declares lam
                        float streakBrk = 0.70 + 0.30 * sin((_SVTime - a) * 15.0 / max(lamW1, 1.0) * 6.2831853 + bside * 1.7);
                        caps = ((capOuter + capInner) * streakBrk + g2 * exp(-s / 6.0) * life * spd * 0.22) * crest;
                    }
                    // WAVE2 K1-K4 (visual only): masks from values computed above; nothing here feeds slope, caps or any C# reader.
                    if (_SVW2On > 0.5 && _SVW2Wake > 0.5 && d < arm + 3.0 * cw + 2.6 * ww)   // spatially coherent: skips open water
                    {
                        float ageK = smoothstep(1.0, 5.0, s) * decay * crest;
                        float xl = (x1 + 0.05) / 0.45;                                         // K1 lip: just inside the outer crest line
                        gW2Curl = exp(-xl * xl) * ageK * exp(-s / 26.0);
                        float xf = (x1 - 0.75) / 0.55;                                         // K1 steep outer face under the lip
                        gW2Face = exp(-xf * xf) * ageK * exp(-s / 30.0);
                        float cbF = (d - arm) / (0.45 + s * 0.02);                             // K2 frothy whitewater on the fresh crest (first ~12 m)
                        gW2Froth = exp(-cbF * cbF) * smoothstep(0.5, 3.0, s) * exp(-s / 9.0) * life * spd * crest;
                        gW2Trail = exp(-(d * d) / (ww * ww * 2.6)) * smoothstep(4.0, 12.0, s) * exp(-s / 30.0) * life * spd;   // K3 aerated trail
                        gW2Wash = exp(-(d * d) / (ww * ww * 3.5)) * exp(-s / 45.0) * life * spd;                               // K4 long turbulent wash
                    }
                    // disturbed (rougher) water between and around the arms
                    // hull zone: right behind the transom the whole boat width is stirred up, so no clean mirror (the white
                    // stern used to reflect there as two big soft blobs either side of the trough in the boat cam)
                    float hz = exp(-s / 7.0) * saturate(1.4 - d / (2.0 + s * 0.4)) * life * spd;
                    turb = hz * 0.7 + saturate(1.2 - d / (arm + 1.5)) * exp(-s / 50.0) * life * spd * 0.35 + g1 * decay * 0.45 + wash * 0.8 * (1.0 - slick);
                }
                int m = (int)_SkiCount;
                float2 sp = _SkiPts[0].xz; float sa = 0;
                [loop] for (int j = 1; j < m; j++)
                {
                    float2 q = _SkiPts[j].xz;
                    float age = max(0, _SVTime - _SkiPts[j].w);
                    float h; float2 dir;
                    float d = SegDist(p, sp, q, h, dir);
                    float a = lerp(sa, age, h);
                    float w = 0.16 + a * 0.20;
                    float g = exp(-(d * d) / (w * w));
                    foam += g * exp(-a / 1.1) * (0.3 + _SkiPts[j].y) * 0.55;
                    turb += g * exp(-a / 4.0) * 0.5;
                    sp = q; sa = age;
                }
                // WAVE1CUT begin (Wave 1a r3.1 PROPOSAL, Colin Dec 4 2026; NOT in the apply order). Justin rulings 423e0524 Q1, Q2, Q5, gloss line.
                // Off path: everything below sits in ONE global-uniform branch. _SVW1CutPos.z == 0 and |w| <= 1 (C# off / never applied = (0,0,0,0);
                // r3.1: after a fall, once Sol's emission and the deposited trail have both decayed out)
                // skips it all: no loop, no ddx/ddy, no _FoamTex fetch. The _SkiPts loop above is byte-identical to the fold-in (Gate 1).
                // On: (1) Option B: the cut term is its own loop over the same _SkiPts trail (read only), offset to the lean-side (INSIDE)
                // edge, with water-anchored per-sample uv; (2) a small head at the ski, <= 1/3 of r2's puck width and gain.
                // Rougher, not brighter: the cut also feeds `turb`, the existing foam roughness path (frag: rough = max(rough, wk.y),
                // chop = saturate(wk.y*1.6) -> mirror broken up, roughCap widened), and the foam gain is lower than r2 (trail 1.4 / 0.75, head 1.4 / 0.30; r2 puck was 2.2 / 0.90).
                // Every width, gain, N and distance below is an UNTUNED proposal (no renders). Mateo owns p95.
                if (_SVW1CutPos.z > 0.0 || abs(_SVW1CutPos.w) > 1.0)   // ONE global; (0,0,0,0) when W1CUT is off / never applied: uniform branch
                {
                    float cz = saturate(_SVW1CutPos.z);
                    float ctl = saturate(abs(_SVW1CutPos.w) - 1.0);   // deposited trail level (C# W1CutTrailHold), separate from the head drive z
                    // Lean side: Sol r2v3 puts the foam at skier + right*Side*0.05 (W1CutSideRule, OutSign = -Side); w = Side (+1 = lean right).
                    // The trail term uses the SAME side rule: inside normal = sign(w) * skier right. Side sign is Sol-owned; not re-derived here.
                    float cside = _SVW1CutPos.w >= 0.0 ? 1.0 : -1.0;   // Side 0 follows Sol's OutSign(0) = -1 branch, i.e. treated as +1
                    bool cHigh = _SVW1Tier > 1.5;                       // 0 Low, 1 Med, 2 High (WaterLookWave1.cs:94-97); unset => Low path
                    int cN = cHigh ? m : (_SVW1Tier > 0.5 ? min(m, 13) : min(m, 7));   // Med newest 12 segments, Low newest 6 (Q1: Colin proposes N)
                    // camera distance to this water point; water plane y = 0 (SkiViewGame.Cams.cs:132 WaterY, PlanarReflection waterY = 0)
                    float camD = length(float3(p.x - _WorldSpaceCameraPos.x, _WorldSpaceCameraPos.y, p.y - _WorldSpaceCameraPos.z));
                    float cDistFade = saturate((camD - 12.0) / 40.0);            // Q5: cft -> its mean on all tiers (0 at <= 12 m, 1 at >= 52 m)
                    float cLod = clamp(log2(max(camD, 1.0) / 6.0), 0.0, 6.0);  // Q5: Med/Low distance LOD (mip 0 inside 6 m)
                    // Q5: derivatives in uniform control flow, inside the outer z > 0 branch, never in W1CUT=0 code. Used by High only.
                    float2 cdx = 0, cdy = 0;
                    if (cHigh) { cdx = ddx(p); cdy = ddy(p); }
                    // (1) Option B cut term on the trail (newest _SkiPts[0] is pushed every 0.1 s, so the head (2) covers the last gap).
                    // Nearest segment per pixel, evaluated ONCE after the loop (bible L196 / Wake() pass 10 rule: summing per-segment
                    // capsules drew rings at the joints). The loop is ALU only; at most one _FoamTex fetch per pixel for the trail.
                    float2 csp = _SkiPts[0].xz; float csa = 0;
                    float cbd = 1e6, cba_ = 0, cbl = 0, cbAl = 0; float2 cbin = 0, cbt = 0;
                    [loop] for (int cj = 1; cj < cN; cj++)
                    {
                        float2 cq = _SkiPts[cj].xz;
                        float cage = max(0, _SVTime - _SkiPts[cj].w);
                        float2 cba = cq - csp; float cL = length(cba);
                        float2 ct = cL > 1e-4 ? cba / cL : float2(0, 1);     // backward tangent (newer -> older)
                        float2 cin = cside * float2(-ct.y, ct.x);            // skier right = (-t.y, t.x); inside = sign(w) * right
                        float ch = saturate(dot(p - csp, cba) / max(dot(cba, cba), 1e-4));
                        float ca = lerp(csa, cage, ch);
                        float2 crel = p - (csp + cba * ch) - cin * (0.06 + ca * 0.05);   // inside-edge line, drifts a little inward as it ages
                        float cd2 = dot(crel, crel);
                        if (cd2 < cbd)
                        {
                            cbd = cd2; cba_ = ca; cbin = cin; cbt = ct;
                            cbl = dot(p - (csp + cba * ch), cin);
                            cbAl = -15.0 * (cage - csa) / max(cL, 1e-3) / 2.2;   // d(along uv)/d(metres along ct), chain rule through ch
                        }
                        csp = cq; csa = cage;
                    }
                    if (cN > 1)
                    {
                        float cw = 0.07 + cba_ * 0.10;                                   // narrow at the ski, widens with age
                        // age shape: full to 1.6 s, gone by 2.3 s (the 24-point _SkiPts buffer is 2.4 s, SkiViewGame.cs:181/582). Karthik 5:10 PM:
                        // in-place linger >= 1.6 s at 38 off (Sol FOAM-TAIL-TUNING-PROPOSAL 0a266466, V8). r3.1: 1.0 at 1.6 s (r3 was 0.87).
                        float cg = exp(-cbd / (cw * cw)) * (1.0 - smoothstep(1.6, 2.3, cba_));
                        if (cg > 0.004)
                        {
                            // water-anchored uv (bible L198 rule, as Wake() trackOut.z): along = (time - age) * 15, lateral in metres, ~4:1 along the track
                            float2 cuv = float2(cbl / 0.55, (_SVTime - cba_) * 15.0 / 2.2);
                            float cft;
                            if (cHigh)
                            {
                                // analytic gradients from the uniform-flow ddx/ddy(p): d lat = cin, d along = cbAl * ct
                                float2 gx = float2(dot(cdx, cbin) / 0.55, dot(cdx, cbt) * cbAl);
                                float2 gy = float2(dot(cdy, cbin) / 0.55, dot(cdy, cbt) * cbAl);
                                cft = SAMPLE_TEXTURE2D_GRAD(_FoamTex, sampler_FoamTex, cuv, gx, gy).r;
                            }
                            else cft = SAMPLE_TEXTURE2D_LOD(_FoamTex, sampler_FoamTex, cuv, cLod).r;
                            cft = lerp(cft, 0.5, cDistFade);                  // 0.5 = assumed _FoamTex mean (default "gray"); measure on the real asset
                            float cbrk = saturate(0.15 + 0.85 * cft);         // breakup: lower floor than r2's 0.45 core, so it reads as lace, not a disc
                            foam += cg * saturate(ctl * 1.4) * cbrk * 0.75;
                            turb += cg * ctl * (0.55 + 0.45 * cft) * 0.70;     // rougher: the cut roughens and breaks the mirror where it lies
                        }
                    }
                    // (2) Q2 head at the ski: r2 puck was width 0.16+0.08z, gain sat(2.2z)*0.90. Head = 1/3 width, gain <= 1/3 (1.4 gain, 0.30).
                    // Position is Sol r2v3's foam point (0.05 m on the lean side), so it sits inside the edge, not on the ski centre.
                    float2 cdv = p - _SVW1CutPos.xy;
                    float cwx = (0.16 + 0.08 * cz) / 3.0;
                    float chg = exp(-dot(cdv, cdv) / (cwx * cwx));
                    if (chg > 0.004)
                    {
                        float2 chuv = p / 0.55;   // world = water-fixed (no _SVTime drift; the lake does not flow)
                        float chft = cHigh ? SAMPLE_TEXTURE2D_GRAD(_FoamTex, sampler_FoamTex, chuv, cdx / 0.55, cdy / 0.55).r
                                           : SAMPLE_TEXTURE2D_LOD(_FoamTex, sampler_FoamTex, chuv, cLod).r;
                        chft = lerp(chft, 0.5, cDistFade);
                        foam += chg * saturate(cz * 1.4) * saturate(0.15 + 0.85 * chft) * 0.30;
                        turb += chg * cz * 0.50;
                    }
                }
                // WAVE1CUT end
                // pass 12: splash sources (falls, the floating ski, deep-water starts)
                [unroll] for (int k = 0; k < 6; k++)
                {
                    float4 sv = _SVSplash[k];
                    if (sv.w == 0) continue;
                    float age = max(0, _SVTime - sv.z);
                    float2 dv = p - sv.xy; float r = length(dv); float2 dn = r > 1e-3 ? dv / r : float2(0, 0);
                    float st = abs(sv.w);
                    if (sv.w > 0)
                    {
                        // churned foam patch (white, broken by the lace threshold) that spreads and dies in ~3-4 s
                        float pr = 0.7 + 1.1 * sqrt(age) * st;
                        float brk = 0.55 + 0.45 * sin(dot(dv, float2(5.3, 3.1)) + 2.0 * sin(dv.y * 4.1 - dv.x * 2.7 + age));   // break the disc up
                        foam += smoothstep(pr, pr * 0.2, r) * brk * exp(-age / 1.5) * st * 1.0;
                        turb += saturate(1.3 - r / (pr * 1.4)) * exp(-age / 4.0) * st;
                        // two expanding rings
                        float r1 = 0.5 + 1.7 * age, r2 = 0.3 + 1.05 * age;
                        float x1r = (r - r1) / (0.22 + 0.06 * age), x2r = (r - r2) / (0.2 + 0.05 * age);
                        float rf = exp(-age / 2.6) * st;
                        slope += dn * (-2 * x1r * exp(-x1r * x1r) * 0.30 - 2 * x2r * exp(-x2r * x2r) * 0.18) * rf;
                        foam += exp(-x1r * x1r) * exp(-age / 0.9) * st * 0.5;
                    }
                    else
                    {
                        // someone floating: small rings radiating continuously, a thin foam collar
                        float ph = (r - 0.9 * age) / 0.55;
                        slope += dn * sin(ph * 6.2832) * exp(-r / 1.6) * smoothstep(0.25, 0.55, r) * st * 0.16;
                        float xc = (r - 0.42) / 0.14;
                        foam += exp(-xc * xc) * 0.45 * st;
                        turb += saturate(1.0 - r / 2.5) * 0.5 * st;
                    }
                }
                bubblesOut = saturate(bubbles);
                washOut = saturate(wash);
                capOut = saturate(caps);
                slickOut = saturate(slick);
                return float4(foam, saturate(turb), slope);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float t = _SVTime;
                float3 P = i.positionWS;
                // Nora pkg5c cockpit mask: clip water strictly inside the SV-200 hull interior footprint
                // so water surface & caustics never draw through the cockpit sole.
                {
                    float2 bRel = P.xz - _BoatPos.xz;
                    float2 bFwd = normalize(_BoatFwd.xz + float2(1e-5, 0.0));
                    float2 bRight = float2(bFwd.y, -bFwd.x);
                    float along = dot(bRel, bFwd);
                    float across = abs(dot(bRel, bRight));
                    float bowTaper = saturate((2.95 - along) / 1.35);
                    float halfBeam = 0.88 * bowTaper;
                    if (along > -2.70 && along < 2.85 && across < halfBeam) discard;
                }
                float3 V = normalize(GetWorldSpaceViewDir(P));
                float dist = length(_WorldSpaceCameraPos - P);

                // 1. Base swell normal + boat/skier wake (strictly world-space, zero mesh UVs -> zero seams)
                float3 n;
                Waves(P, n, t);
                float wakeBubbles, wash, caps, slick;
                float3 track;
                float4 wk = Wake(P.xz, wakeBubbles, wash, caps, slick, track);
                float tur10 = exp(-track.y / 9.0) * saturate(wash * 3.0);

                // Large-scale wind lanes (~50-120 m) + macro variation (~220 m) break up wide-view uniformity
                float2 laneUV = P.xz * max(_BreezeScale, 0.008) + float2(t * 0.003, -t * 0.002);
                float windLane = smoothstep(0.20, 0.80, vnoise(laneUV) * 0.62 + vnoise(laneUV * 2.4 + 5.7) * 0.38);
                float macroVar = vnoise(P.xz * 0.0045 + float2(3.1, -2.4));

                // 2. Three clean irrational-ratio rotated world-space normal octaves (zero domain-warp smear, crisp near/low-grazing & pull-out altitude ripples)
                float farGrazing = lerp(1.0, lerp(0.42, 1.0, smoothstep(0.03, 0.22, saturate(V.y))), smoothstep(18.0, 70.0, dist));
                float2 uvA = P.xz * (_NormalScaleA * 1.35) + _NormalSpeedA.xy * t;
                float2 rotB = float2(P.x * 0.7986355 - P.z * 0.6018150, P.x * 0.6018150 + P.z * 0.7986355);
                float2 rotC = float2(P.x * 0.3907311 - P.z * 0.9205049, P.x * 0.9205049 + P.z * 0.3907311);
                float3 nA = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMapA, sampler_NormalMapA, uvA), _NormalStrength * 0.88);
                float2 uvB = rotB * (_NormalScaleB * 0.92) + _NormalSpeedB.xy * t;
                float3 nB = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMapB, sampler_NormalMapB, uvB), _NormalStrength * 0.84);
                float nearCrisp = 1.0 - smoothstep(14.0, 78.0, dist);
                float2 uvC = rotC * (_NormalScaleB * 2.45) + float2(0.031, -0.024) * t;
                float3 nC = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMapB, sampler_NormalMapB, uvC), _NormalStrength * 0.68 * nearCrisp);

                float distFadeMid = 1.0 - smoothstep(26.0, 210.0, dist) * 0.52;
                float distFadeFar = 1.0 - smoothstep(110.0, 520.0, dist) * 0.42;
                float rough = max(lerp(_GlassyRipple, 1.0, windLane), wk.y);
                float2 normalSlope = (nA.xy * distFadeFar * lerp(0.62, 0.78, farGrazing)
                                    + nB.xy * distFadeMid * lerp(0.55, 0.80, farGrazing)
                                    + nC.xy * 0.90) * lerp(0.58, 1.18, rough);
                float2 rs = normalSlope + wk.zw;

                float fp = length(fwidth(P.xz));
                float aerialT4 = 0.0;
                if (_WorldSpaceCameraPos.y > 60.0)
                {
                    aerialT4 = saturate((_WorldSpaceCameraPos.y - 60.0) / 60.0) * smoothstep(0.18, 0.65, fp);
                    rs *= (1.0 - aerialT4 * 0.72);
                }
                n = normalize(n + float3(-rs.x, 0.0, -rs.y));

                // 3. Camera depth texture: true vertical depth + soft shoreline fade
                float2 suv = i.screenPos.xy / i.screenPos.w;
                float rawDepth = SampleSceneDepth(suv);
                float sceneEye = LinearEyeDepth(rawDepth, _ZBufferParams);
                float thick = max(0.0, sceneEye - i.screenPos.w);
                float vdepth = thick * saturate(abs(V.y) + 0.14);

                float skierCover = 0.0;
                if (_SVSkierCover.w > 0.05)
                {
                    float dSkier = length(P.xz - _SVSkierCover.xz);
                    skierCover = saturate((_SVSkierCover.w - dSkier) / 1.15);
                }

                // 4. Clear luminous shallow shelf -> rich deep blue-teal open water (Beer-Lambert absorption)
                float4 shadowCoord = TransformWorldToShadowCoord(P);
                Light L = GetMainLight(shadowCoord);
                float shadow = L.shadowAttenuation;
                float sunLift = (0.65 + 0.35 * saturate(L.direction.y)) * lerp(0.84, 1.0, shadow);

                float depthNorm = vdepth / max(_DepthFade, 0.25);
                float3 absorb = exp(-depthNorm * float3(2.90, 1.52, 1.05));
                float3 body = lerp(_DeepColor.rgb, _ShallowColor.rgb, absorb);

                // Narrow clear shallow shelf band near shorelines & turn islands (never washes out open water)
                float shallowBand = exp(-depthNorm * 1.65);
                body += _ShallowColor.rgb * (0.20 * shallowBand * (1.0 - 0.25 * shallowBand) * sunLift);

                // Subtle macro color variation so wide views never look uniformly painted
                body *= lerp(float3(0.91, 0.96, 1.05), float3(1.08, 1.03, 0.95), macroVar);

                float3 skyFill = SampleSH(float3(0.0, 1.0, 0.0));
                float3 waterLight = L.color * sunLift * 0.76 + skyFill * 0.34 + float3(0.018, 0.032, 0.044);
                // Steep-angle & ACES-proof ambient subsurface scatter floor so deep water never crushes to ink-black
                float steepView = saturate((saturate(V.y) - 0.14) / 0.50);
                float3 scatterTint = lerp(_DeepColor.rgb * 1.45, _ShallowColor.rgb, 0.22);
                float3 subsurface = scatterTint * (skyFill * 0.48 + L.color * sunLift * 0.28 + float3(0.05, 0.07, 0.08));
                body = body * waterLight + subsurface * (0.28 + 0.24 * steepView);

                // Dual-hemisphere 3D ripple contrast (visible from pull-out altitude & when looking away from sun)
                float waveTiltSun = saturate(dot(n, normalize(L.direction + float3(0.0, 0.55, 0.0))));
                float waveTiltSky = saturate(dot(n, normalize(float3(-L.direction.x, 1.20, -L.direction.z))));
                float rippleFacet = lerp(0.76, 1.26, waveTiltSun * 0.65 + waveTiltSky * 0.35);
                body *= rippleFacet;
                float sss = pow(saturate(dot(V, -L.direction + n * 0.45)), 3.0) * 0.065 * sunLift;
                body += _ShallowColor.rgb * sss * (0.22 + 0.78 * shallowBand);

                // Shallow lakebed refraction tint (strictly gated to shallow shelf so deep water stays opaque & rich)
                float bedVis = exp(-vdepth / max(_BedClarity, 0.10)) * smoothstep(1.35, 0.18, vdepth);
                body = lerp(body, _BedTint.rgb * waterLight, bedVis * 0.34);

                // Wake aeration inside the trough
                float aer15 = exp(-track.y / 15.0) * saturate(wash * 2.0);
                float3 gapCol = lerp(_ShallowColor.rgb, _DeepColor.rgb, 0.35) * waterLight;
                float3 aerCol = float3(0.55, 0.70, 0.74) * waterLight;
                float3 churn = lerp(gapCol, aerCol, aer15 * 0.58);
                body = lerp(body, churn, saturate(wash * 1.4 - 0.10) * (1.0 - 0.55 * slick) * smoothstep(32.0, 10.0, track.y));
                body += float3(0.02, 0.05, 0.06) * wakeBubbles * smoothstep(32.0, 10.0, track.y);

                // 5. Fresnel-driven baked/skybox cubemap reflection (single translucent layer; no planar cam, no SSR)
                float3 R = reflect(-V, n);
                R.y = max(R.y, 0.05);
                R = normalize(R);
                float envBlur = saturate(_ReflBlur + 0.15 * rough + 0.06 * smoothstep(80.0, 450.0, dist));
                float3 refl = GlossyEnvironmentReflection(R, envBlur, 1.0);

                float reflComp = lerp(1.45, 0.65, saturate((_ReflMax - 0.46) / 0.28));
                refl = refl / (1.0 + refl * reflComp);

                // Base-water hue preservation (probe-only, planar & low grazing cameras): prevent grey/mirror washout
                float3 lakeHue = normalize(max(_ShallowColor.rgb * 0.45 + _DeepColor.rgb * 2.2, float3(0.04, 0.04, 0.04)));
                float3 skyBias = lerp(float3(0.80, 0.86, 0.92), _ReflTint.rgb * 0.92, 0.60);
                float lowGrazing = 1.0 - smoothstep(0.04, 0.20, saturate(V.y));
                refl *= lerp(skyBias, skyBias * lakeHue * 1.50, 0.30 + 0.16 * lowGrazing) * lerp(0.88, 1.14, windLane);
                #ifdef _SKIVIEW_COLIN_PLANAR_REFL
                if (_ColinPlanarReflOn > 0.5)
                {
                    float2 reflUV = suv;
                    if (_ColinPlanarReflFlipY > 0.5) reflUV.y = 1.0 - reflUV.y;
                    reflUV += n.xz * (_ReflDistort * 0.12);
                    reflUV = clamp(reflUV, float2(0.002, 0.002), float2(0.998, 0.998));
                    float4 planarSample = SAMPLE_TEXTURE2D(_PlanarReflTex, sampler_PlanarReflTex, reflUV);
                    float planarMask = saturate(planarSample.a);
                    float3 planarCol = planarSample.rgb / (1.0 + planarSample.rgb * 0.45);
                    refl = lerp(refl, planarCol, planarMask * 0.92);
                }
                #endif

                float NoV = saturate(dot(n, V));
                float maxRefl = clamp(_ReflMax, 0.20, 0.78);
                float hiReflT = saturate((_ReflMax - 0.46) / 0.28);
                float fresExp = lerp(4.6, 2.35, hiReflT);
                float fres = 0.020 + (maxRefl - 0.020) * pow(1.0 - NoV, fresExp);
                // Subtle distance sky-grazing lift without washing out per-lake water hue on probe-only tiers
                float distGrazing = smoothstep(55.0, 320.0, dist) * pow(1.0 - NoV, 2.2) * lerp(0.030, 0.110, hiReflT);
                // Keep shallow shelf slightly clearer so the narrow shallow band reads cleanly near shore
                float shallowReflDamp = lerp(1.0, 0.70, bedVis * 0.85);
                float reflW = saturate((fres + distGrazing) * shallowReflDamp * (1.0 - 0.35 * wakeBubbles) * (1.0 - 0.85 * saturate(wash * 1.4) * (1.0 - 0.65 * slick)));
                reflW = min(reflW, maxRefl);
                // Run 12: Heron Marsh (amber-tannin: deep colour red-dominant, blue very low) gets stronger sky reflection at mid/steep view angles
                float heronGate = step(_NormalStrength, 0.30);
                float midView = smoothstep(0.06, 0.30, saturate(V.y));
                float heronGrazing = 1.0 - smoothstep(0.02, 0.26, saturate(V.y)); reflW = saturate(reflW + heronGate * (0.06 * midView + 0.04 * heronGrazing));
                // Run 12: Cedar Bend (deep teal-green, green above blue) - lift sky/cloud reflection at low and chase grazing angles
                float cedarGate = step(_DeepColor.r * 3.0, _DeepColor.g) * step(_DeepColor.r * 2.0, _DeepColor.b) * step(_DeepColor.b, _DeepColor.g) * step(_DeepColor.r, _DeepColor.b);
                reflW = saturate(reflW + cedarGate * 0.0);
                refl *= lerp(1.0, 1.42, hiReflT);
                // Run 14: tint Heron reflection after compression, and only where planar trees are absent, so sky reads dark tea and cypress stays green.
                 float heronSkyGate = 0.0;
                 float skyOnly = 1.0;
                 #ifdef _SKIVIEW_COLIN_PLANAR_REFL
                 if (_ColinPlanarReflOn > 0.5)
                 {
                     float2 huv = suv;
                     if (_ColinPlanarReflFlipY > 0.5) huv.y = 1.0 - huv.y;
                     huv += n.xz * (_ReflDistort * 0.12);
                     huv = clamp(huv, float2(0.002, 0.002), float2(0.998, 0.998));
                     skyOnly = 1.0 - saturate(SAMPLE_TEXTURE2D(_PlanarReflTex, sampler_PlanarReflTex, huv).a);
                 }
                 #endif
                 float teaLum = dot(refl, float3(0.30, 0.59, 0.11));
                 float3 teaRefl = teaLum * float3(1.15, 0.62, 0.22) * 0.95;
                 refl = lerp(refl, teaRefl, heronSkyGate * skyOnly * 0.72);
                 // body darkening folded into the final Heron multiply
                 float3 col = lerp(body, refl, reflW);
                 // Run 14: dark-tea absorption on Heron, strongest away from planar cypress reflections so those stay bright.
                 col *= lerp(float3(1.0, 1.0, 1.0), float3(0.78, 0.58, 0.34), heronGate);

                // 6. Soft roughness-capped sun glint (wide natural shimmer, zero hard vertical stripe)
                float3 H = normalize(L.direction + V);
                float NoH = saturate(dot(n, H));
                float glintRoughCap = lerp(0.55, 0.20, rough);
                float specBroad = pow(NoH, lerp(52.0, 22.0, rough)) * _SunSpec * 0.14 * glintRoughCap;
                float specSpark = pow(NoH, lerp(115.0, 60.0, rough)) * _SunSpec * 0.20 * glintRoughCap * (0.35 + 0.65 * windLane);
                float spec = min(specBroad + specSpark, 0.28 * (1.0 - 0.30 * rough)) * (1.0 - 0.85 * aerialT4);
                col += L.color * spec * shadow * saturate(L.direction.y * 2.5);

                // 7. Wake & subtle shore foam (branched so open lake pixels skip _FoamTex read completely)
                float foam = 0.0;
                float wakeMask = max(wk.x, max(wash, caps));
                if (wakeMask > 0.01)
                {
                    float u = track.x, al = track.z;
                    float ftS = SAMPLE_TEXTURE2D(_FoamTex, sampler_FoamTex, float2(u / 1.6, al / 6.0)).r;
                    float sprayFoam = saturate((wk.x * 1.15 - (1.0 - ftS) * 0.65) * 1.8);
                    float cover = saturate(wash * (0.7 + 0.3 * tur10) + 0.15 * aer15) * smoothstep(55.0, 15.0, track.y) * (1.0 - 0.8 * slick);
                    float washFoam = smoothstep(1.0 - cover - 0.22, 1.0 - cover + 0.22, ftS) * smoothstep(0.02, 0.15, wash) * smoothstep(55.0, 8.0, track.y);
                    float capFoam = smoothstep(0.32, 0.62, caps * (0.35 + 0.85 * ftS)) * smoothstep(40.0, 4.0, track.y);
                    foam = saturate(max(sprayFoam, max(washFoam, capFoam)));
                }
                float shoreFoam = saturate(1.0 - thick / 0.16) * saturate(nB.x * 1.5 + 0.35) * 0.14;
                foam = saturate(foam + shoreFoam);

                if (foam > 0.005)
                {
                    float3 foamCol = _FoamColor.rgb * (0.62 + 0.38 * sunLift) + skyFill * 0.14;
                    col = lerp(col, foamCol, foam * 0.75);
                }

                // Subtle organic shoreline contact foam (branched so open water skips _FoamTex)
                if (_ShoreFoamStrength > 0.01 && vdepth < 0.65)
                {
                    float2 sfUV = P.xz * 0.24 + float2(_SVTime * 0.018, -_SVTime * 0.013);
                    float sfTex = SAMPLE_TEXTURE2D(_FoamTex, sampler_FoamTex, sfUV).r;
                    float sfBand = smoothstep(0.55, 0.06, vdepth) * smoothstep(0.01, 0.09, vdepth);
                    float sfLace = smoothstep(0.32, 0.72, sfTex + sfBand * 0.38);
                    float sf = sfBand * sfLace * _ShoreFoamStrength;
                    foam = max(foam, sf * 0.85);
                    float3 sfCol = _FoamColor.rgb * (L.color * sunLift * 0.65 + skyFill * 0.45);
                    col = lerp(col, sfCol, sf * 0.62);
                }

                // 8. Soft shoreline fade + clear shallow lakebed visibility
                float shoreAlpha = smoothstep(0.0, max(_ShoreFade, 0.05), thick);
                float alpha = max(shoreAlpha, max(foam, wash * 0.75));
                if (_BedClarity > 0.01 && skierCover < 0.02)
                {
                    // Strictly confined to true shallow shelf (<1.15m) so deep lakebed shadows (e.g. boat shadow on Saguaro) never bleed through
                    float bedT = saturate(bedVis * smoothstep(1.15, 0.18, vdepth) * (1.0 - 0.45 * reflW) * (1.0 - max(foam, wash))) * 0.58;
                    alpha *= (1.0 - bedT);
                }
                if (skierCover > 0.01)
                {
                    alpha = max(alpha, lerp(alpha, 0.88, skierCover * skierCover));
                }
                if (_SVBuoyKeepN > 0.5)
                {
                    float3 cam = _WorldSpaceCameraPos;
                    float3 ray = (P - cam) / max(dist, 0.001);
                    float buoyKeep = 0.0;
                    [loop] for (int bi = 0; bi < (int)_SVBuoyKeepN && bi < 24; bi++)
                    {
                        float3 centre = float3(_SVBuoyKeep[bi].x, _SVBuoyKeep[bi].w, _SVBuoyKeep[bi].y);
                        float along = dot(centre - cam, ray);
                        float3 closest = cam + ray * along;
                        float d = length(closest - centre);
                        float rad = _SVBuoyKeep[bi].z;
                        if (along > dist - 0.02 && along < dist + 12.0)
                            buoyKeep = max(buoyKeep, saturate((rad - d) / 0.025));
                    }
                    alpha *= (1.0 - buoyKeep);
                }

                if (_SVWaterDebug > 0.5) return half4(wash, caps, slick, 1.0);
                col = MixFog(col, i.fogFactor);
                return half4(col, saturate(alpha));
            }
            ENDHLSL
        }
    }
    FallBack Off
}
