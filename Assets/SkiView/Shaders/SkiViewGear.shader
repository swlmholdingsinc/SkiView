Shader "SkiView/Gear"
{
    Properties
    {
        _BaseMap ("Albedo", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (0.5, 0.5, 0.5, 1)
        _BumpMap ("Normal", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Float) = 1
        _MaskMS ("Mask (R metallic, G AO, B wet, A smoothness)", 2D) = "white" {}
        _Smoothness ("Smoothness", Range(0,1)) = 0.4
        _TintMask ("Tint Mask (RGBA = Primary/Secondary/Accent/Graphic)", 2D) = "black" {}
        _GarmentSet ("Garment Set (0 slalom, 1 jump)", Float) = 0
        _TintVest_Primary ("Vest Primary", Color) = (0.5,0.5,0.5,1)
        _TintVest_Secondary ("Vest Secondary", Color) = (0.5,0.5,0.5,1)
        _TintVest_Accent ("Vest Accent", Color) = (0.5,0.5,0.5,1)
        _TintShorts_Primary ("Shorts Primary", Color) = (0.5,0.5,0.5,1)
        _TintShorts_Secondary ("Shorts Secondary", Color) = (0.5,0.5,0.5,1)
        _TintShorts_Accent ("Shorts Accent", Color) = (0.5,0.5,0.5,1)
        _TintGloves_Primary ("Gloves Primary", Color) = (0.5,0.5,0.5,1)
        _TintGloves_Secondary ("Gloves Secondary", Color) = (0.5,0.5,0.5,1)
        _TintGloves_Accent ("Gloves Accent", Color) = (0.5,0.5,0.5,1)
        _TintHelmet_Primary ("Helmet Primary", Color) = (0.5,0.5,0.5,1)
        _TintHelmet_Secondary ("Helmet Secondary", Color) = (0.5,0.5,0.5,1)
        _TintHelmet_Accent ("Helmet Accent", Color) = (0.5,0.5,0.5,1)
        _GraphicColor ("Graphic Color", Color) = (1,1,1,1)
        _GraphicStrength ("Graphic Strength", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            TEXTURE2D(_MaskMS); SAMPLER(sampler_MaskMS);
            TEXTURE2D(_TintMask); SAMPLER(sampler_TintMask);
            float4 _BaseMap_ST, _BaseColor;
            float _BumpScale, _Smoothness, _GarmentSet, _GraphicStrength;
            float4 _TintVest_Primary, _TintVest_Secondary, _TintVest_Accent;
            float4 _TintShorts_Primary, _TintShorts_Secondary, _TintShorts_Accent;
            float4 _TintGloves_Primary, _TintGloves_Secondary, _TintGloves_Accent;
            float4 _TintHelmet_Primary, _TintHelmet_Secondary, _TintHelmet_Accent;
            float4 _GraphicColor;
            struct A { float4 pos:POSITION; float3 n:NORMAL; float4 t:TANGENT; float2 uv:TEXCOORD0; };
            struct V { float4 cs:SV_POSITION; float2 uv:TEXCOORD0; float3 n:TEXCOORD1; float4 t:TEXCOORD2; float fog:TEXCOORD3; };
            V vert(A i)
            {
                V o; VertexPositionInputs p = GetVertexPositionInputs(i.pos.xyz);
                VertexNormalInputs n = GetVertexNormalInputs(i.n, i.t);
                o.cs = p.positionCS; o.uv = TRANSFORM_TEX(i.uv, _BaseMap); o.n = n.normalWS; o.t = float4(n.tangentWS, i.t.w); o.fog = ComputeFogFactor(o.cs.z);
                return o;
            }
            // GEAR-CHANNEL-MAP_v2 §1: u < 0.5 → vest (0); else v ≥ 0.5 → shorts (1); else jump v ≥ 0.125 → gloves (2) else helmet (3). Slalom has no helmet: v < 0.5 → gloves.
            int GarmentId(float2 uv)
            {
                if (uv.x < 0.5) return 0;
                if (uv.y >= 0.5) return 1;
                if (_GarmentSet > 0.5 && uv.y < 0.125) return 3;
                return 2;
            }
            float3 TintRow(int id, float ch, float3 base)
            {
                float3 p, s, a;
                if (id == 0) { p = _TintVest_Primary.rgb; s = _TintVest_Secondary.rgb; a = _TintVest_Accent.rgb; }
                else if (id == 1) { p = _TintShorts_Primary.rgb; s = _TintShorts_Secondary.rgb; a = _TintShorts_Accent.rgb; }
                else if (id == 3) { p = _TintHelmet_Primary.rgb; s = _TintHelmet_Secondary.rgb; a = _TintHelmet_Accent.rgb; }
                else { p = _TintGloves_Primary.rgb; s = _TintGloves_Secondary.rgb; a = _TintGloves_Accent.rgb; }
                float3 col = base;
                // ch is not used as a single channel here; the lerp chain is applied in frag from the mask.
                col = col; // keep p,s,a via the mask in frag — this helper is unused
                return col;
            }
            half4 frag(V i) : SV_Target
            {
                float4 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                float4 m = SAMPLE_TEXTURE2D(_TintMask, sampler_TintMask, i.uv);
                float4 ms = SAMPLE_TEXTURE2D(_MaskMS, sampler_MaskMS, i.uv);
                int id = GarmentId(i.uv);
                float3 p, s, a;
                if (id == 0) { p = _TintVest_Primary.rgb; s = _TintVest_Secondary.rgb; a = _TintVest_Accent.rgb; }
                else if (id == 1) { p = _TintShorts_Primary.rgb; s = _TintShorts_Secondary.rgb; a = _TintShorts_Accent.rgb; }
                else if (id == 3) { p = _TintHelmet_Primary.rgb; s = _TintHelmet_Secondary.rgb; a = _TintHelmet_Accent.rgb; }
                else { p = _TintGloves_Primary.rgb; s = _TintGloves_Secondary.rgb; a = _TintGloves_Accent.rgb; }
                float3 albedo = base.rgb;
                albedo = lerp(albedo, base.rgb * p, m.r);
                albedo = lerp(albedo, base.rgb * s, m.g);
                albedo = lerp(albedo, base.rgb * a, m.b);
                albedo = lerp(albedo, _GraphicColor.rgb, m.a * _GraphicStrength);
                float3 n = normalize(i.n);
                Light L = GetMainLight();
                float nd = saturate(dot(n, L.direction));
                float3 col = albedo * (nd * L.color + SampleSH(n));
                float smooth = ms.a * _Smoothness;
                col += L.color * smooth * pow(saturate(dot(n, normalize(L.direction + GetWorldSpaceNormalizeViewDir(float3(0,0,0))))), 16);
                col *= ms.g; // AO
                col = MixFog(col, i.fog);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
