#include "lumyte.slang"
// Shares the existing typed argument ABI, not the triangle-based algorithm.
struct StrokeComputeArguments2D
{
    GpuBufferRef<float4> Geometry; GpuBufferRef<float4> Frame;
    GpuRWBufferRef<uint> Coverage;
    uint First; uint Tasks; uint MaximumPrimitives; uint Tuning;
};
ConstantBuffer<StrokeComputeArguments2D> arguments;
float2 evaluate(float2 a,float2 b,float2 c,float2 d,uint degree,float t)
{
    if(degree==1) return lerp(a,b,t);
    float2 ab=lerp(a,b,t),bc=lerp(b,c,t);
    if(degree==2) return lerp(ab,bc,t);
    return lerp(lerp(ab,bc,t),lerp(bc,lerp(c,d,t),t),t);
}
[shader("compute")]
[numthreads(16,16,1)]
void main(uint3 group:SV_GroupID,uint3 thread:SV_GroupThreadID)
{
    uint index=group.x+group.y*65535;
    if(index>=arguments.Tasks) return;
    uint4 task=asuint(arguments.Frame.Load(arguments.First+index));
    uint2 pixel=task.xy+thread.xy;
    float4 bounds=arguments.Frame.Load(arguments.Tuning*7+2),clip=arguments.Frame.Load(arguments.Tuning*7+6);
    if(any(pixel>=uint2(bounds.xy+bounds.zw))) return;
    uint hits=0;
    for(uint sample=0;sample<16;sample++)
    {
        float2 point=float2(pixel)+(float2(sample%4,sample/4)+0.5)/4;
        if(any(point<clip.xy)||any(point>=clip.zw)) continue;
        int winding=0;
        for(uint candidate=0;candidate<task.w;candidate++)
        {
            uint first=asuint(arguments.Frame.Load(task.z+candidate).x)*3;
            float4 ab=arguments.Geometry.Load(first),cd=arguments.Geometry.Load(first+1),info=arguments.Geometry.Load(first+2);
            if(point.y<info.y || point.y>=info.z || point.x>=info.w) continue;
            uint degree=uint(info.x);
            float2 end=degree==1 ? ab.zw : degree==2 ? cd.xy : cd.zw;
            bool up=end.y>ab.y;
            bool right;
            if(degree==1)
            {
                float x=ab.x+(point.y-ab.y)*(end.x-ab.x)/(end.y-ab.y);
                right=x>point.x;
            }
            else
            {
                // CPU splits at y extrema, so each piece has exactly one root.
                // Solve relative to the sample: evaluating at e.g. y=1100 loses
                // low bits around small glyph boundaries near the footer.
                float2 a=ab.xy-point,b=ab.zw-point,c=cd.xy-point,d=cd.zw-point;
                float lo=0,hi=1;
                for(uint iteration=0;iteration<24;iteration++)
                {
                    float mid=(lo+hi)*0.5;
                    float2 p=evaluate(a,b,c,d,degree,mid);
                    if((p.y<0)==up) lo=mid; else hi=mid;
                }
                right=evaluate(a,b,c,d,degree,(lo+hi)*0.5).x>0;
            }
            if(right) winding+=up ? 1 : -1;
        }
        bool inside=arguments.MaximumPrimitives!=0 ? ((winding&1)!=0) : winding!=0;
        if(inside) hits|=1u<<sample;
    }
    arguments.Coverage.Store(pixel.y*2048+pixel.x,hits);
}
