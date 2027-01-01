Shader "SkiView/AlpinePeakRing"
{
    // w3dev5 (Diego, 12 Dec 2026): Glacier Mirror peak ring. Ignores the rock/snow atlas UVs (their per-piece zone switch made the
    // stair-step snow line). Snow = world height + slope (worldNormal.y) + Nora's SnowMask vertex colour (R) + multi-octave world-space
    // 3D value noise. Procedural layered granite, main light + SH sky/ground ambient, cool snow shadows, alpine blue distance haze, URP fog.
    Properties
    {
        _RockDark ("Rock Charcoal", Color) = (0.19,0.20,0.22,1)
        _RockSlate ("Rock Slate", Color) = (0.33,0.35,0.39,1)
        _RockWarm ("Rock Warm Grey", Color) = (0.46,0.43,0.39,1)
        _SnowColor ("Snow", Color) = (0.94,0.96,0.99,1)
        _SnowShadow ("Snow Shadow Tint", Color) = (0.70,0.80,0.97,1)
        _SnowLine ("Snow Line (world Y, m)", Float) = 430
        _SnowFeather ("Snow Line Feather (m)", Float) = 120
        _SnowLineNoise ("Snow Line Noise (m)", Float) = 190
        _SlopeHi ("Slope: no snow below N.y", Range(0,1)) = 0.20
        _SlopeLo ("Slope: full snow above N.y", Range(0,1)) = 0.50
        _MaskWeight ("SnowMask vertex colour weight", Range(0,1)) = 0.40
        _GullyAmount ("Gully snow streaks", Range(0,1)) = 0.75
        _NoiseScale ("Large noise scale (m)", Float) = 380
        _GrainScale ("Rock grain scale (m)", Float) = 13
        _BumpStrength ("Procedural bump", Range(0,1)) = 0.45
        _HazeColor ("Alpine Haze Colour", Color) = (0.70,0.80,0.92,1)
        _HazeStart ("Haze start (m)", Float) = 400
        _HazeDensity ("Haze density (1/m)", Float) = 0.00026
        _HazeMax ("Haze max", Range(0,1)) = 0.42
        _HazeHeight ("Haze height falloff (m)", Float) = 1400
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _RockDark; half4 _RockSlate; half4 _RockWarm; half4 _SnowColor; half4 _SnowShadow; half4 _HazeColor;
            float _SnowLine; float _SnowFeather; float _SnowLineNoise; half _SlopeHi; half _SlopeLo; half _MaskWeight; half _GullyAmount;
            float _NoiseScale; float _GrainScale; half _BumpStrength; float _HazeStart; float _HazeDensity; half _HazeMax; float _HazeHeight;
        CBUFFER_END
        ENDHLSL
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull Back ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; half4 color : COLOR; float fogFactor : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID };

            float Hash13(float3 p) { p = frac(p * 0.1031); p += dot(p, p.zyx + 31.32); return frac((p.x + p.y) * p.z); }
            float VNoise(float3 x)
            {
                float3 i = floor(x); float3 f = frac(x); float3 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
                float a = Hash13(i), b = Hash13(i + float3(1,0,0)), c = Hash13(i + float3(0,1,0)), d = Hash13(i + float3(1,1,0));
                float e = Hash13(i + float3(0,0,1)), g = Hash13(i + float3(1,0,1)), h = Hash13(i + float3(0,1,1)), k = Hash13(i + float3(1,1,1));
                return lerp(lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y), lerp(lerp(e, g, u.x), lerp(h, k, u.x), u.y), u.z);
            }
            static const float3x3 kRot = float3x3(0.00, 0.80, 0.60, -0.80, 0.36, -0.48, -0.60, -0.48, 0.64);
            float Fbm3(float3 p) { float s = 0, a = 0.5; [unroll] for (int o = 0; o < 3; o++) { s += a * VNoise(p); p = mul(kRot, p) * 2.03; a *= 0.5; } return s / 0.875; }
            float Fbm4(float3 p) { float s = 0, a = 0.5; [unroll] for (int o = 0; o < 4; o++) { s += a * VNoise(p); p = mul(kRot, p) * 2.03; a *= 0.5; } return s / 0.9375; }

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0; UNITY_SETUP_INSTANCE_ID(v); UNITY_TRANSFER_INSTANCE_ID(v, o);
                VertexPositionInputs vi = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = vi.positionCS; o.positionWS = vi.positionWS; o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.color = v.color; o.fogFactor = ComputeFogFactor(vi.positionCS.z); return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float3 p = i.positionWS;
                float3 Ng = normalize(i.normalWS);
                float dist = distance(p, _WorldSpaceCameraPos);
                float fine = saturate(1.6 - dist / 3000.0);

                // --- smooth organic snow coverage (no UVs) ---
                float nL = Fbm4(p / _NoiseScale) * 2.0 - 1.0;                     // large-scale snow-line wander
                float lineH = _SnowLine + nL * _SnowLineNoise;
                float hT = smoothstep(lineH - _SnowFeather, lineH + _SnowFeather, p.y);
                float vm = smoothstep(0.12, 0.88, saturate(i.color.r));           // Nora SnowMask (R), smoothly filtered
                float cov = lerp(hT, vm * smoothstep(lineH - 2.5 * _SnowFeather, lineH, p.y), _MaskWeight);
                float gully = smoothstep(0.60, 0.82, VNoise(p * float3(1.0 / 75.0, 1.0 / 430.0, 1.0 / 75.0)));   // vertical couloir streaks
                cov = max(cov, gully * _GullyAmount * smoothstep(lineH - 3.0 * _SnowFeather, lineH - 0.5 * _SnowFeather, p.y));
                float slope = smoothstep(_SlopeHi, _SlopeLo, Ng.y + (Fbm3(p / 90.0) - 0.5) * 0.22); // ledges hold snow, cliffs shed it
                float edge = Fbm3(p / 42.0) - 0.5;
                float snow = smoothstep(0.40, 0.60, cov * slope + edge * 0.38);

                // --- procedural bump (world-space value noise) ---
                float3 bp = p / 34.0;
                float3 nb = float3(VNoise(bp), VNoise(bp + 31.7), VNoise(bp + 67.1)) - 0.5;
                float3 nbf = float3(VNoise(p / 9.0 + 11.3), VNoise(p / 9.0 + 47.9), VNoise(p / 9.0 + 83.1)) - 0.5;
                float3 N = normalize(Ng + (nb + nbf * 0.5 * fine) * _BumpStrength * lerp(1.0, 0.35, snow));

                // --- layered granite ---
                float r1 = Fbm3(p / 160.0);
                float r2 = VNoise(p / 260.0 + 7.3);
                float grain = (Fbm3(p / _GrainScale) - 0.5) * fine;
                half3 rock = lerp(_RockDark.rgb, _RockSlate.rgb, smoothstep(0.30, 0.72, r1));
                rock = lerp(rock, _RockWarm.rgb, smoothstep(0.55, 0.85, r2) * 0.65);
                float ero = VNoise(p * float3(1.0 / 38.0, 1.0 / 210.0, 1.0 / 38.0));   // vertical erosion channels
                rock *= lerp(0.74, 1.14, ero) * (1.0 + grain * 0.55 + sin(p.y / 21.0 + r1 * 7.0) * 0.04);
                rock *= lerp(0.80, 1.05, saturate(Ng.y));                          // steep faces a touch darker
                half3 snowAlb = _SnowColor.rgb * (0.94 + 0.06 * r1);

                // --- lighting: main light + SH hemisphere ---
                Light ml = GetMainLight(TransformWorldToShadowCoord(p));
                half atten = ml.shadowAttenuation * ml.distanceAttenuation;
                half ndl = saturate(dot(N, ml.direction));
                half ndlS = saturate((dot(N, ml.direction) + 0.15) / 1.15);
                half3 amb = SampleSH(N);
                half3 rockC = rock * (ml.color * ndl * atten + amb * 0.8);
                half3 V = normalize(_WorldSpaceCameraPos - p);
                half3 H = normalize(ml.direction + V);
                half spec = pow(saturate(dot(N, H)), 28.0) * 0.06 * atten;
                half lit = ndlS * atten;
                half3 snowC = snowAlb * (ml.color * ndlS * atten + amb * lerp(_SnowShadow.rgb, half3(1,1,1), lit)) + ml.color * spec;
                snowC = lerp(snowC, snowC * _SnowShadow.rgb, (1.0 - lit) * 0.35);
                half3 col = lerp(rockC, snowC, snow);

                // --- alpine blue distance haze ---
                float hz = 1.0 - exp(-max(dist - _HazeStart, 0.0) * _HazeDensity);
                hz *= lerp(1.0, 0.6, saturate(p.y / _HazeHeight));
                hz = min(hz, _HazeMax);
                half3 hazeC = _HazeColor.rgb * (0.80 + 0.20 * saturate(ml.color));
                col = lerp(col, hazeC, hz);
                col = MixFog(col, i.fogFactor);
                return half4(col, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vertD
            #pragma fragment fragD
            #pragma multi_compile_instancing
            struct A { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Vd { float4 positionCS : SV_POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Vd vertD(A v) { Vd o = (Vd)0; UNITY_SETUP_INSTANCE_ID(v); UNITY_TRANSFER_INSTANCE_ID(v, o); o.positionCS = TransformObjectToHClip(v.positionOS.xyz); return o; }
            half fragD(Vd i) : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vertN
            #pragma fragment fragN
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Vn { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Vn vertN(A v) { Vn o = (Vn)0; UNITY_SETUP_INSTANCE_ID(v); UNITY_TRANSFER_INSTANCE_ID(v, o); o.positionCS = TransformObjectToHClip(v.positionOS.xyz); o.normalWS = TransformObjectToWorldNormal(v.normalOS); return o; }
            half4 fragN(Vn i) : SV_Target
            {
                #if defined(_GBUFFER_NORMALS_OCT)
                    float3 n = normalize(i.normalWS); float2 oc = PackNormalOctQuadEncode(n); float2 r = saturate(oc * 0.5 + 0.5); return half4(PackFloat2To888(r), 0.0);
                #else
                    return half4(NormalizeNormalPerPixel(i.normalWS), 0.0);
                #endif
            }
            ENDHLSL
        }
    }
    FallBack Off
}
