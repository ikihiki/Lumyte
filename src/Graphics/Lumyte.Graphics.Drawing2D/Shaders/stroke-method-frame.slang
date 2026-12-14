#ifndef LUMYTE_STROKE_METHOD_FRAME
#define LUMYTE_STROKE_METHOD_FRAME
struct StrokeFrameData
{
    float4 Tx; float4 Ty; float4 Bounds; float4 Atlas; float4 Color; float4 Clip;
};
StrokeFrameData loadStrokeFrame(GpuBufferRef<float4> frame,uint region)
{
    StrokeFrameData result;
    result.Bounds=frame.Load(region*7+2);
    result.Atlas=frame.Load(region*7+3);
    uint state=asuint(result.Atlas.w);
    if(state!=0)
    {
        state--;
        result.Tx=frame.Load(state);
        result.Ty=frame.Load(state+1);
        result.Bounds.xy+=floor(float2(result.Tx.z,result.Ty.z));
        result.Color=frame.Load(state+2);
        result.Clip=frame.Load(state+3);
    }
    else
    {
        result.Tx=frame.Load(region*7);
        result.Ty=frame.Load(region*7+1);
        result.Color=frame.Load(region*7+4);
        result.Clip=frame.Load(region*7+6);
    }
    return result;
}
#endif
