#include "lumyte.slang"
#ifndef LUMYTE_RECORD_MASKS
#define LUMYTE_RECORD_MASKS 1
#endif
#ifndef LUMYTE_RECORD_IMAGES
#define LUMYTE_RECORD_IMAGES 1
#endif
#ifndef LUMYTE_SIMPLE_RECORDS
#define LUMYTE_SIMPLE_RECORDS 0
#endif
struct DrawRecord2D {
    uint Kind; uint Flags; uint PaintId; uint ClipId;
    float4 DeviceBounds; float4 InverseX; float4 InverseY; float4 Shape0;
    uint PayloadOffset16; uint PayloadCount; uint Mode; uint ExtraBits;
};
struct DrawDirectoryEntry2D { uint Kind; uint PayloadOffset16; uint PayloadLength16; uint Flags; };
struct MaskDescriptor2D {
    float4 Source; float4 TextureSizeAndRange;
    uint Encoding; uint Reserved0; uint Reserved1; uint Reserved2;
    GpuTextureRef Texture; GpuSamplerRef Sampler;
};
struct ImagePaintData2D {
    float4 InverseX; float4 InverseY; float4 Source; float4 TextureSizeAndRange;
    uint ChildId; uint TileX; uint TileY; uint Filter;
    uint Alpha; uint FieldMode; uint Reserved0; uint Reserved1;
    GpuTextureRef Texture; GpuSamplerRef Sampler;
};
struct DrawPageMetadata2D {
    GpuBufferRef<DrawDirectoryEntry2D> PaintDirectory;
    GpuBufferRef<DrawDirectoryEntry2D> ClipDirectory;
    GpuBufferRef<float4> NumericPayload;

#if LUMYTE_RECORD_MASKS
    GpuBufferRef<MaskDescriptor2D> MaskDescriptors;
#endif
#if LUMYTE_RECORD_IMAGES
    GpuBufferRef<ImagePaintData2D> ImagePaintData;
#endif
};
struct DrawRangeArguments2D {
    GpuBufferRef<DrawRecord2D> Records;

#if LUMYTE_SIMPLE_RECORDS
    GpuBufferRef<float4> Palette;
#else
    GpuBufferRef<DrawPageMetadata2D> PageMetadata;
#endif
    uint FirstRecord; uint RecordCount;
    float2 TargetSize; float2 PixelOrigin; uint Reserved0; uint Reserved1;
    float4 PlacementLinear; float4 PlacementOffset; float4 ViewportLinear; float4 ViewportBounds;
};
#if LUMYTE_PACKET_BATCH
struct DrawPacketBatchArguments2D {
    GpuBufferRef<DrawRangeArguments2D> Placements;
    uint FirstPlacement; uint PlacementCount; uint RecordCount; uint Reserved;
};
ConstantBuffer<DrawPacketBatchArguments2D> batchArguments;
static DrawRangeArguments2D arguments;
#else
ConstantBuffer<DrawRangeArguments2D> arguments;
#endif

struct Output { float4 Position : SV_Position; nointerpolation uint Index : TEXCOORD0;
#if LUMYTE_PACKET_BATCH
    nointerpolation uint PlacementIndex : TEXCOORD1;
#endif
};
[shader("vertex")]
Output main(uint vertex : SV_VertexID, uint instance : SV_InstanceID)
{
    float2 corners[6] = { float2(0,0), float2(1,0), float2(0,1), float2(0,1), float2(1,0), float2(1,1) };
#if LUMYTE_PACKET_BATCH
    uint low=0,high=batchArguments.PlacementCount;
    while(low<high)
    {
        uint middle=(low+high)/2;
        uint end=batchArguments.Placements.Load(batchArguments.FirstPlacement+middle).FirstRecord;
        if(end<=instance) low=middle+1; else high=middle;
    }
    uint placementIndex=batchArguments.FirstPlacement+min(low,batchArguments.PlacementCount-1);
    arguments=batchArguments.Placements.Load(placementIndex);
    uint index=instance-(arguments.FirstRecord-arguments.RecordCount);
#else
    uint index = arguments.FirstRecord + min(instance, arguments.RecordCount - 1);
#endif
    DrawRecord2D record = arguments.Records.Load(min(index, arguments.Records.Count - 1));
    float2 pixel = lerp(record.DeviceBounds.xy, record.DeviceBounds.zw, corners[vertex]);
    if(arguments.Reserved1==1) pixel=pixel*asfloat(arguments.Reserved0)+arguments.PixelOrigin;
    if(arguments.Reserved1==2)
    {
        float2 lower=float2(3.402823e38),upper=-lower;
        for(uint corner=0;corner<4;corner++)
        {
            float2 point=lerp(record.DeviceBounds.xy,record.DeviceBounds.zw,float2(corner%2,corner/2));
            point=float2(dot(point,arguments.PlacementLinear.xz),dot(point,arguments.PlacementLinear.yw))+arguments.PlacementOffset.xy;
            lower=min(lower,point); upper=max(upper,point);
        }
        // Invoke the correlated sample evaluator even when only a subpixel corner enters this pixel.
        pixel=lerp(floor(lower)-1,ceil(upper)+1,corners[vertex]);
    }
    Output output;
    output.Position = float4(pixel.x * 2 / arguments.TargetSize.x - 1, 1 - pixel.y * 2 / arguments.TargetSize.y, 0, 1);
    output.Index = index;
#if LUMYTE_PACKET_BATCH
    output.PlacementIndex = placementIndex;
#endif
    return output;
}
