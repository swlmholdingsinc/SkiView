// Opaque skier gear that can be cut at the waterline during the deep-water sit and the vest float.
// URP Lit gear otherwise draws on top of the lake, so a chest-deep body reads as sitting on the surface.
Shader "SkiView/SkierWaterClipLit"
{
    Properties
    {
        _BaseMap ("Albedo", 2D) = "white" {}
        _BaseColor ("Color", Color) = (1,1,1,1)
        _BumpMap ("Normal", 2D) = "bump" {}
        _BumpScale ("Normal scale", Float) = 1
        _Smoothness ("Smoothness", Range(0,1)) = 0.35
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            ZWrite On
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            // Cover and clip are globals. Loose uniforms were treated as material defaults of 0, so the sit drew on top of the lake.
            float4 _SVSkierCover;
            float _SVWaterClipY;
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST, _BaseColor;
            float _BumpScale, _Smoothness;
            CBUFFER_END

            struct A { float4 posOS:POSITION; float3 nOS:NORMAL; float4 tOS:TANGENT; float2 uv:TEXCOORD0; };
            struct V { float4 cs:SV_POSITION; float3 ws:TEXCOORD0; float3 n:TEXCOORD1; float4 t:TEXCOORD2; float2 uv:TEXCOORD3; float fog:TEXCOORD4; };

            V vert(A i)
            {
                V o;
                VertexPositionInputs p = GetVertexPositionInputs(i.posOS.xyz);
                VertexNormalInputs n = GetVertexNormalInputs(i.nOS, i.tOS);
                o.cs = p.positionCS; o.ws = p.positionWS; o.n = n.normalWS; o.t = float4(n.tangentWS, i.tOS.w);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap); o.fog = ComputeFogFactor(o.cs.z);
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                if (_SVSkierCover.w > 0.05 && i.ws.y < _SVWaterClipY) discard;
                float4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                float3 n = normalize(i.n);
                Light L = GetMainLight();
                float nd = saturate(dot(n, L.direction));
                float3 col = albedo.rgb * (nd * L.color * 0.85 + SampleSH(n) + 0.18);
                float3 h = normalize(L.direction + GetWorldSpaceNormalizeViewDir(i.ws));
                col += L.color * _Smoothness * pow(saturate(dot(n, h)), 24) * 0.25;
                col = MixFog(col, i.fog);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
