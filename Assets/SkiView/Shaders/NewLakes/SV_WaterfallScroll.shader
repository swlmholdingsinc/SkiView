// SV_WaterfallScroll (Colin, new-lakes-r1, Dec 11 2026): shared waterfall ribbon shader for glaciermirror (alp_waterfall_ribbon) and
// calderacove (cal_waterfall_twin). Brief 02: single lightweight URP transparent / alpha-clipped shader, dual-layer vertical UV scroll (_SpeedY),
// foamy white crest at the lip (top) and the plunge (bottom), subtle vertex ripple, zero particles. Mesh contract (Nora): UV v = 0 at the lip,
// v = 1 at the plunge, u = 0..1 across. Main light + SH ambient only (no additional lights), fog, no depth / opaque texture reads.
Shader "SkiView/WaterfallScroll"
{
    Properties
    {
        _BaseColor ("Water tint (a = body opacity)", Color) = (0.62, 0.80, 0.84, 0.62)
        _FoamColor ("Foam", Color) = (0.96, 0.98, 1.0, 1)
        _SpeedY ("Scroll speed (uv/s)", Float) = 0.85
        _Speed2 ("Layer 2 speed ratio", Float) = 1.37
        _Streaks ("Streak scale (x cols, y rows)", Vector) = (18, 3.5, 0, 0)
        _CrestTop ("Lip crest band (v)", Range(0, 0.5)) = 0.10
        _CrestBottom ("Plunge foam band (v)", Range(0, 0.6)) = 0.22
        _Ripple ("Vertex ripple (m)", Range(0, 0.3)) = 0.05
        _Cutoff ("Alpha clip", Range(0, 0.5)) = 0.06
        _EdgeSoft ("Side edge softness (u)", Range(0.01, 0.5)) = 0.12
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-20" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Waterfall"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor; half4 _FoamColor; float _SpeedY; float _Speed2; float4 _Streaks;
                float _CrestTop; float _CrestBottom; float _Ripple; float _Cutoff; float _EdgeSoft;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 normalWS : TEXCOORD1; float fog : TEXCOORD2; };
            float Hash2(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Noise2(float2 p)
            {
                float2 i = floor(p); float2 f = frac(p); f = f * f * (3.0 - 2.0 * f);
                float a = Hash2(i), b = Hash2(i + float2(1, 0)), c = Hash2(i + float2(0, 1)), d = Hash2(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }
            Varyings vert(Attributes v)
            {
                Varyings o;
                float t = _Time.y;
                float3 p = v.positionOS.xyz + v.normalOS * (_Ripple * sin(v.uv.y * 21.0 - t * 6.3 + v.uv.x * 3.0) * (0.35 + 0.65 * v.uv.y));
                o.positionCS = TransformObjectToHClip(p);
                o.uv = v.uv;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 frag(Varyings i, bool face : SV_IsFrontFace) : SV_Target
            {
                float t = _Time.y;
                float2 s = _Streaks.xy;
                float l1 = Noise2(float2(i.uv.x * s.x, i.uv.y * s.y - t * _SpeedY * s.y));
                float l2 = Noise2(float2(i.uv.x * s.x * 1.7 + 0.31, i.uv.y * s.y * 0.8 - t * _SpeedY * _Speed2 * s.y * 0.8));
                float streak = l1 * 0.6 + l2 * 0.4;
                float crest = saturate(1.0 - i.uv.y / max(_CrestTop, 1e-3));
                float plunge = saturate((i.uv.y - (1.0 - _CrestBottom)) / max(_CrestBottom, 1e-3));
                float foam = saturate(max(crest, plunge * plunge) * (0.55 + 0.9 * streak) + smoothstep(0.62, 0.92, streak) * 0.35);
                float edge = smoothstep(0.0, _EdgeSoft, i.uv.x) * smoothstep(0.0, _EdgeSoft, 1.0 - i.uv.x);
                float a = saturate(_BaseColor.a * (0.55 + 0.45 * streak) + foam) * edge;
                clip(a - _Cutoff);
                float3 n = normalize(face ? i.normalWS : -i.normalWS);
                Light ml = GetMainLight();
                float3 lit = ml.color * (0.45 + 0.55 * saturate(dot(n, ml.direction))) + SampleSH(n);
                float3 col = lerp(_BaseColor.rgb, _FoamColor.rgb, foam) * lit;
                col = MixFog(col, i.fog);
                return half4((half3)col, (half)a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
