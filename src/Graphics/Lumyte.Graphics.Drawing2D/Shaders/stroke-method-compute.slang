#include "lumyte.slang"
#include "stroke-method-frame.slang"
struct StrokeComputeArguments2D
{
    GpuBufferRef<float4> Geometry;
    GpuBufferRef<float4> Frame;
    GpuRWBufferRef<uint> Coverage;
    uint First; uint Tasks; uint MaximumPrimitives; uint Tuning;
};
ConstantBuffer<StrokeComputeArguments2D> arguments;
groupshared float4 vertices[192];
groupshared uint candidates[64];
groupshared uint candidateCount;
float cross2(float2 a,float2 b) { return a.x*b.y-a.y*b.x; }

[shader("compute")]
[numthreads(16,16,1)]
void main(uint3 group:SV_GroupID,uint3 thread:SV_GroupThreadID)
{
    uint taskIndex=group.x+group.y*65535;
    if(taskIndex>=arguments.Tasks) return;
    uint4 task=asuint(arguments.Frame.Load(arguments.First+taskIndex));
    uint shape=task.x, lane=thread.x+thread.y*16;
    StrokeFrameData frame=loadStrokeFrame(arguments.Frame,shape);
    float4 tx=frame.Tx,ty=frame.Ty,bounds=frame.Bounds,atlas=frame.Atlas;
    float4 clip=frame.Clip;
    uint2 local=task.yz+thread.xy;
    bool valid=all(local<uint2(bounds.zw));
    uint4 geometry=asuint(arguments.Frame.Load(arguments.Tuning!=0 ? task.w : shape*7+5));
    float2 tile=bounds.xy+float2(task.yz);
    float2 pixel=bounds.xy+float2(local);
    uint hits=0,outer=0;
    bool visible=arguments.Tuning==0 || (geometry.y!=0 && (atlas.z==0 || all(min(bounds.xy+bounds.zw,clip.zw)>max(bounds.xy,clip.xy))));
    if(visible)
    {
        [unroll] for(uint sample=0;sample<16;sample++)
        {
            float2 point=pixel+(float2(sample%4,sample/4)+0.5)/4;
            if(atlas.z==0 || (all(point>=clip.xy)&&all(point<clip.zw))) outer|=1u<<sample;
        }
    }
    // The loop bound is a root uniform, bucketed on CPU. All lanes reach every barrier.
    for(uint base=0;base<arguments.MaximumPrimitives;base+=64)
    {
        uint batch=min(64u,arguments.MaximumPrimitives-base);
        if(lane<batch && (arguments.Tuning==0 || base+lane<geometry.y)) candidates[lane]=0;
        if(arguments.Tuning==0) GroupMemoryBarrierWithGroupSync();
        if(lane<batch && base+lane<geometry.y && visible)
        {
            uint first=asuint(arguments.Frame.Load(geometry.x+base+lane).x)*(arguments.Tuning!=0 ? 3 : 4);
            float4 a=arguments.Geometry.Load(first),b=arguments.Geometry.Load(first+1),c=arguments.Geometry.Load(first+2);
            float2 pa=float2(dot(tx.xyz,float3(a.xy,1)),dot(ty.xyz,float3(a.xy,1)));
            float2 pb=float2(dot(tx.xyz,float3(b.xy,1)),dot(ty.xyz,float3(b.xy,1)));
            float2 pc=float2(dot(tx.xyz,float3(c.xy,1)),dot(ty.xyz,float3(c.xy,1)));
            float area=cross2(pb-pa,pc-pa);
            if(abs(area)>1e-20 && all(max(pa,max(pb,pc))>=tile) && all(min(pa,min(pb,pc))<=tile+16))
            {
                candidates[lane]=1;
                vertices[lane*3]=float4(pa,1/area,0);
                vertices[lane*3+1]=float4(pb,0,0);
                vertices[lane*3+2]=float4(pc,0,0);
            }
        }
        GroupMemoryBarrierWithGroupSync();
        if(lane==0)
        {
            uint count=0;
            uint limit=arguments.Tuning!=0 ? (visible ? min(batch,geometry.y>base ? geometry.y-base : 0u) : 0u) : batch;
            for(uint index=0;index<limit;index++)
            {
                if(candidates[index]!=0) candidates[count++]=index;
            }
            candidateCount=count;
        }
        GroupMemoryBarrierWithGroupSync();
        if(valid && hits!=outer)
        {
            for(uint candidate=0;candidate<candidateCount;candidate++)
            {
                uint index=candidates[candidate]*3;
                float4 a=vertices[index],b=vertices[index+1],c=vertices[index+2];
                if(arguments.Tuning!=0)
                {
                    float2 point=pixel+0.125;
                    float u0=cross2(b.xy-point,c.xy-point)*a.z;
                    float v0=cross2(c.xy-point,a.xy-point)*a.z;
                    float2 du=float2(b.y-c.y,c.x-b.x)*(a.z*0.25);
                    float2 dv=float2(c.y-a.y,a.x-c.x)*(a.z*0.25);
                    [unroll] for(uint sample=0;sample<16;sample++)
                    {
                        uint bit=1u<<sample;
                        if((outer&bit)==0 || (hits&bit)!=0) continue;
                        float2 offset=float2(sample%4,sample/4);
                        float u=u0+dot(du,offset),v=v0+dot(dv,offset);
                        if(u>=0 && v>=0 && 1-u-v>=0) hits|=bit;
                    }
                    if(hits==outer) break;
                }
                else
                {
                    [unroll] for(uint sample=0;sample<16;sample++)
                    {
                        uint bit=1u<<sample;
                        if((outer&bit)==0 || (hits&bit)!=0) continue;
                        float2 point=pixel+(float2(sample%4,sample/4)+0.5)/4;
                        float u=cross2(b.xy-point,c.xy-point)*a.z;
                        float v=cross2(c.xy-point,a.xy-point)*a.z;
                        if(u>=0 && v>=0 && 1-u-v>=0) hits|=bit;
                    }
                }
            }
        }
        GroupMemoryBarrierWithGroupSync();
    }
    if(valid)
    {
        uint2 at=uint2(atlas.xy)+local;
        arguments.Coverage.Store(at.y*2048+at.x,hits);
    }
}
