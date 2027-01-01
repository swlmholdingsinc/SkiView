// com.unity.render-pipelines.universal copyright © 2020 Unity Technologies ApS
// Licensed under the Unity Companion License for Unity-dependent projects--see [Unity Companion License](http://www.unity3d.com/legal/licenses/Unity_Companion_License).
// Unity Companion License (current text): https://unity.com/legal/licenses/unity-companion-license
// Derived from URP 17.3.0 Shaders/LitForwardPass.hlsl (LitPassFragment l.223-270). Modified by SWLM Holdings Inc (Dec 2026): fragment renamed, one uniform-branch call into SWLM-original SkiView/Gear125Wet.hlsl.
// Unity-only (Companion Use); must not be used outside Unity (e.g. the Unreal port).
// PROPOSAL (Nora gear-wet shader-proposal-v1.2). NOT APPLIED, NOT COMPILED.
// v1.2: the wet call is guarded by a uniform branch on _G125WetAmount (CBUFFER, LitInput copy). At amount <= 0 the fragment
// runs exactly the LitPassFragment statements in the same order; surfaceData is never touched. No new keyword.
// Forward fragment for SkiView/Gear125WetLit. Uses URP 17.3.0 LitForwardPass.hlsl unchanged (vertex, Varyings, InitializeInputData,
// InitializeBakedGIData) and mirrors LitPassFragment (LitForwardPass.hlsl l.223-270) line for line, with ONE inserted call:
// G125ApplyWet right after InitializeStandardLitSurfaceData (l.245), before LOD cross-fade, decals and lighting.
#ifndef SKIVIEW_GEAR125WET_FORWARD_PASS_INCLUDED
#define SKIVIEW_GEAR125WET_FORWARD_PASS_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"

#include "SkiView/Gear125Wet.hlsl"   // SWLM-original wet/dry math (G125ApplyWet), moved out in v1.3
float4 _SVSkierCover;
float _SVWaterClipY;

void G125WetLitFragment(
    Varyings input
    , out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

#if defined(_PARALLAXMAP)
#if defined(REQUIRES_TANGENT_SPACE_VIEW_DIR_INTERPOLATOR)
    half3 viewDirTS = input.viewDirTS;
#else
    half3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
    half3 viewDirTS = GetViewDirectionTangentSpace(input.tangentWS, input.normalWS, viewDirWS);
#endif
    ApplyPerPixelDisplacement(viewDirTS, input.uv);
#endif

    if (_SVSkierCover.w > 0.05 && input.positionWS.y < _SVWaterClipY) discard;
    SurfaceData surfaceData;
    InitializeStandardLitSurfaceData(input.uv, surfaceData);
    UNITY_BRANCH                                   // = [branch]; uniform per draw (material CBUFFER), no divergence
    if (_G125WetAmount > 0.0h)                     // zero path: skip entirely, no lerp/max on surfaceData
    {
        G125ApplyWet(input.uv, surfaceData);       // <-- the only addition vs LitPassFragment
    }

#ifdef LOD_FADE_CROSSFADE
    LODFadeCrossFade(input.positionCS);
#endif

    InputData inputData;
    InitializeInputData(input, surfaceData.normalTS, inputData);
    SETUP_DEBUG_TEXTURE_DATA(inputData, UNDO_TRANSFORM_TEX(input.uv, _BaseMap));

#if defined(_DBUFFER)
    ApplyDecalToSurfaceData(input.positionCS, surfaceData, inputData);
#endif

    InitializeBakedGIData(input, inputData);

    half4 color = UniversalFragmentPBR(inputData, surfaceData);
    color.rgb = MixFog(color.rgb, inputData.fogCoord);
    color.a = OutputAlpha(color.a, IsSurfaceTypeTransparent(_Surface));

    outColor = color;

#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif
