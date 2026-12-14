#include "lumyte.slang"

struct DistanceFieldRectangleRecord2D {
    float4 DeviceBounds;
    float4 InverseX;
    float4 InverseY;
    float4 Shape0;
    float4 ImageInverseX;
    float4 ImageInverseY;
    float4 Source;
    float4 TextureSizeAndRange;
    float4 Color;
};
struct DistanceFieldBinding2D {
    GpuTextureRef Texture;
    GpuSamplerRef Sampler;
};
struct DistanceFieldRectanglePlacement2D {
    float4 PlacementLinear;
    float4 PlacementOffset;
    float4 ViewportLinear;
    float4 ViewportBounds;
};
struct DistanceFieldRectangleReference2D {
    uint Record;
    uint Placement;
};
struct DistanceFieldRectangleBatch2D {
    GpuBufferRef<DistanceFieldRectangleRecord2D> Records;
    GpuBufferRef<DistanceFieldBinding2D> Bindings;
    GpuBufferRef<DistanceFieldRectanglePlacement2D> Placements;
    GpuBufferRef<DistanceFieldRectangleReference2D> References;
    float2 TargetSize;
    uint FirstReference;
    uint Padding;
    float4 Translation;
};
ConstantBuffer<DistanceFieldRectangleBatch2D> batchArguments;

struct DistanceFieldRectangleVaryings {
    float4 Position : SV_Position;
    nointerpolation uint2 RecordPlacement : TEXCOORD0;
};

float2 rectangleInversePlacement(DistanceFieldRectanglePlacement2D placement,float2 p) {
    float4 m=placement.PlacementLinear;
    return float2(p.x*m.w-p.y*m.z,p.y*m.x-p.x*m.y)/(m.x*m.w-m.y*m.z);
}
float2 rectangleLocalPixel(DistanceFieldRectanglePlacement2D placement,float2 pixel) {
    return rectangleInversePlacement(placement,pixel-placement.PlacementOffset.xy);
}

#if LUMYTE_BATCH_VERTEX
[shader("vertex")]
DistanceFieldRectangleVaryings main(uint vertex:SV_VertexID,uint instance:SV_InstanceID) {
    uint referenceIndex=batchArguments.FirstReference+instance;
    DistanceFieldRectangleReference2D selected=batchArguments.References.Load(referenceIndex);
    DistanceFieldRectangleRecord2D record=batchArguments.Records.Load(selected.Record);
    DistanceFieldRectanglePlacement2D range=batchArguments.Placements.Load(selected.Placement);
    range.PlacementOffset.xy+=batchArguments.Translation.xy;
    float2 cornerPosition=float2(vertex%2,vertex/2);
    float2 lower=float2(3.402823e38),upper=-lower;
    for(uint corner=0;corner<4;corner++) {
        float2 point=lerp(record.DeviceBounds.xy,record.DeviceBounds.zw,float2(corner%2,corner/2));
        point=float2(dot(point,range.PlacementLinear.xz),dot(point,range.PlacementLinear.yw))+range.PlacementOffset.xy;
        lower=min(lower,point); upper=max(upper,point);
    }
    float2 pixel=lerp(floor(lower)-1,ceil(upper)+1,cornerPosition);
    DistanceFieldRectangleVaryings result;
    result.Position=float4(pixel.x*2/batchArguments.TargetSize.x-1,1-pixel.y*2/batchArguments.TargetSize.y,0,1);
    result.RecordPlacement=uint2(selected.Record,selected.Placement);
    return result;
}
#else
int rectangleClass(float2 center,float2 extent,float4 bounds) {
    if(any(center+extent<=bounds.xy) || any(center-extent>=bounds.zw)) return -1;
    return all(center-extent>=bounds.xy) && all(center+extent<=bounds.zw) ? 1 : 0;
}
bool rectangleViewportContains(DistanceFieldRectanglePlacement2D range,float2 pixel) {
    float2 point=float2(dot(pixel,range.ViewportLinear.xz),dot(pixel,range.ViewportLinear.yw))+range.PlacementOffset.zw;
    return all(point>=range.ViewportBounds.xy) && all(point<range.ViewportBounds.zw);
}
uint rectangleViewportBits(DistanceFieldRectanglePlacement2D range,float2 origin) {
    uint bits=0;
    for(uint sample=0;sample<16;sample++) if(rectangleViewportContains(range,origin+(float2(sample%4,sample/4)+0.5)/4)) bits|=1u<<sample;
    return bits;
}
int rectangleTile(int index,int extent,uint mode) {
    if(mode==0) return clamp(index,0,extent-1);
    if(mode==3) return index<0 || index>=extent ? -1 : index;
    int period=mode==1 ? extent : extent*2;
    int i=((index%period)+period)%period;
    return mode==2 && i>=extent ? period-1-i : i;
}
float4 rectangleTap(DistanceFieldRectangleRecord2D record,DistanceFieldBinding2D binding,int2 pixel) {
    uint flags=asuint(record.InverseY.w);
    int x=rectangleTile(pixel.x,int(record.Source.z),flags&3u);
    int y=rectangleTile(pixel.y,int(record.Source.w),(flags>>2)&3u);
    if(x<0 || y<0) return 0;
    float2 uv=(record.Source.xy+float2(x+0.5,y+0.5))/record.TextureSizeAndRange.xy;
    float4 value=LumyteSampleGrad(binding.Texture,binding.Sampler,uv,0,0);
    if(((flags>>5)&1u)==0) value.rgb*=value.a;
    return value;
}
float4 rectanglePattern(DistanceFieldRectangleRecord2D record,DistanceFieldBinding2D binding,float2 point) {
    if(((asuint(record.InverseY.w)>>4)&1u)==0) return rectangleTap(record,binding,int2(floor(point)));
    float2 p=point-0.5,fraction=frac(p);
    int2 corner=int2(floor(p));
    return lerp(lerp(rectangleTap(record,binding,corner),rectangleTap(record,binding,corner+int2(1,0)),fraction.x),
                lerp(rectangleTap(record,binding,corner+int2(0,1)),rectangleTap(record,binding,corner+int2(1,1)),fraction.x),fraction.y);
}
float4 rectangleInteriorPattern(DistanceFieldRectangleRecord2D record,DistanceFieldBinding2D binding,float2 point) {
    if(any(point<0.5) || any(point>record.Source.zw-0.5)) return rectanglePattern(record,binding,point);
    float4 value=LumyteSampleGrad(binding.Texture,binding.Sampler,(record.Source.xy+point)/record.TextureSizeAndRange.xy,0,0);
    if(((asuint(record.InverseY.w)>>5)&1u)==0) value.rgb*=value.a;
    return value;
}
float rectangleDistance(DistanceFieldRectangleRecord2D record,float4 distances,float2 dx,float2 dy,float reconstruction) {
    uint sampling=(asuint(record.InverseY.w)>>8)&3u;
    if(sampling>=2) return sampling==2 ? distances.r : distances.g;
    float2 g0=float2(dot(record.ImageInverseX.xy,dx),dot(record.ImageInverseX.xy,dy));
    float2 g1=float2(dot(record.ImageInverseY.xy,dx),dot(record.ImageInverseY.xy,dy));
    float2 footprint=max(float2(abs(g0.x)+abs(g0.y),abs(g1.x)+abs(g1.y)),float2(1e-10));
    float screenRange=record.TextureSizeAndRange.z*0.5*(1/footprint.x+1/footprint.y);
    float sd=max(min(distances.r,distances.g),min(max(distances.r,distances.g),distances.b));
    if(((asuint(record.InverseY.w)>>6)&3u)==1) {
        float a=dot(g0,g0),b=dot(g0,g1),c=dot(g1,g1);
        float maximumScale=sqrt(max(0,0.5*(a+c+sqrt((a-c)*(a-c)+4*b*b))));
        sd=lerp(sd,distances.a,saturate(maximumScale-1));
    }
    if(sampling==1) sd=0.5+record.TextureSizeAndRange.w-abs(distances.a-0.5);
    return saturate((sd-0.5)*screenRange*reconstruction+0.5);
}

