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
struct DistanceFieldRectangleRange2D {
    GpuBufferRef<DistanceFieldRectangleRecord2D> Records;
    GpuBufferRef<DistanceFieldBinding2D> Bindings;
    uint FirstRecord; uint RecordCount;
    float2 TargetSize; float2 PixelOrigin; uint Reserved0; uint Reserved1;
    float4 PlacementLinear; float4 PlacementOffset; float4 ViewportLinear; float4 ViewportBounds;
};
struct DistanceFieldRectangleBatch2D {
    GpuBufferRef<DistanceFieldRectangleRange2D> Placements;
    uint FirstPlacement; uint PlacementCount; uint RecordCount; uint Reserved;
};
ConstantBuffer<DistanceFieldRectangleBatch2D> batchArguments;

struct DistanceFieldRectangleVaryings {
    float4 Position : SV_Position;
    float2 SourcePosition : TEXCOORD0;
    float2 ShapePosition : TEXCOORD1;
    float2 ViewportPosition : TEXCOORD2;
    nointerpolation float4 Color : TEXCOORD3;
    nointerpolation float4 ShapeBounds : TEXCOORD4;
    nointerpolation float4 ShapeDerivatives : TEXCOORD5;
    nointerpolation float4 SourceDerivatives : TEXCOORD6;
    nointerpolation float4 AtlasSource : TEXCOORD7;
    nointerpolation float4 Reconstruction : TEXCOORD8;
    nointerpolation float4 ViewportBounds : TEXCOORD9;
    nointerpolation float4 ViewportDerivatives : TEXCOORD10;
    nointerpolation float2 TextureSize : TEXCOORD11;
    nointerpolation uint4 Indices : TEXCOORD12;
};

float2 rectangleInversePlacement(DistanceFieldRectangleRange2D range, float2 vector) {
    if(range.Reserved1!=2) return vector/(range.Reserved1==1 ? asfloat(range.Reserved0) : 1);
    float4 m=range.PlacementLinear;
    return float2(vector.x*m.w-vector.y*m.z,vector.y*m.x-vector.x*m.y)/(m.x*m.w-m.y*m.z);
}
float2 rectangleLocalPixel(DistanceFieldRectangleRange2D range,float2 pixel) {
    if(range.Reserved1==2) return rectangleInversePlacement(range,pixel-range.PlacementOffset.xy);
    return range.Reserved1==1 ? (pixel-range.PixelOrigin)/asfloat(range.Reserved0) : pixel;
}

// Compare interpolation against original arithmetic before adopting this path.
// This compile-time option is a diagnostic, not a relaxed quality threshold.
#ifndef LUMYTE_DISTANCE_FIELD_EXACT_COORDINATES
#define LUMYTE_DISTANCE_FIELD_EXACT_COORDINATES 1
#endif

