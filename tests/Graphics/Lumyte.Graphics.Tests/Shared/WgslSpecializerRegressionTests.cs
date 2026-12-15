namespace Lumyte.Graphics.Tests;

/// <summary>Checks texture reference lowering before malformed WGSL can reach a native driver.</summary>
public sealed partial class WgslSpecializerRegressionTests
{
    private static string Shader(bool texturePointer, bool samplerPointer)
    {
        string texture = texturePointer ? "ptr<function, GpuTextureRef_std140_0>" : "GpuTextureRef_std140_0";
        string sampler = samplerPointer ? "ptr<function, GpuSamplerRef_std140_0>" : "GpuSamplerRef_std140_0";
        return $$"""
            struct GpuTextureRef_std140_0
            {
                @align(16) Id_1 : u32,
                @align(4) Offset_1 : u32,
                @align(8) Count_1 : u32,
                @align(4) Reserved_1 : u32,
            };
            struct GpuSamplerRef_std140_0
            {
                @align(16) Id_2 : u32,
                @align(4) Offset_2 : u32,
                @align(8) Count_2 : u32,
                @align(4) Reserved_2 : u32,
            };
            @binding(0) @group(0) var lumyteTexture0_0 : texture_2d<f32>;
            @binding(1) @group(0) var lumyteSampler0_0 : sampler;
            @binding(9) @group(0) var<storage, read> lumyteMap_0 : array<vec4<u32>>;
            fn LumyteSampleGrad_0(textureRef_0 : {{texture}}, samplerRef_0 : {{sampler}}, uv_0 : vec2<f32>, dx_0 : vec2<f32>, dy_0 : vec2<f32>) -> vec4<f32>
            {
                return vec4<f32>(0.0);
            }
            """;
    }
}
