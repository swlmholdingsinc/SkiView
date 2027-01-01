// SV_LightCone (Colin, new-lakes-r1, Dec 11 2026): cheap unlit soft-gradient FX cards for the 3 new lakes. Two uses, one shader:
//  _Mode 0 = floodlight cone (additive: _SrcBlend One, _DstBlend One) on nf_floodlight_truss cone anchors (nightfire);
//  _Mode 1 = mist / haze card or band (alpha: _SrcBlend SrcAlpha, _DstBlend OneMinusSrcAlpha): waterfall base mist, glacier valley mist band,
//            caldera rim haze band.
// Zero lights, zero volumetric passes. Vertex colour a = per-card strength (combined meshes: one draw per material). Near-camera clear radius so a
// camera never flashes through a card, far fade = LOD2-distance cull. _SV_DEPTHFADE (soft intersection via _CameraDepthTexture) is a local
// multi_compile so both variants always ship; SkiViewNewLakes turns it OFF on Phone-L (SoftParticles off) and wherever no depth texture exists.
Shader "SkiView/LightCone"
{
    Properties
    {
        [HDR] _BaseColor ("Colour (HDR, a = max opacity in mist mode)", Color) = (0.85, 0.92, 1.0, 1)
        _Intensity ("Intensity", Range(0, 8)) = 0.6
        _Mode ("Mode (0 cone additive, 1 mist alpha)", Float) = 0
        _FadePow ("Cone falloff along beam", Range(0.3, 6)) = 1.6
        _NearClear ("Camera clear radius (m)", Float) = 8
        _FarStart ("Far fade start (m)", Float) = 450
        _FarEnd ("Far fade end (m)", Float) = 650
        _SoftDepth ("Soft intersection depth (m)", Float) = 3
        _Breakup ("Mist breakup", Range(0, 1)) = 0.35
        [HideInInspector] _SrcBlend ("Src", Float) = 1
        [HideInInspector] _DstBlend ("Dst", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "FXCard"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_local _ _SV_DEPTHFADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #if defined(_SV_DEPTHFADE)
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #endif
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor; float _Intensity; float _Mode; float _FadePow; float _NearClear; float _FarStart; float _FarEnd;
                float _SoftDepth; float _Breakup; float _SrcBlend; float _DstBlend;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 posWS : TEXCOORD1; float3 normalWS : TEXCOORD2;
                              float4 screen : TEXCOORD3; float4 color : TEXCOORD4; float fog : TEXCOORD5; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.uv = v.uv; o.color = v.color;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.screen = ComputeScreenPos(o.positionCS);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float3 cam = GetCameraPositionWS();
                float3 toCam = cam - i.posWS; float dist = length(toCam); float3 vdir = toCam / max(dist, 1e-3);
                float near = smoothstep(_NearClear, _NearClear * 2.0 + 1.0, dist);
                float far = 1.0 - smoothstep(_FarStart, max(_FarEnd, _FarStart + 1.0), dist);
                float soft = 1.0;
            #if defined(_SV_DEPTHFADE)
                float2 suv = i.screen.xy / max(i.screen.w, 1e-5);
                float sceneZ = LinearEyeDepth(SampleSceneDepth(suv), _ZBufferParams);
                soft = saturate((sceneZ - i.screen.w) / max(_SoftDepth, 0.01));
            #endif
                float a;
                if (_Mode < 0.5)
                {
                    float across = sin(PI * saturate(i.uv.x));
                    float edgeOn = saturate(abs(dot(normalize(i.normalWS), vdir)) * 1.6);
                    a = pow(saturate(1.0 - i.uv.y), _FadePow) * across * across * edgeOn;
                }
                else
                {
                    float t = _Time.y;
                    float br = 1.0 - _Breakup * (0.5 + 0.5 * sin(i.posWS.x * 0.021 + t * 0.05) * sin(i.posWS.z * 0.017 - t * 0.04));
                    a = sin(PI * saturate(i.uv.x)) * smoothstep(0.0, 0.15, i.uv.y) * pow(saturate(1.0 - i.uv.y), 1.5) * br;
                }
                a *= near * far * soft * i.color.a;
                if (_Mode < 0.5)
                {
                    float3 c = _BaseColor.rgb * i.color.rgb * (_Intensity * a);
                    c = MixFogColor(c, float3(0, 0, 0), i.fog);
                    return half4((half3)c, 0.0h);
                }
                float3 m = _BaseColor.rgb * i.color.rgb * _Intensity;
                m = MixFog(m, i.fog);
                return half4((half3)m, (half)saturate(a * _BaseColor.a));
            }
            ENDHLSL
        }
    }
    FallBack Off
}
