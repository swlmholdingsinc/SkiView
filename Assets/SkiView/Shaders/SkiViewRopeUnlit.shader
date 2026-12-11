Shader "SkiView/RopeUnlit"
{
    // 6d2n (Colin): LineRenderer-safe unlit. The scene Rope.mat uses URP/Lit
    // (guid 933532a4…) with generateLightingData=0, which has no normals and
    // strips to Hidden/InternalErrorShader (error-magenta) in wide/rear/tower
    // player shots. This shader is vertex-colour * _BaseColor, UniversalForward,
    // no lighting, so it cannot be stripped the same way if kept in Resources.
    Properties
    {
        _BaseColor ("Color", Color) = (0.95, 0.82, 0.10, 1)
        [MainTexture] _BaseMap ("Albedo", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" "IgnoreProjector"="True" }
        Pass
        {
            Name "Unlit"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor, _BaseMap_ST;
            CBUFFER_END
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            struct A { float4 pos : POSITION; float4 col : COLOR; float2 uv : TEXCOORD0; };
            struct V { float4 cs : SV_POSITION; float4 col : COLOR; float2 uv : TEXCOORD0; float fog : TEXCOORD1; };
            V vert(A i)
            {
                V o;
                float3 ws = TransformObjectToWorld(i.pos.xyz);
                o.cs = TransformWorldToHClip(ws);
                o.col = i.col;
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                o.fog = ComputeFogFactor(o.cs.z);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half4 t = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                half3 c = _BaseColor.rgb * t.rgb * i.col.rgb;
                c = MixFog(c, i.fog);
                return half4(c, _BaseColor.a * t.a * i.col.a);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Off
            HLSLPROGRAM
            #pragma vertex vsh
            #pragma fragment fsh
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor, _BaseMap_ST;
            CBUFFER_END
            struct A { float4 pos : POSITION; };
            struct V { float4 cs : SV_POSITION; };
            V vsh(A v) { V o; o.cs = TransformObjectToHClip(v.pos.xyz); return o; }
            half4 fsh(V i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
    FallBack Off
}
