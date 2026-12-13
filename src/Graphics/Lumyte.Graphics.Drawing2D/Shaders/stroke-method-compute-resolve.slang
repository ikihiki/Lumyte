#include "lumyte.slang"
#include "scanline-coverage.slang"
#include "stroke-method-frame.slang"
struct StrokeComputeResolveArguments2D { GpuBufferRef<float4> Frame; GpuBufferRef<uint> Coverage; float2 Size; uint First; uint CoveragePitch; float4 Projection; float2 Translation; };
ConstantBuffer<StrokeComputeResolveArguments2D> arguments;
struct Output { float4 Position:SV_Position; nointerpolation uint Shape:TEXCOORD0; float2 Local:TEXCOORD1; };
#if LUMYTE_VERTEX
[shader("vertex")]
Output main(uint vertex:SV_VertexID,uint instance:SV_InstanceID)
{
    float2 corners[6]={float2(0,0),float2(1,0),float2(0,1),float2(0,1),float2(1,0),float2(1,1)};
    uint shape=arguments.First+instance;
    float4 bounds=loadStrokeFrame(arguments.Frame,shape).Bounds;
    float2 point=bounds.xy+corners[vertex]*bounds.zw;
    Output output;
    float2 projected=float2(dot(point,arguments.Projection.xy),dot(point,arguments.Projection.zw))+arguments.Translation;
    output.Position=float4(projected.x*2/arguments.Size.x-1,1-projected.y*2/arguments.Size.y,0,1);
    output.Local=point;
    output.Shape=shape;
    return output;
}
#else
[shader("fragment")]
float4 main(Output input):SV_Target0
{
    uint shape=input.Shape;
    bool identity=all(arguments.Projection==float4(1,0,0,1))&&all(arguments.Translation==0);
    float2 source=identity?input.Position.xy:input.Local;
    StrokeFrameData frame=loadStrokeFrame(arguments.Frame,shape);
    float4 bounds=frame.Bounds,atlas=frame.Atlas;
    if(any(source<bounds.xy)||any(source>=bounds.xy+bounds.zw)) return 0;
    uint2 local=uint2(floor(source)-bounds.xy);
    uint2 at=local+uint2(atlas.xy);
    uint hits;
    if(arguments.CoveragePitch==0) hits=loadScanlinePackedMask(arguments.Coverage,shape,local);
    else hits=arguments.Coverage.Load(at.y*arguments.CoveragePitch+at.x);
    return frame.Color*(float(countbits(hits))/16);
}
#endif
