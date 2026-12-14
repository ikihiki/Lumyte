#include "lumyte.slang"
struct StrokeStripArguments2D { GpuBufferRef<float4> Data; float2 Size; uint Tuning; uint First; };
ConstantBuffer<StrokeStripArguments2D> arguments;
struct Output { float4 Position:SV_Position; nointerpolation float4 Color:TEXCOORD0; };
#if LUMYTE_VERTEX
[shader("vertex")]
Output main(uint vertex:SV_VertexID,uint instance:SV_InstanceID)
{
    float2 corners[6]={float2(0,0),float2(1,0),float2(0,1),float2(0,1),float2(1,0),float2(1,1)};
    uint index=arguments.First+instance;
    float4 bounds=arguments.Data.Load(index*2);
    float2 point=bounds.xy+corners[vertex]*float2(bounds.z,arguments.Tuning!=0 ? bounds.w : 1);
    Output output;
    output.Position=float4(point.x*2/arguments.Size.x-1,1-point.y*2/arguments.Size.y,0,1);
    output.Color=arguments.Data.Load(index*2+1)*(arguments.Tuning!=0 ? 1 : bounds.w);
    return output;
}
#else
[shader("fragment")]
float4 main(Output input):SV_Target0 { return input.Color; }
#endif
