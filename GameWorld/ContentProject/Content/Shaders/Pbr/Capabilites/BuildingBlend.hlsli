#ifndef BUILDINGBLEND_HLSLI
#define BUILDINGBLEND_HLSLI

#include "../InputLayouts.hlsli"
#include "../TextureSamplers.hlsli"
#include "../Helpers/MathFunctions.hlsli"

// The game's rigid_building_blend.xml.shader, read off its compiled pixel shader. Set by BuildingBlend.cs.
bool CapabilityFlag_ApplyBuildingBlend = false;

Texture2DArray<float4> Blend_BaseColours;
Texture2DArray<float4> Blend_MaterialMaps;
Texture2DArray<float4> Blend_Normals;
Texture2D<float4> Blend_Noise;
Texture2D<float4> Blend_Dirt;
bool Blend_UseDirt = false;

float Blend_Multiplier = 1;
float2 Blend_NoiseTiling = float2(1, 1);
float Blend_Pow = 1;

void ApplyBuildingBlend(in PixelInputType input, inout GBufferMaterial material)
{
    // The colour is in file order, which the game reads as BGRA: its r, g and b are z, y and x here
    float noise = Blend_Noise.Sample(SampleType, input.tex * Blend_NoiseTiling).a;
    float overlayAmount = min(pow(abs(input.colour.z + input.colour.z * noise * Blend_Multiplier), Blend_Pow), 1);
    float3 base = float3(input.tex, floor((input.colour.y + 0.02f) * 25));
    float3 overlay = float3(input.tex, floor((input.colour.x + 0.02f) * 25));

    float4 baseColour = Blend_BaseColours.Sample(SampleType, base);
    float4 overlayColour = Blend_BaseColours.Sample(SampleType, overlay);
    material.diffuse.rgb = lerp(_linear(baseColour.rgb), _linear(overlayColour.rgb), overlayAmount);
    material.diffuse.a = 1;

    if (Blend_UseDirt)
        material.diffuse.rgb = saturate(material.diffuse.rgb * 2 * _linear(Blend_Dirt.Sample(SampleType, input.tex1).rgb));

    float2 metalRough = lerp(Blend_MaterialMaps.Sample(SampleType, base).rg, Blend_MaterialMaps.Sample(SampleType, overlay).rg, overlayAmount);
    material.metalness = metalRough.r;
    material.roughness = metalRough.g;

    material.pixelNormal = DecodePixelNormal(input, lerp(Blend_Normals.Sample(s_normal, base), Blend_Normals.Sample(s_normal, overlay), overlayAmount));
}

#endif
