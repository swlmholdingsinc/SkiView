// lakes-bar (Colin): continuous world-distance exp2 fog converging to unity_FogColor / _HazeColor.
Shader "SkiView/BackdropHaze"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _HazeColor ("Haze colour", Color) = (0.74, 0.77, 0.81, 1)
        _SunDir ("Sun direction (world, to the sun)", Vector) = (0, 1, 0, 0)
        _Light ("Light level", Float) = 1
        _FogDensity ("Fog density (exp2)", Float) = 0.00055
        _HazeScaleY ("Height haze scale (m)", Float) = 180
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+20" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST; half4 _BaseColor; half4 _HazeColor; float4 _SunDir; half _Light; half _FogDensity; half _HazeScaleY;
        CBUFFER_END
        ENDHLSL
        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct A { float4 pos : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; half4 col : COLOR; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half4 col : COLOR; half shade : TEXCOORD1; float3 worldPos : TEXCOORD2; };
            V vert(A i)
            {
                V o; float3 wp = TransformObjectToWorld(i.pos.xyz);
                o.worldPos = wp; o.pos = TransformWorldToHClip(wp); o.uv = TRANSFORM_TEX(i.uv, _BaseMap); o.col = i.col;
                float3 n = TransformObjectToWorldNormal(i.n);
                o.shade = 0.70 + 0.30 * saturate(dot(n, normalize(_SunDir.xyz)) * 0.5 + 0.5);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half3 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb * i.col.rgb * i.shade * _Light;
                float dist = length(_WorldSpaceCameraPos - i.worldPos);
                float fogAmt = 1.0 - exp(-pow(dist * _FogDensity, 2));
                float heightAtt = exp(-max(0.0, i.worldPos.y) / max(1.0, _HazeScaleY));
                fogAmt = saturate(fogAmt * (0.55 + 0.45 * heightAtt));
                fogAmt = saturate(max(fogAmt, i.col.a * 0.35));
                half3 haze = _HazeColor.rgb;
                return half4(lerp(c, haze, fogAmt), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R Cull Off
            HLSLPROGRAM
            #pragma vertex dv
            #pragma fragment df
            float4 dv(float4 p : POSITION) : SV_POSITION { return TransformObjectToHClip(p.xyz); }
            half df() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
