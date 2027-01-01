// Wave 3 living-lakes r1 (Colin, Dec 11 2026): W3-05 windsocks, course flags and tournament pennants. URP, custom HLSL (cloth vertex
// animation is GPU-only: zero bones, zero skinned meshes, zero CPU mesh rebuilds). No Shader Graph. SRP-Batcher compatible (one UnityPerMaterial).
// Vertex colour R = distance from the anchor pole (0 at the pole, 1 at the free tip: Nora's W3-05 bake rule), G = secondary colour mask
// (windsock white stripes), B = accent mask. UV1 = (anchor x, y, z in object space, kind) with kind 0 windsock, 1 flag, 2 pennant string.
// Wind: _SVW3Wind (dir x, dir z, strength 0..1, gust depth) and _SVW3Anim (1 animate, 0 static pose: Phone-L / Low) are published once per
// lake / preset change by SkiViewWave3Lakes.cs. The global _SVWind that VegWind reads is never written. Gusts are a deterministic function of _Time.
Shader "SkiView/W3WindCloth"
{
    Properties
    {
        _BaseMap ("Base Map", 2D) = "white" {}
        _BaseColor ("Primary", Color) = (1, 0.42, 0.05, 1)
        _ColorB ("Secondary (vertex G)", Color) = (0.95, 0.95, 0.93, 1)
        _ColorC ("Accent (vertex B)", Color) = (0.06, 0.20, 0.45, 1)
        _Translucency ("Back-light translucency", Range(0, 1)) = 0.45
        _AmpScale ("Motion scale", Range(0, 2)) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _ColorB;
            half4 _ColorC;
            half _Translucency;
            half _AmpScale;
        CBUFFER_END
        float4 _SVW3Wind;
        float _SVW3Anim;

        float W3Gust(float t, float seed)
        {
            return 1.0 + _SVW3Wind.w * (0.5 * sin(0.37 * t + seed) + 0.3 * sin(0.91 * t + 1.3 + seed) + 0.2 * sin(2.3 * t + 0.4 + seed));
        }
        // Rotates +X onto the wind direction (horizontal).
        float3 W3Yaw(float3 v, float2 d) { return float3(v.x * d.x - v.z * d.y, v.y, v.x * d.y + v.z * d.x); }
        // Pitch about +Z by -a (tip goes down for a > 0).
        float3 W3Droop(float3 v, float a) { float c = cos(a), s = sin(a); return float3(v.x * c + v.y * s, -v.x * s + v.y * c, v.z); }

        void W3Cloth(float3 posOS, float3 nrmOS, float4 anchorKind, float w, out float3 oPos, out float3 oNrm)
        {
            float3 anchor = anchorKind.xyz; float kind = anchorKind.w;
            float2 dir = _SVW3Wind.xy; dir = dot(dir, dir) > 1e-6 ? normalize(dir) : float2(0.8, 0.6);
            float anim = saturate(_SVW3Anim);
            float t = _Time.y * anim;
            float seed = frac(dot(anchor.xz, float2(0.0137, 0.0219))) * 6.2831853;
            float s = saturate(_SVW3Wind.z * lerp(1.0, W3Gust(t, seed), anim));
            float amp = _AmpScale;
            float3 rel = posOS - anchor;
            float3 n = nrmOS;
            if (kind < 0.5)
            {
                // windsock: built horizontal along +X. Fills and lifts with wind, droops when calm; travelling ripple along the tube.
                float pinch = 1.0 + 0.10 * amp * w * sin(6.0 * rel.x - 9.0 * t) * anim * s;
                rel.yz *= pinch;
                rel.z += 0.07 * amp * w * sin(3.1 * t + rel.x * 2.0 + seed) * s * anim;
                float droop = (1.0 - s) * 1.25 * (0.35 + 0.65 * w);
                rel = W3Droop(rel, droop); n = W3Droop(n, droop);
                rel = W3Yaw(rel, dir); n = W3Yaw(n, dir);
            }
            else if (kind < 1.5)
            {
                // flag: built along +X from the pole, vertical in Y. Hangs when calm, flies and waves downwind.
                float k = 2.4, om = 4.0 + 8.0 * s;
                rel.z += amp * w * (0.10 + 0.22 * s) * sin(k * rel.x - om * t + seed) * anim;
                float droop = (1.0 - s) * 1.15 * w;
                rel = W3Droop(rel, droop); n = W3Droop(n, droop);
                rel = W3Yaw(rel, dir); n = W3Yaw(n, dir);
            }
            else
            {
                // pennant string: triangles hang from a fixed line (no yaw). Swing downwind and flutter; w = distance below the line.
                float ph = frac(posOS.x * 0.37 + posOS.z * 0.53) * 6.2831853;
                float3 d3 = float3(dir.x, 0.0, dir.y);
                rel += d3 * amp * w * (0.30 * s + 0.06 * s * sin(7.0 * t + ph) * anim);
                rel.y += amp * w * 0.10 * s;
            }
            oPos = anchor + rel;
            oNrm = normalize(n);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 color : COLOR; float2 uv : TEXCOORD0; float4 anchor : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 normalWS : TEXCOORD1; half4 color : TEXCOORD2; float fog : TEXCOORD3; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 p, n; W3Cloth(v.positionOS.xyz, v.normalOS, v.anchor, saturate(v.color.r), p, n);
                float3 posWS = TransformObjectToWorld(p);
                o.positionCS = TransformWorldToHClip(posWS);
                o.normalWS = TransformObjectToWorldNormal(n);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.color = (half4)v.color;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half3 alb = lerp(lerp(_BaseColor.rgb, _ColorB.rgb, i.color.g), _ColorC.rgb, i.color.b);
                alb *= SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb;
                float3 nw = normalize(i.normalWS);
                Light ml = GetMainLight();
                float ndl = dot(nw, ml.direction);
                half diff = (half)(saturate(ndl) + _Translucency * saturate(-ndl));   // thin cloth: back-lit glow, no dark backside
                half3 col = alb * (ml.color * diff + SampleSH(nw) + SampleSH(-nw) * 0.5h);
                col = MixFog(col, i.fog);
                return half4(col, 1.0h);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            Cull Off
            ZWrite On
            ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 color : COLOR; float4 anchor : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 p, n; W3Cloth(v.positionOS.xyz, v.normalOS, v.anchor, saturate(v.color.r), p, n);
                o.positionCS = TransformWorldToHClip(TransformObjectToWorld(p));
                return o;
            }
            half frag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
    FallBack Off
}
