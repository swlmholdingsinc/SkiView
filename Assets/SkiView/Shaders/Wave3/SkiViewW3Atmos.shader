// Wave 3 living-lakes r1 (Colin, Dec 11 2026): W3-12 Morning Glass water mist veil + Golden Hour / Morning horizon band.
// Transparent, unlit, ZWrite Off, no lights, no shadows, no depth texture read (works on every tier and WebGL). Alpha by camera distance
// (clear near the boat and skier, _NearClear metres), slow analytic breakup, vertex alpha = height gradient.
// _Follow = 1: mesh xz is re-centred on the camera (horizon band, radius _Radius); 0: world-fixed (mist sheet).
Shader "SkiView/W3Atmos"
{
    Properties
    {
        _BaseColor ("Colour (a = max opacity)", Color) = (0.80, 0.82, 0.86, 0.35)
        _NearClear ("Clear radius (m)", Float) = 70
        _NearRamp ("Fade-in distance (m)", Float) = 160
        _FarFade ("Far fade start (m)", Float) = 2000
        _Breakup ("Breakup depth", Range(0, 1)) = 0.35
        _Follow ("Follow camera", Float) = 0
        _Radius ("Band radius (m)", Float) = 900
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-50" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _NearClear;
                float _NearRamp;
                float _FarFade;
                half _Breakup;
                float _Follow;
                float _Radius;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; half a : TEXCOORD1; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 cam = GetCameraPositionWS();
                float3 p = v.positionOS.xyz;
                float3 posWS = _Follow > 0.5 ? float3(cam.x + p.x * _Radius, p.y, cam.z + p.z * _Radius) : TransformObjectToWorld(p);
                o.positionCS = TransformWorldToHClip(posWS);
                o.posWS = posWS;
                o.a = (half)v.color.a;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float3 cam = GetCameraPositionWS();
                float d = length(i.posWS.xz - cam.xz);
                float t = _Time.y;
                half near = (half)smoothstep(_NearClear, _NearClear + _NearRamp, d);
                half far = (half)(1.0 - smoothstep(_FarFade, _FarFade * 1.6, d));
                half br = (half)(1.0 - _Breakup * (0.5 + 0.5 * sin(i.posWS.x * 0.013 + t * 0.020) * sin(i.posWS.z * 0.017 - t * 0.015)));
                half a = _BaseColor.a * i.a * near * far * br;
                return half4(_BaseColor.rgb, a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