[shader("fragment")]
float4 main(DistanceFieldRectangleVaryings input):SV_Target0 {
    DistanceFieldRectangleRecord2D record=batchArguments.Records.Load(input.RecordPlacement.x);
    DistanceFieldRectanglePlacement2D range=batchArguments.Placements.Load(input.RecordPlacement.y);
    range.PlacementOffset.xy+=batchArguments.Translation.xy;
    float2 origin=floor(input.Position.xy);
    float2 viewport=float2(dot(origin+0.5,range.ViewportLinear.xz),dot(origin+0.5,range.ViewportLinear.yw))+range.PlacementOffset.zw;
    float2 clipExtent=0.5*float2(abs(range.ViewportLinear.x)+abs(range.ViewportLinear.z),abs(range.ViewportLinear.y)+abs(range.ViewportLinear.w));
    int clipClass=rectangleClass(viewport,clipExtent,range.ViewportBounds);
    if(clipClass<0) return 0;
    uint outer=clipClass>0 ? 65535 : rectangleViewportBits(range,origin);
    if(outer==0) return 0;

    DistanceFieldBinding2D binding=batchArguments.Bindings.Load(asuint(record.InverseX.w));
    float2 center=rectangleLocalPixel(range,origin+0.5);
    float2 source=float2(dot(record.ImageInverseX.xyz,float3(center,1)),dot(record.ImageInverseY.xyz,float3(center,1)));
    if(outer==65535 && ((asuint(record.InverseY.w)>>8)&3u)>=2) {
        float4 coverage=rectangleInteriorPattern(record,binding,source);
        return record.Color*(((asuint(record.InverseY.w)>>8)&3u)==2 ? coverage.r : coverage.g);
    }

    float2 dx=rectangleInversePlacement(range,float2(1,0)),dy=rectangleInversePlacement(range,float2(0,1));
    float2 shape=float2(dot(record.InverseX.xyz,float3(center,1)),dot(record.InverseY.xyz,float3(center,1)));
    float2 extent=0.5*float2(abs(dot(record.InverseX.xy,dx))+abs(dot(record.InverseX.xy,dy)),abs(dot(record.InverseY.xy,dx))+abs(dot(record.InverseY.xy,dy)));
    float2 lower=record.Shape0.xy,upper=lower+record.Shape0.zw;
    if(outer==65535 && all(shape-extent>=lower) && all(shape+extent<=upper)) {
        return record.Color*rectangleDistance(record,rectangleInteriorPattern(record,binding,source),dx,dy,1);
    }

    float4 result=0;
    for(uint sample=0;sample<16;sample++) {
        if(((outer>>sample)&1)==0) continue;
        float2 device=origin+(float2(sample%4,sample/4)+0.5)/4;
        float2 local=rectangleLocalPixel(range,device);
        float2 q=float2(dot(record.InverseX.xyz,float3(local,1)),dot(record.InverseY.xyz,float3(local,1)));
        if(any(q<lower) || any(q>=upper)) continue;
        float2 uv=float2(dot(record.ImageInverseX.xyz,float3(local,1)),dot(record.ImageInverseY.xyz,float3(local,1)));
        result+=record.Color*rectangleDistance(record,rectanglePattern(record,binding,uv),dx,dy,4);
    }
    return result/16;
}
#endif
