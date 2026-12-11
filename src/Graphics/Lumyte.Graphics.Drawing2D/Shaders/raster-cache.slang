#include "lumyte.slang"
struct RasterCacheArguments2D { GpuTextureRef Image; GpuSamplerRef Sampler; float2 Size; };
ConstantBuffer<RasterCacheArguments2D> arguments;
#if LUMYTE_VERTEX
[shader("vertex")]
float4 main(uint index : SV_VertexID) : SV_Position
{
    float2 positions[3] = { float2(-1, -1), float2(3, -1), float2(-1, 3) };
    return float4(positions[index], 0, 1);
}
#else
[shader("fragment")]
float4 main(float4 position : SV_Position) : SV_Target0
{
    return LumyteSampleGrad(arguments.Image, arguments.Sampler, position.xy / arguments.Size, float2(0, 0), float2(0, 0));
}
#endif
