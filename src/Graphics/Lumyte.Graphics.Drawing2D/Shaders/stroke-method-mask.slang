#include "lumyte.slang"
#include "stroke-method-frame.slang"
struct StrokeMethodArguments2D { GpuBufferRef<float4> Geometry; GpuBufferRef<float4> Frame; float2 Size; uint First; };
ConstantBuffer<StrokeMethodArguments2D> arguments;
struct Output { float4 Position:SV_Position; nointerpolation float4 Region:TEXCOORD0; };
[shader("vertex")]
Output main(uint vertex:SV_VertexID,uint instance:SV_InstanceID)
{
    uint2 entry=asuint(arguments.Frame.Load(arguments.First+instance).xy);
    uint primitive=entry.x;
#if LUMYTE_GPU_PATCH
    float4 a=arguments.Geometry.Load(primitive*4),b=arguments.Geometry.Load(primitive*4+1),c=arguments.Geometry.Load(primitive*4+2);
    uint4 header=asuint(arguments.Geometry.Load(primitive*4+3));
#else
    uint stride=asuint(arguments.Frame.Load(entry.y*7+5).z)!=0 ? 3 : 4;
    float4 a=arguments.Geometry.Load(primitive*stride),b=arguments.Geometry.Load(primitive*stride+1),c=arguments.Geometry.Load(primitive*stride+2);
#endif
    float2 point=0;
#if LUMYTE_GPU_PATCH
    if(header.z==2) point=vertex==0 ? a.xy : vertex==1 ? b.xy : c.xy;
    else if(header.z==1)
    {
        float2 corners[6]={float2(0,-1),float2(1,-1),float2(0,1),float2(0,1),float2(1,-1),float2(1,1)};
        float2 delta=a.zw-a.xy;
        float2 normal;
        [branch] if(b.w!=0) normal=b.yz;
        else normal=normalize(float2(-delta.y,delta.x))*b.x;
        point=lerp(a.xy,a.zw,corners[vertex].x)+normal*corners[vertex].y;
    }
    else
    {
        uint triangle=vertex/3,corner=vertex%3;
        if(header.w!=0)
        {
            uint index=header.w-1+triangle+(corner==2 ? 1 : 0);
            point=corner==0 ? a.xy : a.xy+arguments.Geometry.Load(index).xy*b.x;
        }
        else
        {
            float angle=6.283185307179586*(float(triangle)+(corner==2 ? 1 : 0))/float(header.y);
            point=corner==0 ? a.xy : a.xy+float2(cos(angle),sin(angle))*b.x;
        }
    }
#else
    point=vertex==0 ? a.xy : vertex==1 ? b.xy : c.xy;
#endif
    StrokeFrameData frame=loadStrokeFrame(arguments.Frame,entry.y);
    float4 tx=frame.Tx,ty=frame.Ty,bounds=frame.Bounds,atlas=frame.Atlas;
    if(atlas.z!=0 && any(min(bounds.xy+bounds.zw,frame.Clip.zw)<=max(bounds.xy,frame.Clip.xy)))
    {
        Output hidden;
        hidden.Position=float4(2,2,0,1);
        hidden.Region=0;
        return hidden;
    }
    float2 screen=float2(dot(tx.xyz,float3(point,1)),dot(ty.xyz,float3(point,1)));
    float2 pixel=(screen-bounds.xy+atlas.xy)*4;
    Output output;
    output.Position=float4(pixel.x*2/arguments.Size.x-1,1-pixel.y*2/arguments.Size.y,0,1);
    output.Region=float4(atlas.xy*4,(atlas.xy+bounds.zw)*4);
    return output;
}
