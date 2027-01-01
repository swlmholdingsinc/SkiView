// Wave 3 living-lakes r1 (Colin, Dec 11 2026): W3-12 distant soaring birds. One static mesh per lake holds every bird; the whole
// flight (orbit, altitude drift, bank, glide-and-flap) runs in the vertex shader from _Time, so the CPU does nothing per frame.
// Unlit silhouette + fog, no shadows, no lights. Vertex colour R = wing weight (0 body, 1 wing tip), G = underside / pale patch mask.
// UV1 = (orbit centre x, altitude, orbit centre z, radius), UV2 = (angular speed rad/s, phase, flap seed, size).
Shader "SkiView/W3Bird"
{
    Properties
    {
        _BaseColor ("Upper", Color) = (0.16, 0.14, 0.12, 1)
        _ColorB ("Under / pale patch (vertex G)", Color) = (0.80, 0.78, 0.74, 1)
        _Flap ("Flap depth", Range(0, 1)) = 0.6
        _Dihedral ("Glide dihedral", Range(0, 0.5)) = 0.12
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+10" }
        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _ColorB;
                half _Flap;
                half _Dihedral;
            CBUFFER_END
            float _SVW3Anim;
            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; float4 orbit : TEXCOORD1; float4 fly : TEXCOORD2; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : TEXCOORD0; float fog : TEXCOORD1; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                float t = _Time.y;
                float ang = v.fly.y + v.fly.x * t;
                float dirSign = v.fly.x >= 0.0 ? 1.0 : -1.0;
                float3 centre = float3(v.orbit.x, v.orbit.y + 1.5 * sin(0.3 * t + v.fly.y), v.orbit.z);
                float3 pos = centre + float3(cos(ang), 0.0, sin(ang)) * v.orbit.w;
                float3 fwd = dirSign * float3(-sin(ang), 0.0, cos(ang));
                float3 right = float3(fwd.z, 0.0, -fwd.x);
                float3 lp = v.positionOS.xyz * v.fly.w;
                float w = saturate(v.color.r);
                float flapGate = smoothstep(0.55, 1.0, sin(0.45 * t + v.fly.z)) * saturate(_SVW3Anim);
                lp.y += abs(lp.x) * (_Dihedral + _Flap * flapGate * sin(8.5 * t + v.fly.z)) * w;
                // bank into the turn (towards the orbit centre)
                float bank = 0.30 * dirSign;
                float cb = cos(bank), sb = sin(bank);
                float3 b = float3(lp.x * cb - lp.y * sb, lp.x * sb + lp.y * cb, lp.z);
                float3 posWS = pos + right * b.x + float3(0.0, b.y, 0.0) + fwd * b.z;
                o.positionCS = TransformWorldToHClip(posWS);
                o.color = (half4)v.color;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half3 col = lerp(_BaseColor.rgb, _ColorB.rgb, i.color.g);
                col = MixFog(col, i.fog);
                return half4(col, 1.0h);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
