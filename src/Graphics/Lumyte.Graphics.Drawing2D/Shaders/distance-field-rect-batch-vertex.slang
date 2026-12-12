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

[shader("vertex")]
DistanceFieldRectangleVaryings main(uint vertex:SV_VertexID,uint instance:SV_InstanceID) {
    uint low=0,high=batchArguments.PlacementCount;
    while(low<high) {
        uint middle=(low+high)/2;
        uint end=batchArguments.Placements.Load(batchArguments.FirstPlacement+middle).FirstRecord;
        if(end<=instance) low=middle+1; else high=middle;
    }
    uint placementIndex=batchArguments.FirstPlacement+min(low,batchArguments.PlacementCount-1);
    DistanceFieldRectangleRange2D range=batchArguments.Placements.Load(placementIndex);
    uint index=range.Reserved0+instance-(range.FirstRecord-range.RecordCount);
    DistanceFieldRectangleRecord2D record=range.Records.Load(min(index,range.Records.Count-1));

    // Stage 2 deliberately retains the previous bounding rectangle and rounding.
    float2 corners[6]={float2(0,0),float2(1,0),float2(0,1),float2(0,1),float2(1,0),float2(1,1)};
    float2 pixel=lerp(record.DeviceBounds.xy,record.DeviceBounds.zw,corners[vertex]);
    if(range.Reserved1==1) pixel=pixel*asfloat(range.Reserved0)+range.PixelOrigin;
    if(range.Reserved1==2) {
        float2 lower=float2(3.402823e38),upper=-lower;
        for(uint corner=0;corner<4;corner++) {
            float2 point=lerp(record.DeviceBounds.xy,record.DeviceBounds.zw,float2(corner%2,corner/2));
            point=float2(dot(point,range.PlacementLinear.xz),dot(point,range.PlacementLinear.yw))+range.PlacementOffset.xy;
            lower=min(lower,point); upper=max(upper,point);
        }
        pixel=lerp(floor(lower)-1,ceil(upper)+1,corners[vertex]);
    }

    float2 local=rectangleLocalPixel(range,pixel);
    float2 dx=rectangleInversePlacement(range,float2(1,0)),dy=rectangleInversePlacement(range,float2(0,1));
    float2 g0=float2(dot(record.ImageInverseX.xy,dx),dot(record.ImageInverseX.xy,dy));
    float2 g1=float2(dot(record.ImageInverseY.xy,dx),dot(record.ImageInverseY.xy,dy));
    float2 footprint=max(float2(abs(g0.x)+abs(g0.y),abs(g1.x)+abs(g1.y)),float2(1e-10));
    uint flags=asuint(record.InverseY.w);
    float alphaMix=0;
    if(((flags>>6)&3u)==1) {
        float a=dot(g0,g0),b=dot(g0,g1),c=dot(g1,g1);
        float maximumScale=sqrt(max(0,0.5*(a+c+sqrt((a-c)*(a-c)+4*b*b))));
        alphaMix=saturate(maximumScale-1);
    }
    float screenRange=record.TextureSizeAndRange.z*0.5*(1/footprint.x+1/footprint.y);

    DistanceFieldRectangleVaryings result;
    result.Position=float4(pixel.x*2/range.TargetSize.x-1,1-pixel.y*2/range.TargetSize.y,0,1);
    result.SourcePosition=float2(dot(record.ImageInverseX.xyz,float3(local,1)),dot(record.ImageInverseY.xyz,float3(local,1)));
    result.ShapePosition=float2(dot(record.InverseX.xyz,float3(local,1)),dot(record.InverseY.xyz,float3(local,1)));
    result.ViewportPosition=float2(dot(pixel,range.ViewportLinear.xz),dot(pixel,range.ViewportLinear.yw))+range.PlacementOffset.zw;
    result.Color=record.Color;
    result.ShapeBounds=float4(record.Shape0.xy,record.Shape0.xy+record.Shape0.zw);
    result.ShapeDerivatives=float4(dot(record.InverseX.xy,dx),dot(record.InverseX.xy,dy),dot(record.InverseY.xy,dx),dot(record.InverseY.xy,dy));
    result.SourceDerivatives=float4(g0,g1);
    result.AtlasSource=record.Source;
    result.Reconstruction=float4(screenRange,alphaMix,record.TextureSizeAndRange.w,0);
    result.ViewportBounds=range.ViewportBounds;
    result.ViewportDerivatives=range.ViewportLinear.xzyw;
    result.TextureSize=record.TextureSizeAndRange.xy;
    result.Indices=uint4(placementIndex,asuint(record.InverseX.w),flags|(range.Reserved1==2 ? 65536u : 0u),index);
    return result;
}
