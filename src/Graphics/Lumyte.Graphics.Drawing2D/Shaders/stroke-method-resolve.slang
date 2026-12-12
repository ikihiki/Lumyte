#include "lumyte.slang"
#include "stroke-method-frame.slang"
struct StrokeResolveArguments2D { GpuBufferRef<float4> Frame; GpuTextureRef Atlas; GpuSamplerRef Sampler; float2 Size; float2 AtlasSize; float4 Projection; float2 Translation; uint First; uint CacheMode; };
ConstantBuffer<StrokeResolveArguments2D> arguments;
// The region's clip, atlas offset and premultiplied color are constant across
// the quad. Resolve them once per vertex so a cached fragment needs one tap.
struct Output
{
    float4 Position:SV_Position;
    float2 Local:TEXCOORD0;
    nointerpolation float4 Atlas:TEXCOORD1;
    nointerpolation float4 Clip:TEXCOORD2;
    nointerpolation float4 Color:TEXCOORD3;
};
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
        hidden.Atlas=0;
        hidden.Clip=0;
        hidden.Color=0;
        hidden.Local=0;
        return hidden;
    }
    float2 point=bounds.xy+corners[vertex]*bounds.zw;
    Output output;
    float4 descriptor=arguments.Frame.Load(shape*7+5);
    output.Atlas=float4(frame.Atlas.xy-bounds.xy,frame.Atlas.z,0);
    output.Clip=frame.Clip;
    output.Color=frame.Color;
    float2 projected=float2(dot(point,arguments.Projection.xy),dot(point,arguments.Projection.zw))+arguments.Translation;
    if(arguments.CacheMode!=0)
    {
        // Resolve each locally clipped region once into its own logical-pixel rectangle.
        float2 lower=max(bounds.xy-1,floor(frame.Clip.xy));
        float2 upper=min(bounds.xy+bounds.zw+1,ceil(frame.Clip.zw));
        if(arguments.CacheMode==1)
        {
            float2 offset=corners[vertex]*(upper-lower);
            point=lower+offset;
            projected=descriptor.xy+offset;
            // Store the integer count 0..16 in R8, avoiding UNORM rounding of 1/16.
            output.Color=float4(16.0/255.0,0,0,1);
        }
        else
        {
            output.Atlas.xy=descriptor.xy-lower;
            output.Clip=float4(lower,upper);
        }
    }
    output.Position=float4(projected.x*2/arguments.Size.x-1,1-projected.y*2/arguments.Size.y,0,1);
    output.Local=point;
    return output;
}
#else
[shader("fragment")]
float4 main(Output input):SV_Target0
{
    bool identity=arguments.CacheMode!=1&&all(arguments.Projection==float4(1,0,0,1))&&all(arguments.Translation==0);
    float2 source=identity?input.Position.xy:input.Local;
    float4 atlas=input.Atlas,color=input.Color,clip=input.Clip;
    float2 origin=floor(source);
    if(arguments.CacheMode==2)
    {
        if(any(origin<clip.xy)||any(origin>=clip.zw)) return 0;
        int2 texel=int2(origin+atlas.xy);
        float count=round(LumyteLoadTexel(arguments.Atlas,texel,0).r*255.0);
        return color*(count/16.0);
    }
    float coverage=0;
    // The single-mip R8 atlas stores binary samples. Read the exact 4x4 sample
    // grid instead of filtering: this preserves coverage and avoids backend-
    // dependent sampler dispatch and sRGB rounding between tuned/reference paths.
    [unroll] for(uint sample=0;sample<16;sample++)
    {
        float2 sub=float2(sample%4,sample/4);
        float2 point=origin+(sub+0.5)/4;
        if(atlas.z!=0 && (any(point<clip.xy)||any(point>=clip.zw))) continue;
        int2 texel=clamp(int2((origin+atlas.xy)*4+sub),int2(0,0),int2(arguments.AtlasSize-1));
        coverage+=LumyteLoadTexel(arguments.Atlas,texel,0).r;
    }
    return color*(coverage/16);
}
#endif