int rectangleClass(float2 center,float2 extent,float4 bounds) {
    if(any(center+extent<=bounds.xy) || any(center-extent>=bounds.zw)) return -1;
    return all(center-extent>=bounds.xy) && all(center+extent<=bounds.zw) ? 1 : 0;
}
float2 rectangleDelta(float4 derivatives,float2 delta) {
    return float2(dot(derivatives.xy,delta),dot(derivatives.zw,delta));
}
bool rectangleViewportContains(DistanceFieldRectangleRange2D range,float2 pixel) {
    if(range.Reserved1!=2) return true;
    float2 point=float2(dot(pixel,range.ViewportLinear.xz),dot(pixel,range.ViewportLinear.yw))+range.PlacementOffset.zw;
    return all(point>=range.ViewportBounds.xy) && all(point<range.ViewportBounds.zw);
}
uint rectangleViewportBits(DistanceFieldRectangleRange2D range,float2 origin) {
    if(range.Reserved1!=2) return 65535;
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
float4 rectangleTap(DistanceFieldRectangleVaryings input,DistanceFieldBinding2D binding,int2 pixel) {
    uint flags=input.Indices.z;
    int x=rectangleTile(pixel.x,int(input.AtlasSource.z),flags&3u);
    int y=rectangleTile(pixel.y,int(input.AtlasSource.w),(flags>>2)&3u);
    if(x<0 || y<0) return 0;
    float2 uv=(input.AtlasSource.xy+float2(x+0.5,y+0.5))/input.TextureSize;
    float4 value=LumyteSampleGrad(binding.Texture,binding.Sampler,uv,0,0);
    if(((flags>>5)&1u)==0) value.rgb*=value.a;
    return value;
}
float4 rectanglePattern(DistanceFieldRectangleVaryings input,DistanceFieldBinding2D binding,float2 point) {
    if(((input.Indices.z>>4)&1u)==0) return rectangleTap(input,binding,int2(floor(point)));
    float2 p=point-0.5,fraction=frac(p);
    int2 corner=int2(floor(p));
    return lerp(lerp(rectangleTap(input,binding,corner),rectangleTap(input,binding,corner+int2(1,0)),fraction.x),
                lerp(rectangleTap(input,binding,corner+int2(0,1)),rectangleTap(input,binding,corner+int2(1,1)),fraction.x),fraction.y);
}
float4 rectangleInteriorPattern(DistanceFieldRectangleVaryings input,DistanceFieldBinding2D binding,float2 point) {
    if(any(point<0.5) || any(point>input.AtlasSource.zw-0.5)) return rectanglePattern(input,binding,point);
    float4 value=LumyteSampleGrad(binding.Texture,binding.Sampler,(input.AtlasSource.xy+point)/input.TextureSize,0,0);
    if(((input.Indices.z>>5)&1u)==0) value.rgb*=value.a;
    return value;
}
float rectangleDistance(DistanceFieldRectangleVaryings input,float4 distances,float reconstruction) {
    uint sampling=(input.Indices.z>>8)&3u;
    if(sampling>=2) return sampling==2 ? distances.r : distances.g;
    float sd=max(min(distances.r,distances.g),min(max(distances.r,distances.g),distances.b));
    if(((input.Indices.z>>6)&3u)==1) sd=lerp(sd,distances.a,input.Reconstruction.y);
    if(sampling==1) sd=0.5+input.Reconstruction.z-abs(distances.a-0.5);
    return saturate((sd-0.5)*input.Reconstruction.x*reconstruction+0.5);
}

[shader("fragment")]
float4 main(DistanceFieldRectangleVaryings input):SV_Target0 {
    DistanceFieldRectangleRange2D range=batchArguments.Placements.Load(input.Indices.x);
    DistanceFieldBinding2D binding=range.Bindings.Load(min(input.Indices.y,range.Bindings.Count-1));
    float2 origin=floor(input.Position.xy);
    float2 source=input.SourcePosition,shape=input.ShapePosition,viewport=input.ViewportPosition;
#if LUMYTE_DISTANCE_FIELD_EXACT_COORDINATES
    DistanceFieldRectangleRecord2D record=range.Records.Load(input.Indices.w);
    float2 center=rectangleLocalPixel(range,origin+0.5);
    source=float2(dot(record.ImageInverseX.xyz,float3(center,1)),dot(record.ImageInverseY.xyz,float3(center,1)));
    shape=float2(dot(record.InverseX.xyz,float3(center,1)),dot(record.InverseY.xyz,float3(center,1)));
    viewport=float2(dot(origin+0.5,range.ViewportLinear.xz),dot(origin+0.5,range.ViewportLinear.yw))+range.PlacementOffset.zw;
#endif
    float2 shapeExtent=0.5*float2(abs(input.ShapeDerivatives.x)+abs(input.ShapeDerivatives.y),abs(input.ShapeDerivatives.z)+abs(input.ShapeDerivatives.w));
    bool viewportEnabled=(input.Indices.z&65536u)!=0;
    int clipClass=1;
    if(viewportEnabled) {
        float2 clipExtent=0.5*float2(abs(input.ViewportDerivatives.x)+abs(input.ViewportDerivatives.y),abs(input.ViewportDerivatives.z)+abs(input.ViewportDerivatives.w));
        clipClass=rectangleClass(viewport,clipExtent,input.ViewportBounds);
        if(clipClass<0) return 0;
    }
    uint outer=clipClass>0 ? 65535 : rectangleViewportBits(range,origin);
    if(outer==0) return 0;
    if(outer==65535 && all(shape-shapeExtent>=input.ShapeBounds.xy) && all(shape+shapeExtent<=input.ShapeBounds.zw)) {
        return input.Color*rectangleDistance(input,rectangleInteriorPattern(input,binding,source),1);
    }
    float4 result=0;
    for(uint sample=0;sample<16;sample++) {
        if(((outer>>sample)&1)==0) continue;
        float2 delta=(float2(sample%4,sample/4)+0.5)/4-0.5;
        float2 q=shape+rectangleDelta(input.ShapeDerivatives,delta);
        float2 p=source+rectangleDelta(input.SourceDerivatives,delta);
#if LUMYTE_DISTANCE_FIELD_EXACT_COORDINATES
        float2 device=origin+(float2(sample%4,sample/4)+0.5)/4;
        float2 local=rectangleLocalPixel(range,device);
        q=float2(dot(record.InverseX.xyz,float3(local,1)),dot(record.InverseY.xyz,float3(local,1)));
        p=float2(dot(record.ImageInverseX.xyz,float3(local,1)),dot(record.ImageInverseY.xyz,float3(local,1)));
#endif
        if(any(q<input.ShapeBounds.xy) || any(q>=input.ShapeBounds.zw)) continue;
        result+=input.Color*rectangleDistance(input,rectanglePattern(input,binding,p),4);
    }
    return result/16;
}
