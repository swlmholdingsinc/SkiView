// Colin Reid - Saguaro Sonoran Mesas, Buttes & Layered Desert Ranges (URP 17.3.0, SRP Batcher compatible)
Shader "SkiView/ColinDesertMountain"
{
    Properties
    {
        _CliffColor ("Near Sandstone Cliff", Color) = (0.64, 0.34, 0.20, 1)
        _ScreeColor ("Desert Talus / Foothill", Color) = (0.68, 0.52, 0.36, 1)
        _PeakColor ("Weathered Caprock / Upper Rim", Color) = (0.76, 0.58, 0.42, 1)
        _MidHazeColor ("Mid Ridge Atmospheric Tint", Color) = (0.58, 0.52, 0.60, 1)
        _FarHazeColor ("Far Range Atmospheric Tint", Color) = (0.58, 0.68, 0.82, 1)
        _ShadowTint ("Cool Desert Shadow Bounce", Color) = (0.30, 0.36, 0.52, 1)
        _StrataScale ("Strata Frequency (1/m)", Float) = 0.065
        _StrataContrast ("Strata Contrast", Range(0, 0.6)) = 0.30
        _RockTex ("Rock detail (in-repo shore_strip_rock)", 2D) = "gray" {}
        _RockDetail ("Rock detail strength", Range(0, 1)) = 0.5
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+5" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "DesertMountain"
            Tags { "LightMode"="UniversalForward" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _CliffColor;
                float4 _ScreeColor;
                float4 _PeakColor;
                float4 _MidHazeColor;
                float4 _FarHazeColor;
                float4 _ShadowTint;
                float _StrataScale;
                float _StrataContrast;
                float _RockDetail;
            CBUFFER_END
            TEXTURE2D(_RockTex); SAMPLER(sampler_RockTex);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 color      : COLOR; // r = ridge layer (0 near mesa, 0.45 mid, 0.75-1.0 far range), g = normalized height, b = rock tint var
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float3 layerHV    : TEXCOORD2;
                float  fogFactor  : TEXCOORD3;
            };

            float hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 19.19);
                return frac(p.x * p.y);
            }

            float vnoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(hash21(i), hash21(i + float2(1, 0)), f.x),
                            lerp(hash21(i + float2(0, 1)), hash21(i + float2(1, 1)), f.x), f.y);
            }

            float fbm(float2 p)
            {
                float v = 0.0;
                float a = 0.5;
                for (int k = 0; k < 3; k++)
                {
                    v += a * vnoise(p);
                    p = p * 2.07 + float2(13.7, -9.2);
                    a *= 0.5;
                }
                return v;
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs vp = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = vp.positionCS;
                o.positionWS = vp.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.layerHV = v.color.rgb;
                o.fogFactor = ComputeFogFactor(vp.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 N = normalize(i.normalWS);
                float layer = i.layerHV.x;
                float hNorm = i.layerHV.y;
                float rockVar = i.layerHV.z;

                // Natural sedimentary geology: gentle regional dip + irregular thick/thin sandstone beds (no uniform siding)
                float dip = i.positionWS.x * 0.012 - i.positionWS.z * 0.008;
                float warp = (fbm(i.positionWS.xz * 0.0045) - 0.5) * 7.0;
                float yStrat = (i.positionWS.y + dip + warp) * _StrataScale;
                float bedBroad = vnoise(float2(yStrat * 0.55, 3.1));
                float bedFine = vnoise(float2(yStrat * 2.1, i.positionWS.x * 0.006));
                float strata = saturate(bedBroad * 0.68 + bedFine * 0.32);

                // Vertical desert varnish / water-runoff streaks on steep cliffs
                float streak = fbm(float2(atan2(i.positionWS.z, i.positionWS.x) * 48.0, i.positionWS.y * 0.018));
                float fineGrain = vnoise(i.positionWS.xz * 0.028 + i.positionWS.y * 0.04);

                float slopeUp = saturate(N.y);
                float cliffMask = smoothstep(0.32, 0.72, 1.0 - slopeUp);
                float capMask = smoothstep(0.76, 0.94, slopeUp) * smoothstep(0.45, 0.80, hNorm);

                // Base geological color: sandy talus -> terracotta/red-ochre cliff -> warm buff caprock
                float3 cliffBand = lerp(_CliffColor.rgb * 0.82, _CliffColor.rgb * 1.18, strata);
                cliffBand = lerp(cliffBand, _PeakColor.rgb * 0.92, smoothstep(0.68, 0.92, bedBroad) * 0.45);
                cliffBand *= lerp(0.84, 1.06, streak);

                float3 screeCol = _ScreeColor.rgb * (0.90 + 0.20 * fineGrain) * lerp(0.88, 1.08, smoothstep(0.0, 0.35, hNorm));
                float3 rockCol = lerp(screeCol, cliffBand, cliffMask);
                rockCol = lerp(rockCol, _PeakColor.rgb * (0.92 + 0.14 * fineGrain), capMask);

                // Per-formation warm/reddish mineral variation
                rockCol *= lerp(float3(0.92, 0.95, 1.02), float3(1.09, 0.98, 0.90), rockVar);
                rockCol *= 1.0 + (strata - 0.5) * _StrataContrast + (fineGrain - 0.5) * 0.10;

                // Run 12: in-repo rock texture breakup (shore_strip_rock rock band), cliff-projected + top-projected blend
                float3 rN = abs(N); rN /= max(rN.x + rN.y + rN.z, 1e-3);
                float horiz = atan2(i.positionWS.z, i.positionWS.x) * 140.0 + (i.positionWS.x + i.positionWS.z) * 0.012;
                float3 rA = SAMPLE_TEXTURE2D(_RockTex, sampler_RockTex, float2(horiz * 0.9, 0.49 + frac(i.positionWS.y * 0.021) * 0.12)).rgb;
                float3 rB = SAMPLE_TEXTURE2D(_RockTex, sampler_RockTex, float2(i.positionWS.x * 0.030, 0.49 + frac(i.positionWS.z * 0.030) * 0.12)).rgb;
                float3 rockTex = lerp(rA, rB, rN.y);
                float rockLum = dot(rockTex, float3(0.30, 0.59, 0.11));
                float rockMod = clamp(rockLum / 0.30, 0.45, 1.65);
                float crack = smoothstep(0.22, 0.10, rockLum);
                rockCol *= lerp(1.0, rockMod, _RockDetail * (0.55 + 0.45 * cliffMask));
                rockCol *= 1.0 - crack * 0.35 * _RockDetail * cliffMask;
                // Run 14: sharper horizontal beds and vertical fracture seams from the same in-repo shore_strip_rock sample
                float bedEdge = abs(frac(yStrat * 2.6) - 0.5);
                float bedLine = smoothstep(0.38, 0.50, bedEdge);
                rockCol *= 1.0 - bedLine * 0.78 * cliffMask;
                float seam = vnoise(float2(horiz * 0.11, i.positionWS.y * 0.028 + rockVar * 3.0));
                float fracture = smoothstep(0.58, 0.74, seam) * cliffMask;
                rockCol *= 1.0 - fracture * 0.85 * _RockDetail;
                float3 rC = SAMPLE_TEXTURE2D(_RockTex, sampler_RockTex, float2(horiz * 1.7 + 0.31, 0.47 + frac(i.positionWS.y * 0.055) * 0.10)).rgb;
                float rCLum = dot(rC, float3(0.30, 0.59, 0.11));
                rockCol *= lerp(1.0, clamp(rCLum / 0.30, 0.55, 1.45), 0.45 * _RockDetail * cliffMask);
                float ledge = smoothstep(0.18, 0.02, abs(frac(yStrat * 1.3) - 0.22));
                rockCol *= 1.0 + ledge * 0.36 * cliffMask;
                float thinBed = smoothstep(0.62, 0.80, vnoise(float2(yStrat * 4.3, 7.7)));
                rockCol *= 1.0 - thinBed * 0.16 * cliffMask;

                // Crisp directional desert sun + cool sky shadow bounce
                Light L = GetMainLight();
                float NoL = dot(N, L.direction);
                float sunLit = smoothstep(-0.18, 0.68, NoL);
                float aoBase = lerp(0.88, 1.0, smoothstep(0.0, 0.22, hNorm));
                float rimBack = saturate(dot(N, normalize(float3(-L.direction.x, 0.50, -L.direction.z)))) * 0.18;
                float3 shadowFill = _ShadowTint.rgb * (0.72 + rimBack * 1.15) + float3(0.06, 0.07, 0.11);
                float3 lit = rockCol * (L.color * sunLit * 1.18 + shadowFill) * aoBase;

                // Distance-driven atmospheric perspective: far ranges layer progressively bluer & lighter
                float distXZ = length(i.positionWS.xz);
                float distMid = smoothstep(560.0, 1020.0, distXZ);
                float distFar = smoothstep(950.0, 1750.0, distXZ);
                float midT = max(smoothstep(0.22, 0.58, layer) * (1.0 - smoothstep(0.65, 1.0, layer)), distMid * (1.0 - distFar) * 0.85);
                float farT = max(smoothstep(0.58, 0.98, layer), distFar);
                float valleyMist = smoothstep(0.52, 0.0, hNorm) * 0.36;

                lit = lerp(lit, _MidHazeColor.rgb, saturate(midT * (0.34 + valleyMist * 0.55)));
                lit = lerp(lit, _FarHazeColor.rgb, saturate(farT * (0.58 + valleyMist * 0.65)));

                // Soft Unity fog blend
                float3 fogged = MixFog(lit, i.fogFactor);
                lit = lerp(lit, fogged, 0.38);

                return half4(lit, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
