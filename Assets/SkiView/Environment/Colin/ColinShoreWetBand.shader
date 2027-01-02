// Colin Reid — Shoreline Waterline Wet Band & Specular Sheen (URP 17.3.0, SRP Batcher compatible)
Shader "SkiView/ColinShoreWetBand"
{
    Properties
    {
        _WetColor ("Wet Darken Tint", Color) = (0.16, 0.13, 0.10, 1)
        _DarkenAlpha ("Wet Darken Strength", Range(0, 0.85)) = 0.52
        _SheenColor ("Wet Specular Sheen Color", Color) = (0.95, 0.97, 1.0, 1)
        _SheenStrength ("Wet Specular Sheen Strength", Range(0, 1.5)) = 0.58
        _SheenPower ("Wet Specular Power", Range(8, 256)) = 72
        _NoiseScale ("Organic Edge Noise Scale", Float) = 0.28
        _EdgeBreakup ("Edge Breakup Amount", Range(0, 0.6)) = 0.26
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-20" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "WetBand"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            Offset -1, -1

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _WetColor;
                float _DarkenAlpha;
                float4 _SheenColor;
                float _SheenStrength;
                float _SheenPower;
                float _NoiseScale;
                float _EdgeBreakup;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 color      : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float  wetMask    : TEXCOORD2;
                float  fogFactor  : TEXCOORD3;
            };

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float vnoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = hash21(i);
                float b = hash21(i + float2(1, 0));
                float c = hash21(i + float2(0, 1));
                float d = hash21(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs vp = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = vp.positionCS;
                o.positionWS = vp.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.wetMask = v.color.a;
                o.fogFactor = ComputeFogFactor(vp.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 np = i.positionWS.xz * _NoiseScale;
                float n = vnoise(np) * 0.65 + vnoise(np * 2.7 + 7.3) * 0.35;
                float mask = saturate((i.wetMask - (n - 0.5) * _EdgeBreakup) * 1.15);
                if (mask < 0.01) discard;

                float3 N = normalize(i.normalWS + float3((n - 0.5) * 0.08, 0.0, (vnoise(np * 1.9 + 3.1) - 0.5) * 0.08));
                float3 V = normalize(_WorldSpaceCameraPos - i.positionWS);
                Light L = GetMainLight();
                float3 H = normalize(L.direction + V);
                float NoH = saturate(dot(N, H));
                float NoV = saturate(dot(N, V));
                float fres = 0.08 + 0.92 * pow(1.0 - NoV, 4.0);

                float3 skyCol = SampleSH(float3(0, 1, 0));
                float spec = pow(NoH, _SheenPower) * _SheenStrength;
                float3 wetBase = _WetColor.rgb * (L.color * saturate(dot(N, L.direction)) * 0.55 + skyCol * 0.45);
                float3 sheen = (_SheenColor.rgb * L.color * spec + skyCol * fres * 0.35 * _SheenStrength);
                float3 col = wetBase + sheen;
                col = MixFog(col, i.fogFactor);

                float alpha = saturate(mask * (_DarkenAlpha + min(spec * 0.45 + fres * 0.14, 0.35)));
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
