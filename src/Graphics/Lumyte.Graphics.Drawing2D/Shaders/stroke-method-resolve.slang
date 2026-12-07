#include "lumyte.slang"
#include "stroke-method-frame.slang"
struct StrokeResolveArguments2D { GpuBufferRef<float4> Frame; GpuTextureRef Atlas; GpuSamplerRef Sampler; float2 Size; float AtlasSize; uint First; float4 Projection; float2 Translation; };
ConstantBuffer<StrokeResolveArguments2D> arguments;
struct Output { float4 Position:SV_Position; nointerpolation uint Shape:TEXCOORD0; float2 Local:TEXCOORD1; };
#if LUMYTE_VERTEX
[shader("vertex")]
Output main(uint vertex:SV_VertexID,uint instance:SV_InstanceID)
{
    float2 corners[6]={float2(0,0),float2(1,0),float2(0,1),float2(0,1),float2(1,0),float2(1,1)};
    uint shape=arguments.First+instance;
    StrokeFrameData frame=loadStrokeFrame(arguments.Frame,shape);
    float4 bounds=frame.Bounds;
    if(frame.Atlas.z!=0 && any(min(bounds.xy+bounds.zw,frame.Clip.zw)<=max(bounds.xy,frame.Clip.xy)))
    {
        Output hidden;
        hidden.Position=float4(2,2,0,1);
        hidden.Shape=shape;
        hidden.Local=0;
        return hidden;
    }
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
    float4 bounds=frame.Bounds,atlas=frame.Atlas,color=frame.Color,clip=frame.Clip;
    float2 origin=floor(source);
    float coverage=0;
    // A bilinear sample at the center of a 2x2 block averages four binary
    // R8 samples exactly. Clipped boundary pixels retain the 16-point path.
    bool interior=atlas.z==0 || (all(origin+0.125>=clip.xy)&&all(origin+0.875<clip.zw));
    if(asuint(arguments.Frame.Load(shape*7+5).z)!=0 && interior)
    {
        [unroll] for(uint block=0;block<4;block++)
        {
            float2 uv=((origin-bounds.xy+atlas.xy)*4+float2(block%2,block/2)*2+1)/arguments.AtlasSize;
            coverage+=LumyteSampleGrad(arguments.Atlas,arguments.Sampler,uv,0,0).r;
        }
        return color*(coverage/4);
    }
    [unroll] for(uint sample=0;sample<16;sample++)
    {
        float2 sub=float2(sample%4,sample/4);
        float2 point=origin+(sub+0.5)/4;
        if(atlas.z!=0 && (any(point<clip.xy)||any(point>=clip.zw))) continue;
        float2 uv=((origin-bounds.xy+atlas.xy)*4+sub+0.5)/arguments.AtlasSize;
        coverage+=LumyteSampleGrad(arguments.Atlas,arguments.Sampler,uv,0,0).r;
    }
    return color*(coverage/16);
}
#endif
