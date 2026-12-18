#include "lumyte.slang"
#include "scanline-coverage.slang"
struct StrokeComputeArguments2D
{
    GpuBufferRef<float4> Geometry; GpuBufferRef<float4> Frame;
    GpuRWBufferRef<uint> Coverage;
    uint First; uint Tasks; uint MaximumPrimitives; uint Tuning;
};
#if LUMYTE_SCANLINE_BATCH
struct ScanlineBatchArguments2D
{
    GpuBufferRef<StrokeComputeArguments2D> Packets;
    uint First; uint Count; uint Tasks; uint MaximumPrimitives;
};
ConstantBuffer<ScanlineBatchArguments2D> arguments;
#else
ConstantBuffer<StrokeComputeArguments2D> arguments;
#endif
// One workgroup owns a physical row. Only these shared ORs are atomic;
// the final 16-sample mask has exactly one global writer per pixel.
#if LUMYTE_SCANLINE_COMPACT
// Direct batches supply flat row tasks and fit the WebGPU 16 KiB limit.
groupshared float crossings[1024];
groupshared int winding[1024];
#else
groupshared float crossings[2048];
groupshared int winding[2048];
groupshared uint4 selectedTask;
#endif
groupshared Atomic<uint> hits[2048];
[shader("compute")]
[numthreads(128,1,1)]
void main(uint3 group:SV_GroupID,uint lane:SV_GroupIndex)
{
    uint taskIndex=group.x+group.y*65535;
#if LUMYTE_SCANLINE_BATCH
    if(taskIndex>=arguments.Tasks) return;
    uint low=0,high=arguments.Count;
    while(low<high)
    {
        uint middle=(low+high)/2;
        uint end=arguments.Packets.Load(arguments.First+middle).MaximumPrimitives;
        if(end<=taskIndex) low=middle+1; else high=middle;
    }
    StrokeComputeArguments2D work=arguments.Packets.Load(arguments.First+low);
    uint previous=low==0 ? 0 : arguments.Packets.Load(arguments.First+low-1).MaximumPrimitives;
    taskIndex-=previous;
    uint padded=arguments.MaximumPrimitives;
    uint4 task;
    if(lane==0)
    {
        if((work.Tuning&2)!=0)
        {
            uint count=asuint(work.Frame.Load(work.First).x);
            uint low=0,high=count;
            while(low<high)
            {
                uint middle=(low+high)/2;
                uint end=asuint(work.Frame.Load(work.First+1+middle).x);
                if(end<=taskIndex) low=middle+1; else high=middle;
            }
            uint4 range=asuint(work.Frame.Load(work.First+1+low));
            uint previous=low==0 ? 0 : asuint(work.Frame.Load(work.First+low).x);
            task=asuint(work.Geometry.Load(range.z+taskIndex-previous));
            task.x=range.y;
            task.y=uint(int(task.y)+int(range.w));
        }
        else task=asuint(work.Frame.Load(work.First+taskIndex));
        selectedTask=task;
    }
    GroupMemoryBarrierWithGroupSync();
    task=selectedTask;
#else
    StrokeComputeArguments2D work=arguments;
    if(taskIndex>=work.Tasks) return;
    uint padded=work.MaximumPrimitives;
    uint4 task;
#if LUMYTE_SCANLINE_COMPACT
    task=asuint(work.Frame.Load(work.First+taskIndex));
#else
    if((work.Tuning&2)!=0)
    {
        if(lane==0)
        {
            // CPU supplies one visible interval per retained bucket/block, not one task per row.
            uint count=asuint(work.Frame.Load(work.First).x);
            uint low=0,high=count;
            while(low<high)
            {
                uint middle=(low+high)/2;
                uint end=asuint(work.Frame.Load(work.First+1+middle).x);
                if(end<=taskIndex) low=middle+1; else high=middle;
            }
            uint4 range=asuint(work.Frame.Load(work.First+1+low));
            uint previous=low==0 ? 0 : asuint(work.Frame.Load(work.First+low).x);
            task=asuint(work.Geometry.Load(range.z+taskIndex-previous));
            task.x=range.y;
            task.y=uint(int(task.y)+int(range.w));
            selectedTask=task;
        }
        GroupMemoryBarrierWithGroupSync();
        task=selectedTask;
    }
    else task=asuint(work.Frame.Load(work.First+taskIndex));
#endif
#endif
    uint shape=task.x>>1;
    bool evenOdd=(task.x&1)!=0;
    float4 bounds=work.Frame.Load(shape*7+2),clip=work.Frame.Load(shape*7+6);
    uint width=uint(bounds.z);
    bool retained=(work.Tuning&1)!=0;
    float2 shift=retained ? work.Frame.Load(shape*7).zw : float2(0,0);
    bool dense=task.w==0xffffffffu;
    if(dense)
    {
        // Dense rows carry the masks accumulated from every edge chunk on the CPU.
        for(uint x=lane;x<width;x+=128)
            hits[x].store(asuint(work.Frame.Load(task.z+x/4))[x%4]);
    }
    else
    {
        for(uint x=lane;x<width;x+=128) hits[x].store(0);
    }
    GroupMemoryBarrierWithGroupSync();
    for(uint sy=0;sy<4 && !dense;sy++)
    {
        float sampleY=float(task.y)+(float(sy)+0.5)/4;
        bool visible=sampleY>=clip.y && sampleY<clip.w;
        for(uint i=lane;i<padded;i+=128)
        {
            float x=3.402823466e+38;
            int direction=0;
            if(i<task.w && visible)
            {
                uint reference=(task.z&0x7fffffffu)+i;
                uint edgeIndex;
                if(retained)
                {
                    uint4 packed=(task.z&0x80000000u)!=0 ? asuint(work.Geometry.Load(reference/4)) : asuint(work.Frame.Load(reference/4));
                    edgeIndex=packed[reference%4];
                }
                else edgeIndex=asuint(work.Frame.Load(reference).x);
                float4 edge=work.Geometry.Load(edgeIndex)+shift.xyxy;
                if((edge.y<=sampleY && edge.w>sampleY)||(edge.w<=sampleY && edge.y>sampleY))
                {
                    x=edge.x+(sampleY-edge.y)*(edge.z-edge.x)/(edge.w-edge.y);
                    direction=edge.w>edge.y ? 1 : -1;
                }
            }
            crossings[i]=x;
            winding[i]=direction;
        }
        GroupMemoryBarrierWithGroupSync();
        // Bitonic sort. The padded length is a root uniform, bucketed on CPU;
        // every lane reaches every barrier even for empty/clipped rows.
        for(uint size=2;size<=padded;size*=2)
        {
            for(uint stride=size/2;stride>0;stride/=2)
            {
                for(uint i=lane;i<padded;i+=128)
                {
                    uint other=i^stride;
                    if(other>i && ((crossings[i]>crossings[other])==((i&size)==0)))
                    {
                        float tx=crossings[i]; crossings[i]=crossings[other]; crossings[other]=tx;
                        int tw=winding[i]; winding[i]=winding[other]; winding[other]=tw;
                    }
                }
                GroupMemoryBarrierWithGroupSync();
            }
        }
        // One lane computes tiny prefix sums; larger rows use a parallel scan.
        // Larger rows share a Blelloch exclusive prefix sum.
        if(padded<=8)
        {
            if(lane==0)
            {
                int total=0;
                for(uint i=0;i<padded;i++)
                {
                    int direction=winding[i];
                    winding[i]=total;
                    total+=direction;
                }
            }
            GroupMemoryBarrierWithGroupSync();
        }
        else
        {
            for(uint stride=1;stride<padded;stride*=2)
            {
                for(uint i=(lane+1)*stride*2-1;i<padded;i+=128*stride*2)
                    winding[i]+=winding[i-stride];
                GroupMemoryBarrierWithGroupSync();
            }
            if(lane==0) winding[padded-1]=0;
            GroupMemoryBarrierWithGroupSync();
            for(uint stride=padded/2;stride>0;stride/=2)
            {
                for(uint i=(lane+1)*stride*2-1;i<padded;i+=128*stride*2)
                {
                    int left=winding[i-stride];
                    winding[i-stride]=winding[i];
                    winding[i]+=left;
                }
                GroupMemoryBarrierWithGroupSync();
            }
        }
        // Each inside interval is filled in bulk. Boundary pixels retain
        // the same four horizontal sample locations as the other backends.
        // Give sparse rows several lanes per interval, so long spans do not
        // serialize on one lane while the rest wait at the row barrier.
        // Both the bucket and lane count are powers of two.
        uint laneShift=7u-min(7u,uint(firstbithigh(padded)));
        uint lanesPerInterval=1u<<laneShift;
        for(uint i=lane>>laneShift;i+1<padded;i+=128u>>laneShift)
        {
            int value=winding[i+1];
            bool inside=evenOdd ? ((value&1)!=0) : value!=0;
            float low=max(max(crossings[i],clip.x),bounds.x);
            float high=min(min(crossings[i+1],clip.z),bounds.x+bounds.z);
            if(inside && high>low)
            {
                uint first=uint(ceil(low*4-0.5)),end=uint(ceil(high*4-0.5));
                if(end>first)
                {
                    for(uint px=first/4+(lane&(lanesPerInterval-1));px<=(end-1)/4;px+=lanesPerInterval)
                    {
                        uint a=max(first,px*4)-px*4,b=min(end,(px+1)*4)-px*4;
                        uint bits=((1u<<(b-a))-1)<<(a+sy*4);
                        hits[px-uint(bounds.x)].or(bits);
                    }
                }
            }
        }
        GroupMemoryBarrierWithGroupSync();
    }
    if((work.Tuning&4)!=0)
    {
        for(uint x=lane*2;x<width;x+=256)
        {
            uint address=scanlinePackedAddress(work.Coverage,shape,uint2(x,task.y-uint(bounds.y)));
            if(address<ScanlineEmpty)
            {
                uint second=x+1<width ? hits[x+1].load() : 0;
                work.Coverage.Store(address,hits[x].load()|(second<<16));
            }
        }
    }
    else
    {
        uint2 atlas=uint2(work.Frame.Load(shape*7+3).xy);
        for(uint x=lane;x<width;x+=128)
            work.Coverage.Store((atlas.y+task.y-uint(bounds.y))*2048+atlas.x+x,hits[x].load());
    }
}
