#include "lumyte.slang"
struct StrokeStripArguments2D { GpuBufferRef<float4> Data; float2 Size; uint Tuning; };
ConstantBuffer<StrokeStripArguments2D> arguments;
struct Output { float4 Position:SV_Position; nointerpolation float4 Region:TEXCOORD0; };
[shader("vertex")]
Output main(uint vertex:SV_VertexID,uint instance:SV_InstanceID)
{
    float4 edge=arguments.Data.Load(instance);
    float2 anchor=arguments.Data.Load(arguments.Tuning*2).xy-4;
    float2 p=vertex==0 ? anchor : vertex==1 ? edge.xy*4 : edge.zw*4;
    Output output;
    output.Position=float4(p.x*2/arguments.Size.x-1,1-p.y*2/arguments.Size.y,0,1);
    output.Region=float4(0,0,arguments.Size);
    return output;
}
