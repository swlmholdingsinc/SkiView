// SKI VIEW lake water (URP 17.3.0 mobile, self-written, SV_U_colin_waterpkg_v02 — Colin Reid).
// Clear, wet, see-to-the-bottom lake water: Beer-Lambert depth absorption (clear emerald-teal shallows -> rich dark
// blue-green deep centre), true near-shore transparency + warm-natural shallow refraction tint, soft camera-depth
// shoreline fade, two world-space scrolling normal maps (zero mesh seams) with mid-distance contrast + subtle non-tiling
// wind-lane variation, HDR-compressed sky-tinted cubemap reflection with clamped grazing Fresnel (0.32..0.42), and a
// small crisp sun glint. No GrabPass. Low/Med mobile compiles out planar reflection via _SKIVIEW_PLANAR_REFLECTION.
// Mobile texture budget: 3 texture reads/pixel on open water (_CameraDepthTexture, _NormalMapA, _NormalMapB) + cubemap.
Shader "SkiView/Water"
{
    Properties
    {
        _ShallowColor ("Shallow", Color) = (0.07, 0.34, 0.30, 1)
        _DeepColor ("Deep", Color) = (0.014, 0.085, 0.115, 1)
        _DepthFade ("Depth fade (m)", Float) = 2.6
        _BedClarity ("Lake bed visibility depth (m, 0 = bed never shows)", Range(0, 3)) = 1.7
        _BedTint ("Lakebed Refraction Tint", Color) = (0.28, 0.38, 0.26, 1)
        _ShoreFade ("Shoreline Soft Fade (m)", Range(0.05, 2.0)) = 0.50
        _FoamColor ("Foam", Color) = (0.94, 0.96, 0.98, 1)
        _WaveA ("Wave A (dir.xy, steep, length)", Vector) = (1, 0.3, 0.008, 9.0)
        _WaveB ("Wave B", Vector) = (-0.35, 1, 0.006, 5.3)
        _WaveC ("Wave C", Vector) = (0.8, -0.55, 0.005, 3.1)
        _WaveD ("Wave D", Vector) = (-0.95, -0.25, 0.004, 1.9)
        _NormalMapA ("Normal Map A (primary swell)", 2D) = "bump" {}
        _NormalMapB ("Normal Map B (capillary ripples)", 2D) = "bump" {}
        _NormalScaleA ("Normal Scale A (world 1/m)", Float) = 0.042
        _NormalScaleB ("Normal Scale B (world 1/m)", Float) = 0.145
        _NormalSpeedA ("Normal Speed A (xy)", Vector) = (0.018, 0.011, 0, 0)
        _NormalSpeedB ("Normal Speed B (xy)", Vector) = (-0.025, 0.019, 0, 0)
        _NormalStrength ("Normal Map Strength", Range(0, 1)) = 0.60
        _RippleStrength ("Ripple normal strength", Float) = 0.08
        _GlassyRipple ("Ripple strength in glassy lanes (x)", Range(0,1)) = 0.22
        _BreezeScale ("Breeze patch scale (1/m)", Float) = 0.014
        _ReflDistort ("Reflection distortion", Float) = 0.22
        _ReflTint ("Reflection tint", Color) = (0.68, 0.80, 0.92, 1)
        _ReflBlur ("Cubemap Reflection Blur (0..1)", Range(0, 1)) = 0.14
        _ReflMax ("Max Fresnel Reflection", Range(0.1, 0.65)) = 0.38
        _SunSharpness ("Sun glint sharpness", Float) = 1100
        _SunSpec ("Sun glint strength (per lake)", Float) = 0.55
        _WakeHeight ("Wake crest slope", Float) = 0.85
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
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _SKIVIEW_PLANAR_REFLECTION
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
            CBUFFER_END

            TEXTURE2D(_NormalMapA); SAMPLER(sampler_NormalMapA);
            TEXTURE2D(_NormalMapB); SAMPLER(sampler_NormalMapB);
            TEXTURE2D(_FoamTex); SAMPLER(sampler_FoamTex);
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

                // 1. Base swell normal + boat/skier wake (strictly world-space, zero mesh UVs -> zero seams)
                float3 n;
                Waves(P, n, t);
                float wakeBubbles, wash, caps, slick;
                float3 track;
                float4 wk = Wake(P.xz, wakeBubbles, wash, caps, slick, track);
                float tur10 = exp(-track.y / 9.0) * saturate(wash * 3.0);

                // 2. Two scrolling world-space normal maps + faint non-tiling wind-lane variation (0 extra texture reads)
                float2 uvA = P.xz * _NormalScaleA + _NormalSpeedA.xy * t;
                float2 uvB = P.xz * _NormalScaleB + _NormalSpeedB.xy * t;
                float3 nA = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMapA, sampler_NormalMapA, uvA), _NormalStrength);
                float3 nB = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMapB, sampler_NormalMapB, uvB), _NormalStrength * 0.75);

                // Subtle large-scale wind lanes (~60-120 m) break up matte wide/drone views without tiling
                float2 laneUV = P.xz * max(_BreezeScale, 0.008) + float2(t * 0.003, -t * 0.002);
                float windLane = smoothstep(0.28, 0.78, vnoise(laneUV) * 0.65 + vnoise(laneUV * 2.3 + 5.7) * 0.35);

                // Keep crisp mid-distance normal contrast alive out to 650 m
                float distFade = 1.0 - saturate(dist / 650.0) * 0.55;
                float rough = max(lerp(_GlassyRipple, 1.0, windLane), wk.y);
                float2 normalSlope = (nA.xy + nB.xy) * distFade * lerp(0.55, 1.15, rough);
                float2 rs = normalSlope + wk.zw;

                float fp = length(fwidth(P.xz));
                float aerialT4 = 0.0;
                if (_WorldSpaceCameraPos.y > 60.0)
                {
                    aerialT4 = saturate((_WorldSpaceCameraPos.y - 60.0) / 60.0) * smoothstep(0.18, 0.65, fp);
                    rs *= (1.0 - aerialT4 * 0.75);
                }
                n = normalize(n + float3(-rs.x, 0.0, -rs.y));

                // 3. Camera depth texture: true vertical depth + soft shoreline fade
                float2 suv = i.screenPos.xy / i.screenPos.w;
                float rawDepth = SampleSceneDepth(suv);
                float sceneEye = LinearEyeDepth(rawDepth, _ZBufferParams);
                float thick = max(0.0, sceneEye - i.screenPos.w);
                float vdepth = thick * saturate(abs(V.y) + 0.16);

                float skierCover = 0.0;
                if (_SVSkierCover.w > 0.05)
                {
                    float dSkier = length(P.xz - _SVSkierCover.xz);
                    skierCover = saturate((_SVSkierCover.w - dSkier) / 1.15);
                }

                // 4. Clear, wet, saturated Beer-Lambert water body (no chalky/milky paint)
                float4 shadowCoord = TransformWorldToShadowCoord(P);
                Light L = GetMainLight(shadowCoord);
                float shadow = L.shadowAttenuation;
                float sunLift = (0.62 + 0.38 * saturate(L.direction.y)) * lerp(0.82, 1.0, shadow);

                // Per-channel Beer-Lambert extinction: red dies fastest, clear emerald-teal shallows -> rich dark blue-green deep centre
                float3 absorb = exp(-vdepth / max(_DepthFade, 0.25) * float3(2.10, 0.95, 0.72));
                float3 body = lerp(_DeepColor.rgb, _ShallowColor.rgb, absorb);

                // Subtle sunlit shallow clarity glow (keeps water luminous and wet, never chalky)
                float midScatter = 4.0 * absorb.g * (1.0 - absorb.g);
                body += _ShallowColor.rgb * (0.10 * midScatter * sunLift);

                // Grounded lighting without milky flat ambient boost
                float3 skyFill = SampleSH(float3(0.0, 1.0, 0.0));
                float3 waterLight = L.color * sunLift * 0.78 + skyFill * 0.32 + float3(0.02, 0.04, 0.05);
                body *= waterLight;

                // Subtle warm-natural shallow refraction tint right near the shore (does not paint over the bed)
                float bedVis = exp(-vdepth / max(_BedClarity, 0.10));
                body = lerp(body, _BedTint.rgb * waterLight, bedVis * 0.20);

                // Wake aeration inside the trough
                float aer15 = exp(-track.y / 15.0) * saturate(wash * 2.0);
                float3 gapCol = lerp(_ShallowColor.rgb, _DeepColor.rgb, 0.35) * waterLight;
                float3 aerCol = float3(0.55, 0.68, 0.68) * waterLight;
                float3 churn = lerp(gapCol, aerCol, aer15 * 0.58);
                body = lerp(body, churn, saturate(wash * 1.4 - 0.10) * (1.0 - 0.55 * slick) * smoothstep(32.0, 10.0, track.y));
                body += float3(0.02, 0.05, 0.05) * wakeBubbles * smoothstep(32.0, 10.0, track.y);

                // 5. Darker, sky-tinted, HDR-compressed reflection (kills pinkish-white / horizon washout)
                float3 R = reflect(-V, n);
                // Sample above the blown-out horizon strip so grazing reflections read clean sky blue, not pink/white glare
                R.y = max(R.y, 0.14);
                R = normalize(R);
                float envBlur = saturate(_ReflBlur + 0.14 * rough);
                float3 refl = GlossyEnvironmentReflection(R, envBlur, 1.0);

                #ifdef _SKIVIEW_PLANAR_REFLECTION
                if (_PlanarReflectionOn > 0.5)
                {
                    float2 ruv = float2(1.0 - suv.x, suv.y);
                    #if UNITY_UV_STARTS_AT_TOP
                    if (_ProjectionParams.x > 0) ruv.y = 1.0 - ruv.y;
                    #endif
                    if (_PlanarReflectionFlipY > 0.5) ruv.y = 1.0 - ruv.y;
                    ruv += float2(-n.x, n.z) * _ReflDistort * 0.22;
                    ruv = clamp(ruv, 0.001, 0.999);
                    float3 pr = SAMPLE_TEXTURE2D(_PlanarReflectionTex, sampler_PlanarReflectionTex, ruv).rgb;
                    refl = lerp(refl, pr, 0.72);
                }
                #endif

                // Soft HDR shoulder prevents raw HDRI horizon/sun spikes (>2.0) from washing the lake white/pink
                refl = refl / (1.0 + refl * 1.35);
                // Sky-tinted darker probe reflection + faint wind-lane reflection variation for wide/drone depth
                float3 skyBias = lerp(_ReflTint.rgb * 0.72, float3(0.38, 0.54, 0.72), 0.35);
                refl *= skyBias * lerp(0.84, 1.14, windLane);

                float NoV = saturate(dot(n, V));
                float maxRefl = min(_ReflMax, 0.44);
                float fres = 0.025 + (maxRefl - 0.025) * pow(1.0 - NoV, 5.0);
                // Keep looking-down angles rich and clear; cap grazing Fresnel cleanly
                float reflW = saturate(fres * (1.0 - 0.35 * wakeBubbles) * (1.0 - 0.85 * saturate(wash * 1.4) * (1.0 - 0.65 * slick)));
                reflW = min(reflW, maxRefl);
                float3 col = lerp(body, refl, reflW);

                // 6. Small, crisp, energy-capped sun glint (never washes out water or triggers bloom)
                float3 H = normalize(L.direction + V);
                float NoH = saturate(dot(n, H));
                float specPow = max(180.0, _SunSharpness * 0.65);
                float spec = pow(NoH, specPow) * _SunSpec * 0.48;
                spec = min(spec, 0.55) * (1.0 - 0.85 * aerialT4);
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
                float shoreFoam = saturate(1.0 - thick / 0.18) * saturate(nB.x * 1.5 + 0.35) * 0.14;
                foam = saturate(foam + shoreFoam);

                if (foam > 0.005)
                {
                    float3 foamCol = _FoamColor.rgb * (0.62 + 0.38 * sunLift) + skyFill * 0.14;
                    col = lerp(col, foamCol, foam * 0.75);
                }

                // 8. Soft shoreline fade + true clear near-shore transparency (shows lakebed cleanly!)
                float shoreAlpha = smoothstep(0.0, max(_ShoreFade, 0.05), thick);
                float alpha = max(shoreAlpha, max(foam, wash * 0.75));
                if (_BedClarity > 0.01 && skierCover < 0.02)
                {
                    // Reveal the actual opaque lakebed clearly in the shallows, transitioning smoothly into rich deep water
                    float bedT = saturate(bedVis * (1.0 - 0.35 * reflW) * (1.0 - max(foam, wash))) * 0.84;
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
