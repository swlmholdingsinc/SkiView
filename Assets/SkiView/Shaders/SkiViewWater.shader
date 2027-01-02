// SKI VIEW lake water (URP, self-written, no paid assets) - realism pass v5 + WAVE1 (Colin).
// WAVE1 blocks are gated on _SVW1On (0 = v5 shipping path, bit-exact). WaterLookWave1.cs publishes
// the _SVW1* globals and finally samples Game's existing _WakeLambda/_WakeAmp (v5 never did).
// Do not add WAVE1 uniforms to UnityPerMaterial (keep the v5 CBUFFER identical).
// WAVE2 water-wake-r1 (Colin, Dec 11 2026): blocks gated on _SVW2On (global, unset/0 = the pre-Wave-2 path above, value-identical).
// Render-only: reads only globals the C# WaterWakeWave2 publishes plus values Wake()/frag already compute. No new UnityPerMaterial field.
// Calm, dark, glassy Pacific-NW lake: planar mirror reflection (PlanarReflection.cs, reduced-res RT) with Schlick
// Fresnel, reflection-probe (HDRI cubemap) fallback, tiny gentle swell, small capillary ripples gathered into drifting
// breeze patches (cat's-paws) with glassy lanes between them, sun glint. Boat wake: Kelvin V crests with real slope
// normals (they bend the mirror image like in the photos), turbulent prop-wash foam that breaks into lace and fades,
// and a slowly calming ripple strip behind the boat. Ski spray trail foam. Depth tint from the camera depth texture.
Shader "SkiView/Water"
{
    Properties
    {
        _ShallowColor ("Shallow", Color) = (0.10, 0.16, 0.12, 1)
        _DeepColor ("Deep", Color) = (0.010, 0.026, 0.030, 1)
        _DepthFade ("Depth fade (m)", Float) = 1.6
        _BedClarity ("Lake bed visibility depth (m, 0 = bed never shows)", Range(0, 2)) = 0
        _FoamColor ("Foam", Color) = (0.92, 0.95, 0.97, 1)
        _WaveA ("Wave A (dir.xy, steep, length)", Vector) = (1, 0.3, 0.010, 9.0)
        _WaveB ("Wave B", Vector) = (-0.35, 1, 0.008, 5.3)
        _WaveC ("Wave C", Vector) = (0.8, -0.55, 0.006, 3.1)
        _WaveD ("Wave D", Vector) = (-0.95, -0.25, 0.005, 1.9)
        _RippleStrength ("Ripple normal strength", Float) = 0.08
        _GlassyRipple ("Ripple strength in glassy lanes (x)", Range(0,1)) = 0.12
        _BreezeScale ("Breeze patch scale (1/m)", Float) = 0.010
        _ReflDistort ("Reflection distortion", Float) = 0.30
        _ReflTint ("Reflection tint", Color) = (0.92, 0.95, 0.96, 1)
        _SunSharpness ("Sun glint sharpness", Float) = 1400
        _SunSpec ("Sun glint strength (per lake)", Float) = 1
        _WakeHeight ("Wake crest slope", Float) = 1.0
        _FoamTex ("Foam texture (R density, tileable)", 2D) = "gray" {}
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
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _ShallowColor, _DeepColor, _FoamColor, _ReflTint;
            float4 _WaveA, _WaveB, _WaveC, _WaveD;
            float _DepthFade, _RippleStrength, _GlassyRipple, _BreezeScale, _ReflDistort, _SunSharpness, _WakeHeight, _SunSpec, _BedClarity;
            CBUFFER_END

            TEXTURE2D(_FoamTex); SAMPLER(sampler_FoamTex);
            TEXTURE2D(_PlanarReflectionTex); SAMPLER(sampler_PlanarReflectionTex);
            float _PlanarReflectionOn, _PlanarReflectionFlipY;
            float _SVTime;
            float _SVWaterDebug;
            float4 _WakePts[40];   // xyz: stern x, boat speed, stern z ; w: spawn time
            float _WakeCount;
            float4 _SkiPts[24];    // x, speed01, z, time
            float _SkiCount;
            float4 _SVSplash[6];   // pass 12: x, z, start time, strength (> 0 crash/patch: foam + ring ripples; < 0 continuous ripples)
            float4 _BoatPos, _BoatFwd; // _BoatPos.w speed ; _BoatFwd.w WakeEmitter local z (stern)
            float _WakeLambda;         // metres; 0 = derive λ = 2π v² / 9.81 from the per-point speed
            float _WakeAmp;            // 0 = use material _WakeHeight (editor / existing mats)
            // WAVE1 globals (not in UnityPerMaterial). Default 0 = store 211 shipping path if C# is not applied.
            float _SVW1On;         // 0 = shipping, 1 = Wave 1 water/wake/foam polish
            float _SVW1Tier;       // 0 Low, 1 Med, 2 High (cost: foam tex samples + inner-crest + glint)
            float _SVW1FoamGlint;  // sun-lit specular on foam lips / wake crests
            float _SVW1DualCrest;  // crisp inner+outer Kelvin foam streaks
            float _SVW1PropWash;   // aerated prop-wash trail boost
            // WAVE1CUT (Wave 1a r3.1 PROPOSAL): published by WaterLookWave1CutFoam.cs only when SKIVIEW_W1CUT=1. Not in UnityPerMaterial.
            // x,y = world XZ of the cut foam, z = foam drive 0..1 (0 = off: Wake() takes the path above bit-exactly), w = sideSign*(1+trail): sign = Side (+1 lean right, Sol W1CutSideRule), |w|-1 = deposited trail level 0..1 (r3.1, C# W1CutPack).
            float4 _SVW1CutPos;
            // WAVE2 globals (water-wake-r1, WaterWakeWave2.cs). Not in UnityPerMaterial (CBUFFER identical, SRP Batcher safe). All 0 when unset.
            float _SVW2On;        // master: 0 = pre-Wave-2 path
            float _SVW2Surf;      // surface: absorption, rough Fresnel, micro ripples, glitter (0 on Cedarbend while LakeWindyLook owns the surface)
            float _SVW2Wake;      // wake: curl lip, froth crest, aerated turquoise trail, decaying turbulent wash
            float _SVW2Tier;      // 0 Low, 1 Med, 2 High (micro ripples + glitter Med/High only)
            float4 _SVW2Absorb;   // xyz per-channel extinction x (1/_DepthFade), luminance mean ~1 so each lake keeps its authored depth; w shallow in-scatter
            float4 _SVW2WakeK;    // x curl lip gain, y turquoise trail gain, z froth gain, w turbulent wash gain
            float4 _SVW2WindDir;  // xy = wind direction on the water (C# copy of LakeDetail _SVWind.xy, normalised; (0.8,0.6) fallback)
            // xyz = skier root, w = cover radius. Non-zero during the deep-water sit and the vest float, so water stays over the submerged body.
            float4 _SVSkierCover;
            // xy = tournament ball XZ, z = keep radius, w = ball centre Y. Count 0 leaves the shipping water path unchanged.
            float _SVBuoyKeepN;
            float4 _SVBuoyKeep[24];
            static float gW2Curl = 0, gW2Face = 0, gW2Froth = 0, gW2Trail = 0, gW2Wash = 0;   // Wake() -> frag side channel (per pixel, WAVE2 only)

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
            float2 vgrad(float2 p) { const float e = 0.25; return float2(vnoise(p + float2(e, 0)) - vnoise(p - float2(e, 0)), vnoise(p + float2(0, e)) - vnoise(p - float2(0, e))) / (2 * e); }

            // small capillary ripples: a few short directional sines + two octaves of drifting noise
            float2 RippleSlope(float2 p, float t)
            {
                float2 s = 0;
                [unroll] for (int i = 0; i < 4; i++)
                {
                    float ang = i * 2.39996 + 0.4;
                    float2 d = float2(cos(ang), sin(ang));
                    float len = 0.42 * pow(0.68, i) + 0.08;
                    float k = 2 * PI / len;
                    float w = sqrt(9.8 * k + 0.074 * k * k * k / 1000.0);
                    s += d * (k * 0.010 * len * cos(k * dot(d, p) - w * t + i * 1.7));
                }
                s += vgrad(p * 2.3 + float2(t * 0.35, t * 0.21)) * 0.050;
                s += vgrad(p * 6.1 - float2(t * 0.6, -t * 0.45)) * 0.022;
                return s;
            }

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
                    // WAVE1: when on, pull the inner crest off the 0.78× arm so two foam lines read as a pair;
                    // shipping path keeps arm*0.78. _WakeAmp (Game) scales height only when Wave 1 is on.
                    float arm2 = arm * ((_SVW1On > 0.5 && _SVW1DualCrest > 0.5) ? 0.58 : 0.78);
                    float x1 = (d - arm) / cw, x2 = (d - arm2) / (cw * 0.8);
                    float g1 = exp(-x1 * x1), g2 = exp(-x2 * x2);
                    // Transverse crests at λ = 2π U² / g (MIT OCW 2.20 L21 §6.8). U is the path speed at
                    // this sample (_WakePts.y, m/s); _WakeLambda is the C# fallback from the live boat speed.
                    // crest in [0,1] peaks every λ. Adding ∂h/∂s would steepen the normal, so amp is scaled
                    // to keep max |∇h| at or below today's lateral-only bound (see README-211-wake-drop.md):
                    // today's conservative max |dh/dd| at s=4, life=spd=1 is 0.511 * H; max |h_shape| is 0.42;
                    // max |crest'| is π/λ; scale = 1 / sqrt(1 + (2.153/λ)²) with 0.42*π/0.511 = 2.153.
                    float wakeH = _WakeAmp > 0.0 ? _WakeAmp : _WakeHeight;
                    float lam = v > 0.5 ? (2.0 * PI * v * v / 9.81) : _WakeLambda;
                    // No usable λ (editor, or an idle sample with no C# fallback): keep today's unmodulated ridge.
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
                    // Off: the line above is the store 211 caps assignment (bit-exact). On: Colin's dual crest, still on the store λ crests.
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
                float3 V = normalize(GetWorldSpaceViewDir(P));
                float dist = length(_WorldSpaceCameraPos - P);
                float3 n;
                Waves(P, n, t);
                float wakeBubbles, wash, caps, slick; float3 track;
                float4 wk = Wake(P.xz, wakeBubbles, wash, caps, slick, track);
                float tur10 = exp(-track.y / 9.0) * saturate(wash * 3.0);   // first ~10 m behind the transom: the violent churn

                // breeze patches: cat's-paws drifting slowly; glassy lanes between them
                float2 bp = P.xz * _BreezeScale + float2(t * 0.004, t * 0.0025);
                float breeze = smoothstep(0.42, 0.78, vnoise(bp) * 0.65 + vnoise(bp * 3.1 + 7.3) * 0.35);
                float rough = lerp(_GlassyRipple, 1.0, breeze);
                rough = max(rough, wk.y);
                float2 rs = RippleSlope(P.xz, t) * _RippleStrength * rough;
                rs *= 1.0 - saturate(dist / 350.0) * 0.85;               // distance: avoid sparkle / aliasing
                rs += wk.zw;
                // prop wash: boiling, lumpy surface (lifted, chaotic normals) that drifts back and churns
                float2 boil = vgrad(P.xz * 1.3 + float2(t * 0.9, -t * 0.7)) * 0.55 + vgrad(P.xz * 3.7 - float2(t * 1.6, t * 1.1)) * 0.30;
                rs += boil * wash * 0.9 * (0.55 + 0.45 * tur10) * (1.0 - 0.85 * slick);   // the slick lane stays glassy
                // pass 10: the water inside the V is chopped up by the hull and the crests, so the mirror breaks into jittery
                // patches there instead of reflecting whole clouds
                float chop = saturate(wk.y * 1.6) * (1.0 - 0.85 * slick);
                rs += (vgrad(P.xz * 2.1 + float2(t * 1.1, -t * 0.6)) * 0.6 + vgrad(P.xz * 5.3 - t * 1.4) * 0.4) * chop * 0.55;
                if (_SVW2On > 0.5)
                {
                    // WAVE2 S3: crisp wind-aligned capillary octave (~7-14 cm), footprint-faded (no shimmer) and scaled by the lake's own
                    // breeze roughness, so glassy lanes (and the r1.6 glassy look) stay glassy. Med/High only.
                    if (_SVW2Surf > 0.5 && _SVW2Tier > 0.5)
                    {
                        float2 wd = _SVW2WindDir.xy, wp = float2(-wd.y, wd.x);
                        float2 q = float2(dot(P.xz, wd) * 14.0 - t * 1.9, dot(P.xz, wp) * 7.0);
                        float2 g = vgrad(q);
                        float microFade = saturate(1.0 - length(fwidth(P.xz)) * 9.0) * (1.0 - saturate(dist / 120.0));
                        rs += (wd * g.x + wp * g.y * 0.55) * 0.060 * _RippleStrength * rough * microFade;
                    }
                    // WAVE2 K4: decaying turbulent wash, broad boils that outlive the churn (to ~70 m), slick lane respected
                    if (_SVW2Wake > 0.5)
                        rs += vgrad(P.xz * 0.65 + float2(t * 0.35, -t * 0.25)) * gW2Wash * _SVW2WakeK.w * 0.30 * (1.0 - 0.85 * slick);
                }
                n = normalize(n + float3(-rs.x, 0, -rs.y));
                // T4: aerial / high views only (camera > 60 m, never a gameplay camera): where a pixel covers more than ~0.15 m of
                // water the wave + ripple normals alias into a hatched moire, so flatten them toward a calm, smooth surface
                // Phase 1 review fix: the gate is a hard uniform branch, so below 60 m n is untouched (bit-exact), and the
                // flattening is clamped (normal y >= 0.05, spec faded out) so a flat mirror can't blow out to a white sun disc
                float fp = length(fwidth(P.xz));
                float aerialT4 = 0.0;
                if (_WorldSpaceCameraPos.y > 60.0)
                {
                    aerialT4 = saturate((_WorldSpaceCameraPos.y - 60.0) / 60.0) * smoothstep(0.15, 0.6, fp);
                    float3 nf = lerp(n, float3(0, 1, 0), aerialT4); nf.y = max(nf.y, 0.05);
                    n = normalize(nf);
                }

                float2 suv = i.screenPos.xy / i.screenPos.w;
                float rawDepth = SampleSceneDepth(suv);
                float sceneEye = LinearEyeDepth(rawDepth, _ZBufferParams);
                float thick = max(0, sceneEye - i.screenPos.w);
                float vdepth = thick * saturate(abs(V.y) + 0.15);
                // A body just under the surface makes thick small, and the bed-clarity path then drops alpha.
                // That draws the submerged skier as if he were sitting on top of the water. Keep the surface closed over him.
                float skierCover = 0;
                if (_SVSkierCover.w > 0.05)
                {
                    // Keep bed clarity from opening a hole over the sit and the vest float.
                    // The skier shaders cut the body at the waterline, so the lake does not need an opaque disk.
                    float dist = length(P.xz - _SVSkierCover.xz);
                    skierCover = saturate((_SVSkierCover.w - dist) / 1.15);
                }

                float4 shadowCoord = TransformWorldToShadowCoord(P);
                Light L = GetMainLight(shadowCoord);
                float shadow = L.shadowAttenuation;
                // body: almost black-green at depth, a little olive in the shallows
                float3 body = lerp(_ShallowColor.rgb, _DeepColor.rgb, 1 - exp(-vdepth / max(_DepthFade, 0.05)));
                if (_SVW2On > 0.5 && _SVW2Surf > 0.5)
                {
                    // WAVE2 S1: Beer-Lambert per channel (red dies first) between the lake's own authored shallow/deep colours,
                    // plus a small mid-depth in-scatter lift; same luminance-weighted depth scale as the line above.
                    float3 trW2 = exp(-vdepth / _DepthFade * _SVW2Absorb.xyz);
                    body = lerp(_DeepColor.rgb, _ShallowColor.rgb, trW2);
                    body += _ShallowColor.rgb * _SVW2Absorb.w * 4.0 * trW2 * (1.0 - trW2);
                }
                body *= (0.6 + 0.4 * saturate(L.direction.y)) * lerp(0.8, 1.0, shadow);
                body += _GlossyEnvironmentColor.rgb * 0.015;

                // reflection: planar mirror (flipped-x RT, see PlanarReflection.cs), distorted by the surface normal
                float3 R = reflect(-V, n); R.y = abs(R.y);
                float3 env = GlossyEnvironmentReflection(R, 0.02, 1.0);
                float rPW2 = saturate(0.05 + 0.20 * rough * saturate(_RippleStrength / 0.08));   // WAVE2 S2 perceptual roughness of the ripple field
                if (_SVW2On > 0.5 && _SVW2Surf > 0.5) env = GlossyEnvironmentReflection(R, rPW2, 1.0);   // breeze patches reflect a softer sky
                float3 refl = env;
                if (_PlanarReflectionOn > 0.5)
                {
                    float2 ruv = float2(1.0 - suv.x, suv.y);
                    // Vertical-flip safeguard (pass 6). The reflection RT is always rendered off-screen, so on top-left-origin
                    // APIs (D3D, Vulkan, Metal) Unity stores it with the RT-flipped projection. suv follows the *current* target:
                    // matching when the water draws into URP's intermediate colour texture (the normal case with post FX), but
                    // inverted when it draws straight to the back buffer (_ProjectionParams.x > 0), so flip v there.
                    // GL/GLES/WebGL never flip. _PlanarReflectionFlipY is a manual on-device override (PlanarReflection.forceFlipY).
                    // UNTESTED ON A DEVICE: verified only in GLCore editor captures.
                    #if UNITY_UV_STARTS_AT_TOP
                    if (_ProjectionParams.x > 0) ruv.y = 1.0 - ruv.y;
                    #endif
                    if (_PlanarReflectionFlipY > 0.5) ruv.y = 1.0 - ruv.y;
                    ruv += float2(-n.x, n.z) * _ReflDistort * 0.25 * (1.0 + 1.5 * chop);   // ripples / wake crests bend the mirror image
                    ruv = clamp(ruv, 0.001, 0.999);
                    float3 pr = SAMPLE_TEXTURE2D(_PlanarReflectionTex, sampler_PlanarReflectionTex, ruv).rgb;
                    refl = pr;
                }
                refl *= _ReflTint.rgb;
                float NoV = saturate(dot(n, V));
                float fres = 0.02 + 0.98 * pow(1 - NoV, 5);
                if (_SVW2On > 0.5 && _SVW2Surf > 0.5)
                    fres = 0.02 + (max(1.0 - rPW2, 0.02) - 0.02) * pow(1 - NoV, 5);   // WAVE2 S2: rough patches reflect less at grazing -> water body shows
                body += float3(0.030, 0.034, 0.026) * wakeBubbles * smoothstep(32.0, 10.0, track.y);   // churned water scatters a little light: faint grey-green trail
                // trough (pass 11): no luminous cyan. Close to the boat the water is aerated (bright grey-white, mostly hidden by foam);
                // the gaps show darker, slightly green-brown lake water, and the colour fades back to the normal lake body
                float aer15 = exp(-track.y / 15.0) * saturate(wash * 2.0);   // first ~15 m: white aerated water
                float lightAmt = (0.55 + 0.45 * saturate(L.direction.y)) * lerp(0.75, 1.0, shadow);
                float3 gapCol = float3(0.105, 0.125, 0.095) * lightAmt + _GlossyEnvironmentColor.rgb * 0.04;
                float3 aerCol = float3(0.50, 0.53, 0.50) * lightAmt + _GlossyEnvironmentColor.rgb * 0.10;
                float3 churn = lerp(gapCol, aerCol, aer15 * 0.65);
                body = lerp(body, churn, saturate(wash * 1.6 - 0.12) * (1.0 - 0.6 * slick) * smoothstep(32.0, 10.0, track.y));   // pass 11: colour gone by ~30 m
                body *= 1.0 - 0.3 * slick;   // slick: darker, smoother water down the centre of the trough
                if (_SVW2On > 0.5 && _SVW2Wake > 0.5)
                {
                    // WAVE2 K3: bubbles under the surface scatter sun + sky -> aerated turquoise/jade trail (follows the lake light: golden hour warms it)
                    float3 litW2 = L.color * (0.35 + 0.45 * saturate(L.direction.y)) * lerp(0.7, 1.0, shadow) + _GlossyEnvironmentColor.rgb * 0.6;
                    body += float3(0.020, 0.075, 0.068) * litW2 * gW2Trail * _SVW2WakeK.y * (1.0 - 0.5 * slick);
                    body *= 1.0 - 0.18 * gW2Face * _SVW2WakeK.x;   // K1: the steep outer face under the curl is a touch darker
                }
                float reflW = saturate(fres * (1.0 - 0.35 * wakeBubbles) * (1.0 - 0.95 * saturate(wash * 1.6) * (1.0 - 0.7 * slick)) * (1.0 - 0.6 * chop));
                // Looking down beside the ski, a full mirror of the dark bank reads as a black stripe. Keep the reflection, but let the water body show through at steep view angles.
                reflW *= lerp(0.10, 0.52, saturate(NoV * 1.35));
                float3 col = lerp(body, refl, reflW);

                // AAA: Smith-GGX dual-scale sun glitter (capillary + swell) replacing Blinn-Phong
                float3 H = normalize(L.direction + V);
                float NoH = saturate(dot(n, H));
                float NoL = saturate(dot(n, L.direction));
                float NoV2 = saturate(dot(n, V));
                float roughCap = max(0.02, 0.12 / max(0.25, _SunSharpness / 80.0)) * (0.55 + 0.45 * rough);
                float roughSwell = max(roughCap * 2.8, 0.08);
                float a1 = roughCap * roughCap, a2 = roughSwell * roughSwell;
                float d1 = NoH * NoH * (a1 * a1 - 1.0) + 1.0;
                float d2 = NoH * NoH * (a2 * a2 - 1.0) + 1.0;
                float D = (a1 * a1) / max(1e-5, 3.14159265 * d1 * d1) + 0.35 * (a2 * a2) / max(1e-5, 3.14159265 * d2 * d2);
                float k = roughCap * 0.5; float G = 0.5 / max(1e-4, (NoL * (NoV2 * (1.0 - k) + k) + NoV2 * (NoL * (1.0 - k) + k)));
                float Fsun = 0.02 + 0.98 * pow(1.0 - saturate(dot(V, H)), 5.0);
                float spec = min(D * G * Fsun * _SunSpec * 0.45, 1.35);   // cap the sun disc so the lane does not blow out
                if (_SVW2On > 0.5 && _SVW2Surf > 0.5 && _SVW2Tier > 0.5)
                {
                    // WAVE2 S4: energy-conserving glitter (cell mask / its mean 0.25): breaks the smeared sun path into sparkles on
                    // rippled water only (glassy mirror keeps a clean sun disc); faded by pixel footprint so it never shimmers.
                    float2 gc = floor(P.xz * 6.0 + float2(t * 0.7, t * 0.45));
                    float gm = smoothstep(0.60, 0.90, hash21(gc + floor(t * 5.0) * 0.137)) / 0.25;
                    float gw = 0.55 * saturate(rough * 1.5) * saturate(1.0 - length(fwidth(P.xz)) * 4.0);
                    spec *= lerp(1.0, gm, gw);
                }
                col += L.color * spec * shadow * saturate(fres * 4.0);
                // Sea of Thieves / Horizon: sunlit jade-emerald crest subsurface scattering
                float sssCrest = pow(saturate(dot(V, -L.direction + n * 0.65)), 3.0)
                    * saturate(wash * 0.6 + caps * 1.1 + wk.y * 0.5);
                col += sssCrest * L.color * shadow * float3(0.05, 0.22, 0.19);
                if (_SVW2On > 0.5 && _SVW2Wake > 0.5)   // WAVE2 K1: thin curling lip lets the sun through (strongest backlit)
                    col += gW2Curl * _SVW2WakeK.x * L.color * shadow * float3(0.05, 0.19, 0.16) * (0.35 + 0.65 * pow(saturate(dot(V, -L.direction + n * 0.5)), 2.0));
                if (aerialT4 > 0.0)   // aerial only: fade the sun mirror and clamp to [0,1] so the course centre can't blow out
                {
                    col -= L.color * spec * shadow * saturate(fres * 4.0) * (0.9 * aerialT4);
                    col = lerp(col, saturate(col), aerialT4);
                }

                // foam: coverage thresholded against lacy noise so it breaks into streaks/patches as it fades
                float lace = vnoise(P.xz * 1.6 - t * 0.25) * 0.55 + vnoise(P.xz * 4.7 + t * 0.4) * 0.30 + vnoise(P.xz * 11.0) * 0.15;
                float foam = saturate((wk.x * 1.1 - lace * 0.9) * 2.0);
                // pass 10 trough foam: fine, high-contrast streaks stretched along the travel direction (lateral x along-track
                // anisotropic noise + the foam texture squashed 4:1 along the track), turquoise bubbles between the streaks,
                // isotropic boils in the first ~10 m, thinning with distance; the slick lane stays mostly clear
                float u = track.x, al = track.z;
                float fineW = saturate(1.0 - fwidth(u) * 5.0);          // fade the finest octave out where it would alias
                float uw = u + (vnoise(float2(u * 0.7, al * 0.12)) - 0.5) * 0.7;   // streaks meander a little
                float streak = vnoise(float2(uw * 2.4, al * 0.085)) * 0.30 + vnoise(float2(uw * 6.0 + 3.1, al * 0.21)) * 0.25;
                streak += lerp(0.5, vnoise(float2(uw * 14.0, al * 0.5)), fineW) * 0.15;
                // bubbly lace from the foam texture, squashed ~4:1 along the track, so streak edges are intricate, not airbrushed
                float ftS = SAMPLE_TEXTURE2D(_FoamTex, sampler_FoamTex, float2(uw / 1.6, al / 6.0)).r;
                streak += ftS * 0.30;
                // first ~10 m: fine boils churned up by the prop, already drawn out ~3:1 along the track (never big soft blobs)
                // WAVE1 Low: skip the 2nd foam-tex fetch (reuse ftS). Med/High and shipping (_SVW1On==0) keep both.
                float boilN;
                if (_SVW1On > 0.5 && _SVW1Tier < 0.5)
                    boilN = vnoise(float2(uw * 4.5, al * 1.5 + t * 2.0)) * 0.5 + ftS * 0.5;
                else
                    boilN = vnoise(float2(uw * 4.5, al * 1.5 + t * 2.0)) * 0.5 + SAMPLE_TEXTURE2D(_FoamTex, sampler_FoamTex, float2(uw / 1.4, al / 4.2) + t * 0.03).r * 0.5;
                streak = lerp(streak, boilN, 0.3 * tur10);
                streak = saturate((streak - 0.5) * 2.0 + 0.5);   // stretch the contrast so the threshold carves streaks, not one mass
                float cover = saturate(wash * (0.7 + 0.3 * tur10) + 0.15 * aer15) * smoothstep(60.0, 20.0, track.y) * (1.0 - 0.8 * slick);
                float washFoam = smoothstep(1.0 - cover - 0.22, 1.0 - cover + 0.22, streak) * smoothstep(0.02, 0.15, wash) * (0.45 + 0.55 * ftS) * smoothstep(55.0, 8.0, track.y);   // b9 (Scott Oct 23): soft, bubbly, fading; no flat white sheets
                // crest caps: patchy foam that breaks up along the crest and thins out as the caps decay
                float pc = vnoise(float2(al * 0.3, u * 0.5)) * 0.55 + vnoise(float2(al * 0.9 + 5.3, u * 1.6)) * 0.30;
                pc += SAMPLE_TEXTURE2D(_FoamTex, sampler_FoamTex, float2(u / 3.0, al / 6.0)).r * 0.15;
                // ...and frothy edges from the foam texture (stretched along the crest), so the curling lips read as foam, not paint
                // WAVE1 Low: reuse ftS for cap lace (one less fetch). Shipping / Med / High keep the dedicated sample.
                float capLace = (_SVW1On > 0.5 && _SVW1Tier < 0.5)
                    ? ftS
                    : SAMPLE_TEXTURE2D(_FoamTex, sampler_FoamTex, float2(u / 0.9, al / 3.5) + t * 0.02).r;
                float capThr = 0.30 + 0.22 * saturate(track.y / 35.0);   // the lips break up more the older they are
                float capFoam = smoothstep(capThr, capThr + 0.25, caps * (0.25 + 0.7 * pc + 0.6 * capLace)) * (0.35 + 0.65 * capLace) * smoothstep(40.0, 4.0, track.y);   // b9: soft lacy lips that fade with age
                if (_SVW2On > 0.5 && _SVW2Wake > 0.5)
                {
                    // WAVE2 K2: dense frothy whitewater on the fresh crest, carved by the same lace (no paint); K4: thin old scum lace to ~70 m
                    float froth = gW2Froth * _SVW2WakeK.z * smoothstep(0.25, 0.75, 0.55 * capLace + 0.45 * pc + 0.20);
                    capFoam = max(capFoam, saturate(froth * 1.1));
                    washFoam = max(washFoam, smoothstep(0.80, 0.93, streak) * gW2Wash * _SVW2WakeK.w * 0.45 * smoothstep(75.0, 45.0, track.y) * (1.0 - 0.8 * slick));
                }
                foam = saturate(max(foam, max(washFoam, capFoam)));
                float shoreFoam = saturate(1 - thick / 0.25) * smoothstep(0.55, 0.85, vnoise(P.xz * 2.0 + t * 0.5)) * 0.35;
                foam = saturate(foam + shoreFoam);
                float3 foamCol = _FoamColor.rgb * (0.50 + 0.35 * shadow) * (0.55 + 0.45 * saturate(L.direction.y)) + _GlossyEnvironmentColor.rgb * 0.15;
                // pass 9: fresh churn and crest lips are brighter, denser white than old lace (lots of sunlit bubbles)
                float fresh = saturate(max(washFoam * wash, capFoam) * 1.3);
                foamCol *= 1.0 + 0.32 * fresh;
                foamCol *= lerp(1.0, 0.68 + 0.42 * ftS, saturate(wash * 2.0));   // pass 10: bubbly shading inside the trough foam
                float foamOpW2 = 0.72;
                if (_SVW2On > 0.5 && _SVW2Wake > 0.5)
                {
                    foamOpW2 = lerp(0.72, 0.88, saturate(gW2Froth * 1.5));                         // K2: fresh froth is dense, old lace stays translucent
                    foamCol *= lerp(float3(1, 1, 1), float3(0.86, 0.98, 0.97), (1.0 - fresh) * saturate(gW2Trail * 1.5) * 0.6);   // K3 aerated foam
                }
                col = lerp(col, foamCol, foam * lerp(0.50, foamOpW2, fresh));   // b9: translucent foam, the water shows through (WAVE2: foamOpW2 = 0.72 when off)
                // WAVE1: sun-lit specular glint on foam lips and wake crests (shipping path adds nothing when off).
                if (_SVW1On > 0.5 && _SVW1FoamGlint > 0.5)
                {
                    float crestMask = saturate(caps * 1.4 + washFoam * 0.35 + fresh);
                    float sharp = (_SVW1Tier < 0.5) ? 90.0 : lerp(120.0, 420.0, fresh);
                    float foamSpec = pow(NoH, sharp) * lerp(0.20, 1.20, fresh);
                    float washSpec = pow(NoH, 55.0) * saturate(washFoam) * 0.22;
                    col += L.color * shadow * (foamSpec * crestMask + washSpec) * saturate(L.direction.y + 0.15);
                }

                float alpha = max(saturate(thick / 0.35), max(foam, wash));
                // Lake bed: the opaque bed is already in the frame buffer, so let the blend show it instead of sampling the opaque texture.
                // bedT = share of the pixel that is bed light: absorbed with depth, hidden by reflection, foam and churn.
                if (_BedClarity > 0.01 && skierCover < 0.02)
                {
                    // Vertical depth, so a shallow bed still shows when the rider camera looks across the lake.
                    float bedDepth = thick * max(abs(V.y), 0.10);
                    float bedT = min(exp(-bedDepth / _BedClarity) * (1.0 - 0.45 * reflW) * (1.0 - max(foam, wash)), 0.92);
                    col = max(0.0, (col - bedT * body) / (1.0 - bedT));
                    alpha *= 1.0 - bedT;
                }
                if (skierCover > 0.01)
                {
                    // Close the bed-clarity hole without painting a hard disk. The body is cut at the waterline.
                    alpha = max(alpha, lerp(alpha, 0.86, skierCover * skierCover));
                    float coverDist = length(P.xz - _SVSkierCover.xz);
                    // Soft lap at the body, not a white life-ring.
                    float ring = saturate(1.0 - abs(coverDist - 0.42) / 0.16);
                    foam = max(foam, ring * 0.05 * skierCover);
                    col = lerp(col, _FoamColor.rgb, ring * 0.03 * skierCover);
                    alpha = max(alpha, ring * 0.08 * skierCover);
                }
                // The submerged face of a gate or turn ball is seen through water whose surface hit sits in front of the ball.
                // A surface-XZ test only marked the waterline, and the film under it lifted orange to salmon.
                if (_SVBuoyKeepN > 0.5)
                {
                    float buoyKeep = 0;
                    int bn = (int)_SVBuoyKeepN;
                    float3 cam = _WorldSpaceCameraPos;
                    float3 toP = P - cam;
                    float waterDist = length(toP);
                    float3 ray = toP / max(waterDist, 1e-4);
                    [loop] for (int bi = 0; bi < 24; bi++)
                    {
                        if (bi >= bn) break;
                        float3 centre = float3(_SVBuoyKeep[bi].x, _SVBuoyKeep[bi].w, _SVBuoyKeep[bi].y);
                        float along = dot(centre - cam, ray);
                        float3 closest = cam + ray * along;
                        float d = length(closest - centre);
                        float rad = _SVBuoyKeep[bi].z;
                        // At boat-cam angles the water hit can sit metres in front of the ball, so the window has to reach the buoy.
                        if (along > waterDist - 0.02 && along < waterDist + 12.0)
                            buoyKeep = max(buoyKeep, saturate((rad - d) / 0.025));
                    }
                    alpha *= 1.0 - buoyKeep;
                }
                if (_SVWaterDebug > 0.5) return half4(wash, caps, slick, 1);   // capture diagnostic (SV_WATER_DEBUG=1)
                col = MixFog(col, i.fogFactor);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
