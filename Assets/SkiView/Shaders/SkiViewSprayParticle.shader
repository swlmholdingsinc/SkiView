// SKI VIEW spray particle (pass 14): soft, translucent water spray. Texture alpha x vertex colour, lit by the sky (SH) and
// the sun, with strong forward scattering when the spray is between the camera and the sun (backlit spray glows), and
// soft-particle fading against the scene depth so sheets and mist never show a hard edge where they meet the water.
Shader "SkiView/SprayParticle"
{
    Properties
    {
        _BaseMap ("Texture (A = density)", 2D) = "white" {}
        _Tint ("Tint", Color) = (0.93, 0.96, 1, 1)
        _Ambient ("Sky light", Float) = 1.0
        _Sun ("Sun light", Float) = 0.45
        _Scatter ("Forward scatter (backlit)", Float) = 2.2
        _ScatterPow ("Scatter sharpness", Float) = 6
        _SoftDist ("Soft particle distance (m)", Float) = 0.35
        _AlphaMul ("Alpha", Float) = 1
        _WaterFade ("Fade near the water surface (m)", Float) = 0.12
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" "PreviewType"="Plane" }
        Pass
        {
            Name "Spray"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            float _SV211SprayBacklit;   // 6d2n global, 0 = shipping, 1 = droplet glint + sun-forward lift
            // WAVE2 water-wake-r1 globals (WaterWakeWave2.cs). Not in UnityPerMaterial. Unset/0 = pre-Wave-2 path (value-identical).
            float _SVW2Spray;      // 1 = Henyey-Greenstein droplet scattering, thin-rim translucency, sky+lake-bounce tint, edge breakup
            float _SVW2SprayTier;  // 0 Low (no breakup noise / glints), 1 Med, 2 High
            float4 _SVW2SprayK;    // x HG g forward, y rim transmission gain, z edge erosion, w glint gain
            float w2hash(float3 p) { p = frac(p * float3(0.1031, 0.1030, 0.0973)); p += dot(p, p.yxz + 33.33); return frac((p.x + p.y) * p.z); }
            float w2HG(float g, float mu) { float d = 1.0 + g * g - 2.0 * g * mu; return (1.0 - g * g) / max(d * sqrt(d), 1e-4); }   // x4pi normalised
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST; float4 _Tint; float _Ambient, _Sun, _Scatter, _ScatterPow, _SoftDist, _AlphaMul, _WaterFade;
            CBUFFER_END
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            struct A { float4 pos : POSITION; float4 col : COLOR; float2 uv : TEXCOORD0; };
            struct V { float4 cs : SV_POSITION; float4 col : COLOR; float2 uv : TEXCOORD0; float3 ws : TEXCOORD1; float4 sp : TEXCOORD2; float fog : TEXCOORD3; };
            V vert(A i)
            {
                V o; o.ws = TransformObjectToWorld(i.pos.xyz); o.cs = TransformWorldToHClip(o.ws);
                o.col = i.col; o.uv = TRANSFORM_TEX(i.uv, _BaseMap); o.sp = ComputeScreenPos(o.cs); o.fog = ComputeFogFactor(o.cs.z);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half4 t = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                half a = t.a * i.col.a * _AlphaMul;
                // soft particles
                float2 suv = i.sp.xy / max(i.sp.w, 1e-5);
                float raw = SampleSceneDepth(suv);
                float sceneZ = LinearEyeDepth(raw, _ZBufferParams), partZ = i.sp.w;
                a *= saturate((sceneZ - partZ) / max(_SoftDist, 1e-3));
                a *= saturate(i.ws.y / max(_WaterFade, 1e-3));   // the lake surface is not in the depth texture: fade into it instead of a hard cut
                Light L = GetMainLight();
                float3 v = normalize(i.ws - _WorldSpaceCameraPos);
                half fwd = pow(saturate(dot(v, L.direction)), _ScatterPow);
                half3 sky = max(SampleSH(half3(0, 1, 0)), 0.05);
                half sun = _Sun;
                half sc = _Scatter;
                half amb = _Ambient;
                if (_SV211SprayBacklit > 0.5)
                {
                    // Translucent droplet read: keep sky cool/low so the sun lobe is the colour, add a tight glint.
                    sun = max(_Sun, 0.85);
                    sc = max(_Scatter, 2.6);
                    amb = min(_Ambient, 0.70);
                    fwd = max(fwd, pow(saturate(dot(v, L.direction)), max(_ScatterPow * 0.65, 2.5)));
                }
                half3 c = _Tint.rgb * t.rgb * i.col.rgb * (sky * amb + L.color * (sun + sc * fwd));
                if (_SV211SprayBacklit > 0.5)
                    c += L.color * _Tint.rgb * t.rgb * pow(saturate(dot(v, L.direction)), 12) * 1.4;
                if (_SVW2Spray > 0.5)
                {
                    // WAVE2 S-spray: replaces the lighting term only (texture, tint, vertex colour, soft-particle and water fades kept).
                    // Optical depth from coverage: thin rims single-scatter with a forward HG lobe (sun-backlit glow), thick cores go
                    // multiple-scatter (soft, near-isotropic). Sky = upper + lower (lake bounce) SH, so golden hour / overcast tint follows the lake.
                    float mu = dot(v, L.direction);                                   // 1 = looking through the spray toward the sun
                    float tau = -log(max(1.0 - saturate(a) * 0.98, 1e-3));
                    float ss = exp(-tau * 1.2) * _SVW2SprayK.y;                         // single-scatter (rim) fraction
                    float pSS = 0.82 * w2HG(_SVW2SprayK.x, mu) + 0.18 * w2HG(-0.25, mu);
                    float pMS = 0.70 + 0.30 * (0.5 + 0.5 * mu) + 1.2 * pow(saturate(mu), 4.0);   // multiple scatter keeps a diffused forward glow in the core
                    float phase = lerp(pMS, min(pSS, 9.0), saturate(ss));
                    half3 skyW2 = max(SampleSH(half3(0, 1, 0)) * 0.75 + SampleSH(half3(0, -1, 0)) * 0.40, 0.05);
                    half3 base = _Tint.rgb * t.rgb * i.col.rgb;
                    c = base * (skyW2 * amb + L.color * 1.05 * phase);
                    if (_SVW2SprayTier > 0.5)
                    {
                        // softer, broken edges: world-anchored droplet-cluster noise erodes only the soft rim (cores untouched)
                        float nz = w2hash(floor(i.ws * 18.0)) * 0.5 + w2hash(floor(i.ws * 7.0) + 17.0) * 0.5;
                        float edge = 1.0 - saturate(t.a * 1.6);
                        a *= lerp(1.0, smoothstep(0.15, 0.65, nz + 0.35 * t.a), _SVW2SprayK.z * edge);
                    }
                    if (_SVW2SprayTier > 1.5)
                    {
                        // rooster-tail highlights: sparse droplet glints inside the forward lobe (High only)
                        float gl = step(0.985, w2hash(floor(i.ws * 22.0) + floor(_Time.y * 12.0)));
                        c += L.color * gl * pow(saturate(mu), 3.0) * _SVW2SprayK.w * 2.0;
                    }
                }
                c = MixFog(c, i.fog);
                return half4(c, saturate(a));
            }
            ENDHLSL
        }
    }
}
