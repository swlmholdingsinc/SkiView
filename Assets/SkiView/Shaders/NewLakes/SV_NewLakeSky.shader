// SV_NewLakeSky (Colin, new-lakes-r1, Dec 11 2026): procedural skybox for the 3 new lakes (nightfire, glaciermirror, calderacove).
// Brief 02: 3-stop gradient (zenith -> mid -> horizon), horizon glow (stadium rim / caldera haze), optional sun disc + bloom, optional
// wispy cirrus band (glaciermirror), optional sparse stars (nightfire). No textures, no lights, no Shader Graph, one pass, no keywords.
// _Exposure / _Tint follow Unity's stock skybox semantics (_Tint 0.5 grey = neutral, linear project) so SkiViewTimeOfDay presets work unchanged.
// _SunDir (world, towards the sun) is written once by SkiViewNewLakes (the skybox pass does not get a reliable main-light constant on every tier).
Shader "SkiView/NewLakeSky"
{
    Properties
    {
        _ZenithColor ("Zenith", Color) = (0.043, 0.071, 0.149, 1)
        _MidColor ("Mid", Color) = (0.102, 0.153, 0.267, 1)
        _HorizonColor ("Horizon", Color) = (0.149, 0.208, 0.329, 1)
        _GroundColor ("Below horizon", Color) = (0.03, 0.04, 0.06, 1)
        _MidHeight ("Mid stop (sin elevation)", Range(0.02, 0.9)) = 0.22
        _GlowColor ("Horizon glow", Color) = (0.30, 0.42, 0.62, 1)
        _Glow ("Horizon glow strength", Range(0, 4)) = 0.6
        _GlowWidth ("Horizon glow width (sin el)", Range(0.005, 0.5)) = 0.06
        _GlowSunBias ("Glow towards sun azimuth", Range(0, 4)) = 0
        _SunDir ("Sun dir (world, to sun)", Vector) = (0, 0.6, 0.8, 0)
        _SunColor ("Sun (HDR; black = no disc)", Color) = (0, 0, 0, 1)
        _SunSize ("Sun disc radius (deg)", Range(0.1, 5)) = 0.6
        _SunBloom ("Sun bloom strength", Range(0, 4)) = 0
        _SunBloomPow ("Sun bloom tightness", Range(1, 2000)) = 64
        _CirrusColor ("Cirrus", Color) = (1, 1, 1, 1)
        _Cirrus ("Cirrus amount", Range(0, 1)) = 0
        _CirrusEl ("Cirrus band centre (sin el)", Range(0, 1)) = 0.32
        _CirrusWidth ("Cirrus band width", Range(0.01, 1)) = 0.16
        _Stars ("Stars amount", Range(0, 2)) = 0
        _StarDensity ("Star cell density", Range(50, 600)) = 260
        _Tint ("Tint (0.5 = neutral)", Color) = (0.5, 0.5, 0.5, 0.5)
        _Exposure ("Exposure", Range(0, 8)) = 1
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off
        Pass
        {
            Name "Sky"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #define SV_COLORSPACE_DOUBLE 4.59479380   // unity_ColorSpaceDouble in a linear project (Ski View: m_ActiveColorSpace 1)
            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor; half4 _MidColor; half4 _HorizonColor; half4 _GroundColor; float _MidHeight;
                half4 _GlowColor; float _Glow; float _GlowWidth; float _GlowSunBias;
                float4 _SunDir; half4 _SunColor; float _SunSize; float _SunBloom; float _SunBloomPow;
                half4 _CirrusColor; float _Cirrus; float _CirrusEl; float _CirrusWidth;
                float _Stars; float _StarDensity; half4 _Tint; float _Exposure;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };
            float Hash3(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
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
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.dir = v.positionOS.xyz;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float y = d.y;
                float yu = saturate(y);
                float m = max(_MidHeight, 0.02);
                float3 col = yu < m ? lerp(_HorizonColor.rgb, _MidColor.rgb, pow(saturate(yu / m), 0.8))
                                    : lerp(_MidColor.rgb, _ZenithColor.rgb, pow(saturate((yu - m) / (1.0 - m)), 0.65));
                col = lerp(col, _GroundColor.rgb, saturate(-y * 6.0));
                float3 sd = normalize(_SunDir.xyz + float3(0, 1e-4, 0));
                float2 dh = normalize(d.xz + float2(1e-5, 0)); float2 sh = normalize(sd.xz + float2(1e-5, 0));
                float az = saturate(dot(dh, sh));
                float glow = exp(-abs(y) / max(_GlowWidth, 0.005)) * (1.0 + _GlowSunBias * az * az * az * az);
                col += _GlowColor.rgb * _Glow * glow;
                if (_Cirrus > 0.0)
                {
                    float band = exp(-pow((y - _CirrusEl) / max(_CirrusWidth, 0.01), 2.0));
                    float2 cp = d.xz / (yu + 0.12) * float2(1.2, 6.0) + float2(_Time.x * 0.35, 0.0);
                    float n = Noise2(cp) * 0.65 + Noise2(cp * 2.7 + 3.1) * 0.35;
                    col = lerp(col, _CirrusColor.rgb, saturate(smoothstep(0.48, 0.86, n) * band * _Cirrus));
                }
                if (_Stars > 0.0)
                {
                    float3 c = floor(d * _StarDensity);
                    float h = Hash3(c);
                    float tw = 0.75 + 0.25 * sin(_Time.y * (1.0 + 3.0 * h) + h * 40.0);
                    col += step(0.9972, h) * tw * _Stars * smoothstep(0.10, 0.40, y) * float3(0.85, 0.90, 1.0);
                }
                float mu = dot(d, sd);
                float disc = smoothstep(cos(radians(_SunSize)), cos(radians(_SunSize * 0.7)), mu);
                col += _SunColor.rgb * (disc * 8.0 + _SunBloom * pow(saturate(mu), _SunBloomPow));
                col *= _Tint.rgb * SV_COLORSPACE_DOUBLE * _Exposure;
                return half4((half3)col, 1.0h);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
