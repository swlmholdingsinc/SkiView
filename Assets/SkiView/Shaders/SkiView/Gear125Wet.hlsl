// SkiView/Gear125Wet.hlsl. SWLM Holdings Inc original code (gear wet/dry terms for #125). Not derived from Unity URP source.
// PROPOSAL (Nora gear-wet shader-proposal-v1.3). NOT APPLIED, NOT COMPILED.
// Requires, before inclusion: SurfaceData, half, SAMPLE_TEXTURE2D, _MetallicGlossMap/sampler_MetallicGlossMap and the
// _G125Wet* per-material fields (declared in the UnityPerMaterial CBUFFER of the LitInput copy for the SRP Batcher).
#ifndef SKIVIEW_GEAR125WET_INCLUDED
#define SKIVIEW_GEAR125WET_INCLUDED

// MaskMS (_MetallicGlossMap, LitInput l.127): R metal, G wet (mode 0) or porous (mode 1), B AO (NOT read), A smoothness.
// Identity when _G125WetAmount = 0: wet 0 -> albedo x1, smoothness max(s, 0) = s.
void G125ApplyWet(float2 uv, inout SurfaceData s)
{
    half g      = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, uv).g;
    half wet    = _G125WetAmount * lerp(g, 1.0h, _G125WetMaskMode);   // mode 1 (gloves): wet = constant x amount
    half porous = lerp(_G125WetPorous, g, _G125WetMaskMode);          // mode 1: G = porous (palm 1, back 0)
    s.albedo    *= lerp(1.0h, _G125WetPorousDarken, wet * porous);    // darkening on porous only
    s.smoothness = max(s.smoothness, _G125WetSmoothTarget * wet);     // F3: max, not add
}

#endif
