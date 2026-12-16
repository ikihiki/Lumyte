#include "lumyte.slang"
#ifndef LUMYTE_GLYPH_RECORDS
#define LUMYTE_GLYPH_RECORDS 0
#endif
#ifndef LUMYTE_SOLID_PATH_RECORDS
#define LUMYTE_SOLID_PATH_RECORDS 0
#endif
#ifndef LUMYTE_LEAF_RECORDS
#define LUMYTE_LEAF_RECORDS 0
#endif
#ifndef LUMYTE_STROKE_RECORDS
#define LUMYTE_STROKE_RECORDS 0
#endif
#ifndef LUMYTE_IMAGE_GRAPH_RECORDS
#define LUMYTE_IMAGE_GRAPH_RECORDS 0
#endif
#ifndef LUMYTE_IMAGE_OPACITY_RECORDS
#define LUMYTE_IMAGE_OPACITY_RECORDS 0
#endif
#ifndef LUMYTE_SMALL_PAINT_GRAPH
#define LUMYTE_SMALL_PAINT_GRAPH 0
#endif
#ifndef LUMYTE_MEDIUM_PAINT_GRAPH
#define LUMYTE_MEDIUM_PAINT_GRAPH 0
#endif
// The CPU-selected variants bound the entire reachable closure, including ID 0.
// Keep traversal scratch bounded too, not just the evaluated node/value arrays.
#if LUMYTE_SMALL_PAINT_GRAPH || LUMYTE_IMAGE_GRAPH_RECORDS
#define LUMYTE_CLOSURE_CAPACITY 8
#elif LUMYTE_MEDIUM_PAINT_GRAPH
#define LUMYTE_CLOSURE_CAPACITY 16
#else
#define LUMYTE_CLOSURE_CAPACITY 256
#endif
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
ConstantBuffer<DrawRangeArguments2D> arguments;
float placementScale() { return arguments.Reserved1==1 ? asfloat(arguments.Reserved0) : 1; }
float2 inversePlacement(float2 vector) {
    if(arguments.Reserved1!=2) return vector/placementScale();
    float4 m=arguments.PlacementLinear;
    return float2(vector.x*m.w-vector.y*m.z,vector.y*m.x-vector.x*m.y)/(m.x*m.w-m.y*m.z);
}
float2 localPixel(float2 pixel) {
    if(arguments.Reserved1==2) return inversePlacement(pixel-arguments.PlacementOffset.xy);
    return arguments.Reserved1==1 ? (pixel-arguments.PixelOrigin)/placementScale() : pixel;
}
float2 devicePixel(float2 pixel) {
    if(arguments.Reserved1==2) return float2(dot(pixel,arguments.PlacementLinear.xz),dot(pixel,arguments.PlacementLinear.yw))+arguments.PlacementOffset.xy;
    return arguments.Reserved1==1 ? pixel*placementScale()+arguments.PixelOrigin : pixel;
}
bool viewportContains(float2 pixel) {
    if(arguments.Reserved1!=2) return true;
    float2 point=float2(dot(pixel,arguments.ViewportLinear.xz),dot(pixel,arguments.ViewportLinear.yw))+arguments.PlacementOffset.zw;
    return all(point>=arguments.ViewportBounds.xy) && all(point<arguments.ViewportBounds.zw);
}
uint viewportBits(float2 origin) {
    if(arguments.Reserved1!=2) return 65535;
    uint bits=0;
    for(uint sample=0;sample<16;sample++) if(viewportContains(origin+(float2(sample%4,sample/4)+0.5)/4)) bits|=1u<<sample;
    return bits;
}


ImagePaintData2D loadImage(DrawPageMetadata2D page,uint index) {
#if LUMYTE_RECORD_IMAGES
    return page.ImagePaintData.Load(min(index,page.ImagePaintData.Count-1));
#else
    return (ImagePaintData2D)0;
#endif
}
MaskDescriptor2D loadMask(DrawPageMetadata2D page,uint index) {
#if LUMYTE_RECORD_MASKS
    return page.MaskDescriptors.Load(min(index,page.MaskDescriptors.Count-1));
#else
    return (MaskDescriptor2D)0;
#endif
}
// A register-local evaluator view, never a GPU instruction stream.
struct EvaluationNode { float4 T0; float4 T1; float4 A; float4 B; float4 C; float4 D; uint Kind; uint First; uint Count; uint Mode; GpuTextureRef Texture; GpuSamplerRef Sampler; };
float4 numericLoad(GpuBufferRef<float4> data,uint index) { return data.Load(min(index,data.Count-1)); }
float cross2(float2 a, float2 b) { return a.x * b.y - a.y * b.x; }
float lum(float3 c) { return dot(c, float3(0.3, 0.59, 0.11)); }
float sat(float3 c) { return max(c.x, max(c.y,c.z)) - min(c.x,min(c.y,c.z)); }
float3 clipColor(float3 c)
{
    float l = lum(c), n = min(c.x,min(c.y,c.z)), x = max(c.x,max(c.y,c.z));
    if(n < 0) c = l + ((c-l)*l / max(l-n, 1e-20));
    if(x > 1) c = l + ((c-l)*(1-l) / max(x-l, 1e-20));
    return c;
}
float3 setLum(float3 c, float l) { return clipColor(c + (l-lum(c))); }
float3 setSat(float3 c, float s)
{
    float low = min(c.x,min(c.y,c.z)), high = max(c.x,max(c.y,c.z));
    return high > low ? (c-low)*s/(high-low) : float3(0);
}
float blendChannel(float s, float b, uint mode)
{
    if(mode == 13) return s+b-s*b;
    if(mode == 14) return b <= 0.5 ? 2*s*b : 1-2*(1-s)*(1-b);
    if(mode == 15) return min(s,b);
    if(mode == 16) return max(s,b);
    if(mode == 17) return b <= 0 ? 0 : s >= 1 ? 1 : min(1,b/(1-s));
    if(mode == 18) return b >= 1 ? 1 : s <= 0 ? 0 : 1-min(1,(1-b)/s);
    if(mode == 19) return s <= 0.5 ? 2*s*b : 1-2*(1-s)*(1-b);
    if(mode == 20)
    {
        float d = b <= 0.25 ? ((16*b-12)*b+4)*b : sqrt(max(b,0));
        return s <= 0.5 ? b-(1-2*s)*b*(1-b) : b+(2*s-1)*(d-b);
    }
    if(mode == 21) return abs(b-s);
    if(mode == 22) return b+s-2*b*s;
    return b*s;
}
float4 composite(float4 s, float4 b, uint mode)
{
    if(mode == 0) return 0;
    if(mode == 1) return s;
    if(mode == 2) return b;
    if(mode == 3) return s+b*(1-s.a);
    if(mode == 4) return b+s*(1-b.a);
    if(mode == 5) return s*b.a;
    if(mode == 6) return b*s.a;
    if(mode == 7) return s*(1-b.a);
    if(mode == 8) return b*(1-s.a);
    if(mode == 9) return s*b.a+b*(1-s.a);
    if(mode == 10) return b*s.a+s*(1-b.a);
    if(mode == 11) return s*(1-b.a)+b*(1-s.a);
    if(mode == 12) return saturate(s+b);
    float3 cs = s.a > 0 ? s.rgb/s.a : float3(0);
    float3 cb = b.a > 0 ? b.rgb/b.a : float3(0);
    float3 mixed;
    if(mode == 24) mixed = setLum(setSat(cs,sat(cb)),lum(cb));
    else if(mode == 25) mixed = setLum(setSat(cb,sat(cs)),lum(cb));
    else if(mode == 26) mixed = setLum(cs,lum(cb));
    else if(mode == 27) mixed = setLum(cb,lum(cs));
    else mixed = float3(blendChannel(cs.r,cb.r,mode),blendChannel(cs.g,cb.g,mode),blendChannel(cs.b,cb.b,mode));
    return float4(s.rgb*(1-b.a)+b.rgb*(1-s.a)+s.a*b.a*mixed,s.a+b.a-s.a*b.a);
}
float4 colorLineRaw(EvaluationNode n, float t, GpuBufferRef<float4> data)
{
    if(n.Count == 0) return 0;
    if(n.Count == 1) return numericLoad(data,n.First+1);
    float start = numericLoad(data,n.First).x;
    float end = numericLoad(data,n.First+(n.Count-1)*2).x;
    float range = end-start;
    // A zero-width repeated color line has no well-defined period. The pad case
    // remains a hard transition from the first stop below to the last at/above it.
    if(range==0 && n.Mode!=0) return 0;
    if(range > 0 && n.Mode != 0)
    {
        float u = (t-start)/range;
        if(n.Mode == 1) u = u-floor(u);
        else { u = u-2*floor(u/2); u = u <= 1 ? u : 2-u; }
        t = start+u*range;
    }
    if(t < start) return numericLoad(data,n.First+1);
    uint left = 0;
    for(uint i=1; i<n.Count; i++)
    {
        float offset = numericLoad(data,n.First+i*2).x;
        if(t < offset)
        {
            float before = numericLoad(data,n.First+left*2).x;
            return lerp(numericLoad(data,n.First+left*2+1), numericLoad(data,n.First+i*2+1), (t-before)/(offset-before));
        }
        left=i;
    }
    return numericLoad(data,n.First+(n.Count-1)*2+1);
}
// SVG gradients interpolate premultiplied encoded sRGB, not linear-light stops.
float4 colorLine(EvaluationNode n, float t, GpuBufferRef<float4> data)
{
    float4 value=colorLineRaw(n,t,data);
    if(n.C.x==0) return value;
    if(value.a<=0) return float4(0);
    float3 encoded=saturate(value.rgb);
    float3 linear;
    linear.x=encoded.x<=0.04045 ? encoded.x/12.92 : pow((encoded.x+0.055)/1.055,2.4);
    linear.y=encoded.y<=0.04045 ? encoded.y/12.92 : pow((encoded.y+0.055)/1.055,2.4);
    linear.z=encoded.z<=0.04045 ? encoded.z/12.92 : pow((encoded.z+0.055)/1.055,2.4);
    return float4(linear*value.a,value.a);
}
int tiled(int index, int extent, uint mode)
{
    if(mode==0) return clamp(index,0,extent-1);
    if(mode==3) return index<0 || index>=extent ? -1 : index;
    int period = mode==1 ? extent : extent*2;
    int i = ((index%period)+period)%period;
    return mode==2 && i>=extent ? period-1-i : i;
}
float4 imageTap(EvaluationNode n, int2 pixel)
{
    int x=tiled(pixel.x,int(n.A.z),uint(n.B.z));
    int y=tiled(pixel.y,int(n.A.w),uint(n.B.w));
    if(x<0 || y<0) return 0;
    float2 uv=(n.A.xy+float2(x+0.5,y+0.5))/n.B.xy;
    float4 color=LumyteSampleGrad(n.Texture,n.Sampler,uv,0,0);
    if(n.C.y==0) color.rgb*=color.a;
    return color;
}
float4 imagePattern(EvaluationNode n,float2 p)
{
    if(n.C.x==0) return imageTap(n,int2(floor(p)));
    float2 point=p-0.5, fraction=frac(point);
    int2 corner=int2(floor(point));
    return lerp(lerp(imageTap(n,corner),imageTap(n,corner+int2(1,0)),fraction.x),
                lerp(imageTap(n,corner+int2(0,1)),imageTap(n,corner+int2(1,1)),fraction.x),fraction.y);
}
float distanceFieldValue(EvaluationNode n,float4 distances,float reconstruction)
{
    uint sampling=uint(n.D.w)&3u;
    if(sampling>=2) return sampling==2 ? distances.r : distances.g;
    float sd=n.D.y==2 ? distances.a : max(min(distances.r,distances.g),min(max(distances.r,distances.g),distances.b));
    // This is the affine equivalent of fwidth(sourceTexel), independent of divergent
    // paint evaluation. Distances are numerical data, never decoded as sRGB or alpha-premultiplied.
    float2 g0=float2(dot(n.T0.xy,inversePlacement(float2(1,0))),dot(n.T0.xy,inversePlacement(float2(0,1))));
    float2 g1=float2(dot(n.T1.xy,inversePlacement(float2(1,0))),dot(n.T1.xy,inversePlacement(float2(0,1))));
    float2 footprint=max(float2(abs(g0.x)+abs(g0.y),abs(g1.x)+abs(g1.y)),float2(1e-10));
    if(n.D.y==1)
    {
        // Singular values distinguish real minification from rotation: a 1:1 rotated
        // glyph must retain RGB sharp corners even though its fwidth exceeds one texel.
        float a=dot(g0,g0),b=dot(g0,g1),c=dot(g1,g1);
        float maximumScale=sqrt(max(0,0.5*(a+c+sqrt((a-c)*(a-c)+4*b*b))));
        sd=lerp(sd,distances.a,saturate(maximumScale-1));
    }
    float screenRange=n.D.x*0.5*(1/footprint.x+1/footprint.y);
    if(sampling==1) sd=0.5-abs(distances.a-0.5);
    // evaluate is integrated over 4x4 correlated shape/clip samples. A quarter-pixel
    // ramp here avoids applying a full-pixel reconstruction filter sixteen times.
    float feather=n.C.z;
    float slope=screenRange*reconstruction;
    if(feather>0) slope=min(slope,n.D.x/(2*feather));
    return saturate((sd-n.D.z)*slope+0.5);
}
float distanceFieldCoverage(EvaluationNode n,float2 p)
{
    return distanceFieldValue(n,imagePattern(n,p),4);
}
float4 glyphPattern(EvaluationNode n,float2 p)
{
    // Renderer-owned glyphs bind a linear sampler. Stay within their atlas rectangle:
    // decal borders still use the established per-tap extension instead of neighboring glyphs.
    if(any(p<0.5) || any(p>n.A.zw-0.5)) return imagePattern(n,p);
    float4 value=LumyteSampleGrad(n.Texture,n.Sampler,(n.A.xy+p)/n.B.xy,0,0);
    if(n.C.y==0) value.rgb*=value.a;
    return value;
}
// Resolve a bounded geometry-only spatial index. Edge strips retain every
// crossing edge (including offscreen edges), preserving winding and holes.
uint2 geometryRange(inout EvaluationNode n,float2 p,GpuBufferRef<float4> data)
{
    if((n.Mode & 0x40000000u)!=0)
    {
        uint first=n.First;
        uint4 header=asuint(numericLoad(data,first));
        n.First=header.x; n.Mode &= 0x3fffffffu;
        return uint2(first+1,header.y);
    }
    if((n.Mode & 0x80000000u)==0) return uint2(0,n.Count);
    float4 bounds=numericLoad(data,n.First);
    uint4 header=asuint(numericLoad(data,n.First+1));
    uint2 cell=uint2(clamp(floor((p-bounds.xy)/bounds.zw*float2(header.xy)),float2(0),float2(header.xy-1)));
    uint4 entry=asuint(numericLoad(data,n.First+2+cell.y*header.x+cell.x));
    uint first=n.First;
    n.First=first+header.z;
    n.Mode &= 0x7fffffffu;
    return uint2(first+entry.x,entry.y);
}
float pathCoverage(EvaluationNode n,float2 p,GpuBufferRef<float4> data)
{
    bool indexed=(n.Mode & 0xc0000000u)!=0;
    uint2 range=geometryRange(n,p,data);
    int winding=0;
    for(uint i=0;i<range.y;i++)
    {
        uint primitive=indexed ? asuint(numericLoad(data,range.x+i/4))[i%4] : i;
        float4 edge=numericLoad(data,n.First+primitive);
        float side=cross2(edge.zw-edge.xy,p-edge.xy);
        if(edge.y<=p.y && edge.w>p.y && side>0) winding++;
        if(edge.w<=p.y && edge.y>p.y && side<0) winding--;
    }
    return (n.Mode&1)==0 ? (winding!=0 ? 1 : 0) : ((abs(winding)%2)!=0 ? 1 : 0);
}
float meshCoverage(EvaluationNode n,float2 p,GpuBufferRef<float4> data)
{
    bool indexed=(n.Mode & 0xc0000000u)!=0;
    uint2 range=geometryRange(n,p,data);
    float result=0;
    for(uint i=0;i<range.y;i++)
    {
        uint primitive=indexed ? asuint(numericLoad(data,range.x+i/4))[i%4] : i;
        float4 a=numericLoad(data,n.First+primitive*3),b=numericLoad(data,n.First+primitive*3+1),c=numericLoad(data,n.First+primitive*3+2);
        if((n.Mode & 0x20000000u)!=0 && c.w!=2)
        {
            float2 segment=a.zw-a.xy;
            float squared=dot(segment,segment);
            float projected=squared>0 ? dot(p-a.xy,segment)/squared : 0;
            if(c.w==1 && (projected<0 || projected>1 || squared==0)) continue;
            float t=saturate(projected);
            float2 delta=p-(a.xy+t*segment);
            if(dot(delta,delta)<=b.x*b.x) return 1;
            continue;
        }
        float area=cross2(b.xy-a.xy,c.xy-a.xy);
        if(abs(area)<1e-20) continue;
        float u=cross2(b.xy-p,c.xy-p)/area;
        float v=cross2(c.xy-p,a.xy-p)/area;
        float w=1-u-v;
        if(u>=0 && v>=0 && w>=0) result=max(result,saturate(u*a.z+v*b.z+w*c.z));
    }
    return result;
}

float2 polylineImageCoordinates(EvaluationNode n,float2 p, GpuBufferRef<float4> data)
{
    float best=3.4e38;
    float2 coordinate=0;
    for(uint edge=0;edge<min(uint(n.D.y),1024u);edge++)
    {
        float4 points=numericLoad(data,uint(n.D.x)+edge*2);
        float4 metric=numericLoad(data,uint(n.D.x)+edge*2+1);
        float2 delta=points.zw-points.xy, relative=p-points.xy;
        float along=saturate(dot(relative/metric.y,delta/metric.y));
        float2 residual=relative-delta*along;
        float distance=dot(residual,residual);
        if(distance<best)
        {
            best=distance;
            coordinate=float2(metric.x+along*metric.y,cross2(delta/metric.y,relative));
        }
    }
    float4 row0=numericLoad(data,n.First),row1=numericLoad(data,n.First+1);
    return float2(dot(row0.xyz,float3(coordinate,1)),dot(row1.xyz,float3(coordinate,1)));
}
float polylineProgress(EvaluationNode n,float2 p,GpuBufferRef<float4> data)
{
    float best=3.4e38, progress=0;
    for(uint edge=0;edge<min(uint(n.D.y),1024u);edge++)
    {
        float4 points=numericLoad(data,uint(n.D.x)+edge*2);
        float4 metric=numericLoad(data,uint(n.D.x)+edge*2+1);
        float2 delta=points.zw-points.xy, relative=p-points.xy;
        float along=saturate(dot(relative/metric.y,delta/metric.y));
        float2 residual=relative-delta*along;
        float distance=dot(residual,residual);
        if(distance<best) { best=distance; progress=n.D.w>0 ? metric.z+along*metric.w : (metric.x+along*metric.y)/n.D.z; }
    }
    return saturate(progress);
}

// A cell includes its neighbours. When the 4x4 sample footprint fits within
// one cell radius, its centre's candidate list is conservative for all samples.
// Load each primitive once, preserving original sample arithmetic and ordering.
bool geometrySamples(DrawRecord2D r,DrawPageMetadata2D page,float2 origin,uint outer,out float coverage[16])
{
    [unroll] for(uint sample=0;sample<16;sample++) coverage[sample]=0;
    if((r.Kind==4 && (r.Mode&2u)!=0) || arguments.Reserved1!=0 || (r.Mode & 0x20000000u)!=0 || (r.Mode & 0xc0000000u)==0 || (r.Kind!=4 && r.Kind!=5)) return false;
    if((r.Mode & 0x40000000u)==0)
    {
        float4 bounds=numericLoad(page.NumericPayload,r.PayloadOffset16);
        uint4 header=asuint(numericLoad(page.NumericPayload,r.PayloadOffset16+1));
        float2 footprint=float2(abs(r.InverseX.x)+abs(r.InverseX.y),abs(r.InverseY.x)+abs(r.InverseY.y))*0.375;
        if(any(footprint/bounds.zw*float2(header.xy)>0.9)) return false;
    }
    float2 points[16]; int winding[16];
    [unroll] for(uint sample=0;sample<16;sample++)
    {
        float2 pixel=origin+(float2(sample%4,sample/4)+0.5)/4;
        points[sample]=float2(dot(r.InverseX.xyz,float3(pixel,1)),dot(r.InverseY.xyz,float3(pixel,1)));
        winding[sample]=0;
    }
    float2 centre=origin+0.5;
    float2 p=float2(dot(r.InverseX.xyz,float3(centre,1)),dot(r.InverseY.xyz,float3(centre,1)));
    EvaluationNode n=(EvaluationNode)0; n.First=r.PayloadOffset16; n.Count=r.PayloadCount; n.Mode=r.Mode;
    uint2 range=geometryRange(n,p,page.NumericPayload);
    for(uint i=0;i<range.y;i++)
    {
        uint primitive=asuint(numericLoad(page.NumericPayload,range.x+i/4))[i%4];
        if(r.Kind==4)
        {
            float4 edge=numericLoad(page.NumericPayload,n.First+primitive);
            [unroll] for(uint sample=0;sample<16;sample++)
            {
                if(((outer>>sample)&1)==0) continue;
                float2 point=points[sample]; float side=cross2(edge.zw-edge.xy,point-edge.xy);
                if(edge.y<=point.y && edge.w>point.y && side>0) winding[sample]++;
                if(edge.w<=point.y && edge.y>point.y && side<0) winding[sample]--;
            }
        }
        else
        {
            float4 a=numericLoad(page.NumericPayload,n.First+primitive*3),b=numericLoad(page.NumericPayload,n.First+primitive*3+1),c=numericLoad(page.NumericPayload,n.First+primitive*3+2);
            float area=cross2(b.xy-a.xy,c.xy-a.xy);
            if(abs(area)<1e-20) continue;
            [unroll] for(uint sample=0;sample<16;sample++)
            {
                if(((outer>>sample)&1)==0) continue;
                float2 point=points[sample];
                float u=cross2(b.xy-point,c.xy-point)/area;
                float v=cross2(c.xy-point,a.xy-point)/area;
                float w=1-u-v;
                if(u>=0 && v>=0 && w>=0) coverage[sample]=max(coverage[sample],saturate(u*a.z+v*b.z+w*c.z));
            }
        }
    }
    if(r.Kind==4)
    {
        [unroll] for(uint sample=0;sample<16;sample++) coverage[sample]=(n.Mode&1u)==0 ? (winding[sample]!=0 ? 1 : 0) : ((abs(winding[sample])%2)!=0 ? 1 : 0);
    }
    return true;
}

float4 gradient(EvaluationNode n,float2 p,GpuBufferRef<float4> data)
{
    float4 value=0;
        if(n.Kind==19) value=colorLine(n,polylineProgress(n,p,data),data);
        else if(n.Kind==6)
        {
            float2 perpendicular=float2(n.B.y-n.A.y,n.A.x-n.B.x);
            float denominator=dot(n.A.zw-n.A.xy,perpendicular);
            value=denominator!=0 ? colorLine(n,dot(p-n.A.xy,perpendicular)/denominator,data) : float4(0);
        }
        else if(n.Kind==7)
        {
            // Identical circles have no valid interpolation parameter. Guard
            // before backend contraction/fast-math can perturb the zero quadratic.
            if(all(n.B.xyz==n.A.xyz)) return float4(0);
            float2 delta=n.B.xy-n.A.xy, point=p-n.A.xy;
            // Rescale the equation before squaring so tiny gradients retain their
            // geometry and large finite design coordinates do not overflow.
            float scale=max(max(max(abs(delta.x),abs(delta.y)),max(abs(point.x),abs(point.y))),max(abs(n.A.z),abs(n.B.z)));
            scale=max(scale,1e-30);
            delta/=scale; point/=scale;
            float r0=n.A.z/scale, dr=(n.B.z/scale)-r0;
            float a=dot(delta,delta)-dr*dr,b=-2*(dot(point,delta)+r0*dr),c=dot(point,point)-r0*r0;
            float t=0;
            bool found=false;
            if(a==0)
            {
                if(b!=0) { float root=-c/b; if(r0+root*dr>0) { t=root; found=true; } }
            }
            else
            {
                float discriminant=b*b-4*a*c;
                if(discriminant>=0)
                {
                    // Use the stable quadratic form, then keep the largest root
                    // whose interpolated radius is strictly positive (COLR rule).
                    float q=-0.5*(b+(b>=0 ? sqrt(discriminant) : -sqrt(discriminant)));
                    float root0=q/a,root1=q!=0 ? c/q : root0;
                    if(r0+root0*dr>0) { t=root0; found=true; }
                    if(r0+root1*dr>0 && (!found || root1>t)) { t=root1; found=true; }
                }
            }
            value=found ? colorLine(n,t,data) : float4(0);
        }
        else if(n.Kind==8)
        {
            float angle=atan2(p.y-n.A.y,p.x-n.A.x);
            if(angle<0) angle+=6.28318530718;
            if(n.A.w!=n.A.z) value=colorLine(n,(angle-n.A.z)/(n.A.w-n.A.z),data);
            else if(n.Mode==0 && n.Count>0)
            {
                // All stop angles coincide for a pad sweep with zero angular span.
                // Rays below that angle use the first color and the rest the last.
                value=numericLoad(data,n.First+(angle<n.A.z ? 1 : (n.Count-1)*2+1));
            }
        }

    return value;
}
uint clipBits(DrawPageMetadata2D page,uint id,float2 origin)
{
    if(id==0) return viewportBits(origin);
    DrawDirectoryEntry2D entry=page.ClipDirectory.Load(min(id,page.ClipDirectory.Count-1));
    if(entry.Kind==5)
    {
        uint groups=uint(numericLoad(page.NumericPayload,entry.PayloadOffset16).x),bits=0;
        for(uint sample=0;sample<16;sample++)
        {
            float2 devicePoint=origin+(float2(sample%4,sample/4)+0.5)/4;
            uint cursor=entry.PayloadOffset16+1;
            bool complete=true,current=false;
            for(uint group=0;group<groups;group++)
            {
                float4 header=numericLoad(page.NumericPayload,cursor++);
                float2 point=header.w!=0 ? devicePoint : localPixel(devicePoint);
                int winding=0;
                for(uint edge=0;edge<uint(header.x);edge++)
                {
                    float4 segment=numericLoad(page.NumericPayload,cursor++);
                    float side=cross2(segment.zw-segment.xy,point-segment.xy);
                    if(segment.y<=point.y && segment.w>point.y && side>0) winding++;
                    if(segment.w<=point.y && segment.y>point.y && side<0) winding--;
                }
                bool inside=header.y==0 ? winding!=0 : (abs(winding)%2)!=0;
                if(header.z!=0) current=current||inside;
                else { if(group!=0) complete=complete&&current; current=inside; }
            }
            if(complete&&current) bits|=1u<<sample;
        }
        return bits&viewportBits(origin);
    }
    uint4 bounds=asuint(page.NumericPayload.Load(min(entry.PayloadOffset16,page.NumericPayload.Count-1)));
    if(entry.Kind==2 || entry.Kind==3)
    {
        uint bits=0;
        for(uint y=0;y<4;y++) for(uint x=0;x<4;x++)
        {
            if(arguments.Reserved1==0)
            {
                uint2 sample=uint2(origin*4)+uint2(x,y);
                if(all(sample>=bounds.xy) && all(sample<bounds.zw)) bits|=1u<<(y*4+x);
            }
            else
            {
                float2 sample=localPixel(origin+(float2(x,y)+0.5)/4)*4;
                if(all(sample>=float2(bounds.xy)) && all(sample<float2(bounds.zw))) bits|=1u<<(y*4+x);
            }
        }
        return bits & viewportBits(origin);
    }
    if(entry.Kind!=4) return 0;
    int2 point=int2(origin)-int2(bounds.xy);
    if(any(point<0) || any(point>=int2(bounds.zw))) return 0;
    uint4 mask=asuint(page.NumericPayload.Load(min(entry.PayloadOffset16+1,page.NumericPayload.Count-1)));
    uint q=uint(point.y)*bounds.z+uint(point.x);
    float4 packed=page.NumericPayload.Load(min(mask.x+q/4,page.NumericPayload.Count-1));
    return uint(packed[q%4]) & viewportBits(origin);
}
EvaluationNode imageNode(ImagePaintData2D image)
{
    EvaluationNode n=(EvaluationNode)0;
    n.T0=image.InverseX; n.T1=image.InverseY; n.A=image.Source;
    n.B=float4(image.TextureSizeAndRange.xy,float(image.TileX),float(image.TileY));
    n.C=float4(float(image.Filter),float(image.Alpha),asfloat(image.Reserved1),0);
    n.D=float4(image.TextureSizeAndRange.z,float(image.FieldMode),image.TextureSizeAndRange.w,float(image.Reserved0));
    n.Texture=image.Texture; n.Sampler=image.Sampler;
    return n;
}
int glyphRectClass(float2 center,float2 extent,float4 bounds)
{
    if(any(center+extent<=bounds.xy) || any(center-extent>=bounds.zw)) return -1;
    return all(center-extent>=bounds.xy) && all(center+extent<=bounds.zw) ? 1 : 0;
}
uint glyphClipBits(DrawPageMetadata2D page,uint id,float2 origin)
{
    float2 center=origin+0.5;
    bool complete=true;
    if(arguments.Reserved1==2)
    {
        float2 point=float2(dot(center,arguments.ViewportLinear.xz),dot(center,arguments.ViewportLinear.yw))+arguments.PlacementOffset.zw;
        float2 extent=0.5*float2(abs(arguments.ViewportLinear.x)+abs(arguments.ViewportLinear.z),abs(arguments.ViewportLinear.y)+abs(arguments.ViewportLinear.w));
        int classification=glyphRectClass(point,extent,arguments.ViewportBounds);
        if(classification<0) return 0;
        complete=classification>0;
    }
    if(id==0) return complete ? 65535 : viewportBits(origin);
    DrawDirectoryEntry2D entry=page.ClipDirectory.Load(min(id,page.ClipDirectory.Count-1));
    float2 point=localPixel(center);
    float2 extent=0.5*(abs(inversePlacement(float2(1,0)))+abs(inversePlacement(float2(0,1))));
    if(entry.Kind==2 || entry.Kind==3)
    {
        float4 bounds=float4(asuint(numericLoad(page.NumericPayload,entry.PayloadOffset16)))/4;
        int classification=glyphRectClass(point,extent,bounds);
        if(classification<0) return 0;
        if(complete && classification>0) return 65535;
    }
    else if(entry.Kind==5 && (entry.Flags&1u)!=0)
    {
        uint groups=uint(numericLoad(page.NumericPayload,entry.PayloadOffset16).x);
        uint cursor=entry.PayloadOffset16+1;
        for(uint group=0;group<groups;group++)
        {
            float4 header=numericLoad(page.NumericPayload,cursor);
            float4 first=numericLoad(page.NumericPayload,cursor+1),opposite=numericLoad(page.NumericPayload,cursor+3);
            float4 bounds=float4(min(min(first.xy,first.zw),min(opposite.xy,opposite.zw)),max(max(first.xy,first.zw),max(opposite.xy,opposite.zw)));
            int classification=glyphRectClass(header.w!=0 ? center : point,header.w!=0 ? float2(0.5) : extent,bounds);
            if(classification<0) return 0;
            complete=complete && classification>0;
            cursor+=5;
        }
        if(complete) return 65535;
    }
    return clipBits(page,id,origin);
}
float shapeCoverage(DrawRecord2D r,DrawPageMetadata2D page,MaskDescriptor2D mask,float2 pixel)
{
    float2 p=float2(dot(r.InverseX.xyz,float3(pixel,1)),dot(r.InverseY.xyz,float3(pixel,1)));
    if(r.Kind==9) return 1;
    if(r.Kind==1) return all(p>=r.Shape0.xy) && all(p<r.Shape0.xy+r.Shape0.zw) ? 1 : 0;
    if(r.Kind==2)
    {
        float radius=asfloat(r.ExtraBits);
        float2 halfSize=r.Shape0.zw/2,q=abs(p-r.Shape0.xy-halfSize)-halfSize+radius;
        return length(max(q,0))+min(max(q.x,q.y),0)<=radius && all(r.Shape0.zw>0) ? 1 : 0;
    }
    if(r.Kind==3) return distance(p,r.Shape0.xy)<r.Shape0.z ? 1 : 0;
#if LUMYTE_IMAGE_GRAPH_RECORDS
    return 0; // CPU eligibility excludes general geometry from this pipeline.
#else
    EvaluationNode n=(EvaluationNode)0;
    n.First=r.PayloadOffset16; n.Count=r.PayloadCount; n.Mode=r.Mode;
    if(r.Kind==4)
    {
        if((r.Mode&2)!=0)
        {
            float2 center=floor(pixel)+0.5;
            p=float2(dot(r.InverseX.xyz,float3(center,1)),dot(r.InverseY.xyz,float3(center,1)));
        }
        return pathCoverage(n,p,page.NumericPayload);
    }
    if(r.Kind==5 || r.Kind==6)
    {
        if(r.Kind==6)
        {
            float2 center=localPixel(floor(devicePixel(pixel))+0.5);
            p=float2(dot(r.InverseX.xyz,float3(center,1)),dot(r.InverseY.xyz,float3(center,1)));
        }
        return meshCoverage(n,p,page.NumericPayload);
    }
    if(r.Kind==10)
    {
        float coverage=0;
        for(uint slice=0;slice<min(r.PayloadCount,16u);slice++)
        {
            float4 header=page.NumericPayload.Load(r.PayloadOffset16+slice);
            n.First=uint(header.x); n.Count=uint(header.y);
            coverage+=header.z*meshCoverage(n,p,page.NumericPayload);
        }
        return saturate(coverage);
    }
    if(any(p<r.Shape0.xy) || any(p>=r.Shape0.xy+r.Shape0.zw)) return 0;
    float2 texel=mask.Source.xy+(p-r.Shape0.xy)*mask.Source.zw/r.Shape0.zw;
    float2 dx=float2(dot(r.InverseX.xy,inversePlacement(float2(1,0))),dot(r.InverseY.xy,inversePlacement(float2(1,0))))*mask.Source.zw/r.Shape0.zw;
    float2 dy=float2(dot(r.InverseX.xy,inversePlacement(float2(0,1))),dot(r.InverseY.xy,inversePlacement(float2(0,1))))*mask.Source.zw/r.Shape0.zw;
    float4 sample=LumyteSampleGrad(mask.Texture,mask.Sampler,texel/mask.TextureSizeAndRange.xy,dx/mask.TextureSizeAndRange.xy,dy/mask.TextureSizeAndRange.xy);
    if(r.Kind==7) return sample.r;
    float distance=mask.Encoding==0 ? sample.r : max(min(sample.r,sample.g),min(max(sample.r,sample.g),sample.b));
    return saturate(0.5+(distance-0.5)*mask.TextureSizeAndRange.z/max(max(length(dx),length(dy)),1e-8));
#endif
}
uint findId(uint ids[LUMYTE_CLOSURE_CAPACITY],uint count,uint id)
{
    for(uint i=0;i<count;i++) if(ids[i]==id) return i;
    return 0;
}
// Discover only the root's closure, once per fragment, not every page node.
uint reachable(DrawPageMetadata2D page,uint root,out uint ids[LUMYTE_CLOSURE_CAPACITY])
{
    uint pending[LUMYTE_CLOSURE_CAPACITY]; uint pendingCount=1,count=1; pending[0]=root; ids[0]=0;
    while(pendingCount>0)
    {
        uint id=pending[min(--pendingCount,LUMYTE_CLOSURE_CAPACITY-1)];
        if(id==0 || findId(ids,count,id)!=0) continue;
        ids[count++]=id;
        DrawDirectoryEntry2D entry=page.PaintDirectory.Load(min(id,page.PaintDirectory.Count-1));
        uint2 children=0;
        if(entry.Kind==6 || entry.Kind==7 || entry.Kind==8)
        {
            uint4 data=asuint(page.NumericPayload.Load(min(entry.PayloadOffset16,page.NumericPayload.Count-1)));
            children.x=data.x; if(entry.Kind==7) children.y=data.y;
        }
        else if(entry.Kind==9) children.x=loadImage(page,entry.PayloadOffset16/8).ChildId;
        if(children.x!=0) pending[pendingCount++]=children.x;
        if(children.y!=0) pending[pendingCount++]=children.y;
    }
    // Child IDs are smaller. The bounded insertion sort only touches reachable IDs.
    for(uint i=1;i<count;i++) { uint id=ids[i],j=i; while(j>0 && ids[j>0 ? j-1 : 0]>id) { ids[j]=ids[j-1]; j--; } ids[j]=id; }
    return count;
}
EvaluationNode paintLeaf(DrawPageMetadata2D page,DrawDirectoryEntry2D entry)
{
    EvaluationNode n=(EvaluationNode)0;
    uint first=entry.PayloadOffset16;
#if LUMYTE_IMAGE_GRAPH_RECORDS
    if(entry.Kind==1) n.A=page.NumericPayload.Load(min(first,page.NumericPayload.Count-1));
    else if(entry.Kind==5) { n=imageNode(loadImage(page,first/8)); n.Kind=9; }
#else
    if(entry.Kind==1) n.A=page.NumericPayload.Load(min(first,page.NumericPayload.Count-1));
    else if(entry.Kind>=2 && entry.Kind<=4)
    {
        n.T0=page.NumericPayload.Load(min(first,page.NumericPayload.Count-1));
        n.T1=page.NumericPayload.Load(min(first+1,page.NumericPayload.Count-1));
        n.A=page.NumericPayload.Load(min(first+2,page.NumericPayload.Count-1));
        if(entry.Kind!=4) n.B=page.NumericPayload.Load(min(first+3,page.NumericPayload.Count-1));
        uint4 stops=asuint(page.NumericPayload.Load(min(first+(entry.Kind==4 ? 3 : 4),page.NumericPayload.Count-1)));
        n.Kind=entry.Kind+4; n.First=stops.x; n.Count=stops.y; n.Mode=stops.z; n.C.x=float(stops.w);
    }
    else if(entry.Kind==10)
    {
        n.T0=page.NumericPayload.Load(min(first,page.NumericPayload.Count-1));
        n.T1=page.NumericPayload.Load(min(first+1,page.NumericPayload.Count-1));
        n.D=page.NumericPayload.Load(min(first+2,page.NumericPayload.Count-1));
        uint4 stops=asuint(page.NumericPayload.Load(min(first+3,page.NumericPayload.Count-1)));
        n.Kind=19; n.First=stops.x; n.Count=stops.y; n.Mode=stops.z; n.C.x=float(stops.w);
    }
    else if(entry.Kind==11)
    {
        uint4 imageData=asuint(page.NumericPayload.Load(min(first+3,page.NumericPayload.Count-1)));
        n=imageNode(loadImage(page,imageData.x));
        n.Kind=20; n.First=imageData.y;
        n.T0=page.NumericPayload.Load(min(first,page.NumericPayload.Count-1));
        n.T1=page.NumericPayload.Load(min(first+1,page.NumericPayload.Count-1));
        n.D=page.NumericPayload.Load(min(first+2,page.NumericPayload.Count-1));
    }
    else if(entry.Kind==5 || entry.Kind==9)
    {
        ImagePaintData2D image=loadImage(page,first/8);
        n=imageNode(image); n.Kind=entry.Kind==5 ? 9 : 15; n.First=image.ChildId;
    }
#endif
    return n;
}
float4 leafValue(EvaluationNode n,float2 pixel,GpuBufferRef<float4> numeric)
{
    if(n.Kind==0) return n.A;
    float2 p=float2(dot(n.T0.xyz,float3(pixel,1)),dot(n.T1.xyz,float3(pixel,1)));
#if LUMYTE_IMAGE_GRAPH_RECORDS
    return imagePattern(n,p);
#else
    return n.Kind==20 ? imagePattern(n,polylineImageCoordinates(n,p,numeric)) : n.Kind==9 ? imagePattern(n,p) : gradient(n,p,numeric);
#endif
}
bool shadeGlyph(DrawRecord2D record,DrawPageMetadata2D page,DrawDirectoryEntry2D root,float2 origin,out float4 result)
{
    result=0;
    if(record.Kind!=1 || root.Kind!=9) return false;
    ImagePaintData2D image=loadImage(page,root.PayloadOffset16/8);
    if(image.Reserved0<4 || image.Reserved0>7) return false;
    DrawDirectoryEntry2D child=page.PaintDirectory.Load(min(image.ChildId,page.PaintDirectory.Count-1));
    if(child.Kind!=1) return false;
    uint outer=glyphClipBits(page,record.ClipId,origin);
    if(outer==0) return true;
    float4 color=numericLoad(page.NumericPayload,child.PayloadOffset16);
    EvaluationNode field=imageNode(image);
    float2 center=localPixel(origin+0.5);
    // Atlas coverage already integrates the glyph edge. Only clip boundaries still
    // require correlated samples; the atlas cell has a transparent guard border.
    if((image.Reserved0&3u)>=2u && outer==65535)
    {
        float2 p=float2(dot(field.T0.xyz,float3(center,1)),dot(field.T1.xyz,float3(center,1)));
        float4 coverage=glyphPattern(field,p);
        result=color*((image.Reserved0&3u)==2u ? coverage.r : coverage.g);
        return true;
    }
    float2 shape=float2(dot(record.InverseX.xyz,float3(center,1)),dot(record.InverseY.xyz,float3(center,1)));
    float2 dx=inversePlacement(float2(1,0)),dy=inversePlacement(float2(0,1));
    float2 extent=0.5*float2(abs(dot(record.InverseX.xy,dx))+abs(dot(record.InverseX.xy,dy)),abs(dot(record.InverseY.xy,dx))+abs(dot(record.InverseY.xy,dy)));
    if(outer==65535 && all(shape-extent>=record.Shape0.xy) && all(shape+extent<=record.Shape0.xy+record.Shape0.zw))
    {
        float2 p=float2(dot(field.T0.xyz,float3(center,1)),dot(field.T1.xyz,float3(center,1)));
        result=color*distanceFieldValue(field,glyphPattern(field,p),1);
        return true;
    }

    // Geometry and clip boundaries retain correlated 4x4 coverage. The paint remains
    // a direct glyph evaluation; no general graph traversal or private evaluator arrays.
    for(uint sample=0;sample<16;sample++)
    {
        if(((outer>>sample)&1)==0) continue;
        float2 pixel=localPixel(origin+(float2(sample%4,sample/4)+0.5)/4);
        float2 q=float2(dot(record.InverseX.xyz,float3(pixel,1)),dot(record.InverseY.xyz,float3(pixel,1)));
        if(any(q<record.Shape0.xy) || any(q>=record.Shape0.xy+record.Shape0.zw)) continue;
        float2 p=float2(dot(field.T0.xyz,float3(pixel,1)),dot(field.T1.xyz,float3(pixel,1)));
        result+=color*distanceFieldCoverage(field,p);
    }
    result/=16;
    return true;
}
float4 shadeGraph<let capacity:int>(DrawRecord2D record,DrawPageMetadata2D page,MaskDescriptor2D mask,uint outer,float2 origin,uint ids[LUMYTE_CLOSURE_CAPACITY],uint count)
{
    // These are register/private-memory evaluator views, not a GPU stream.
    // Decode each reachable immutable directory/header/typed descriptor once.
    EvaluationNode nodes[capacity];
    for(uint i=1;i<count;i++)
    {
        uint at=min(i,uint(capacity-1));
        DrawDirectoryEntry2D entry=page.PaintDirectory.Load(min(ids[min(i,LUMYTE_CLOSURE_CAPACITY-1)],page.PaintDirectory.Count-1));
        EvaluationNode n=(EvaluationNode)0;
        if(entry.Kind<=5 || entry.Kind==9 || entry.Kind==10 || entry.Kind==11)
        {
            n=paintLeaf(page,entry);
            if(entry.Kind==9) n.First=findId(ids,count,n.First);
        }
        else
        {
            float4 cell=page.NumericPayload.Load(min(entry.PayloadOffset16,page.NumericPayload.Count-1)); uint4 data=asuint(cell);
            n.First=findId(ids,count,data.x);
            if(entry.Kind==6) { n.Kind=10; n.A=float4(cell.y,0,0,0); }
            else if(entry.Kind==7) { n.Kind=12; n.Count=findId(ids,count,data.y); n.Mode=data.z; }
            else if(entry.Kind==8) { n.Kind=18; n.Mode=clipBits(page,data.y,origin); }
        }
        nodes[at]=n;
    }
    float4 result=0;
    for(uint sample=0;sample<16;sample++)
    {
        if(((outer>>sample)&1)==0) continue;
        float2 pixel=localPixel(origin+(float2(sample%4,sample/4)+0.5)/4);
        float4 values[capacity]; values[0]=0;
        for(uint i=1;i<count;i++)
        {
            uint at=min(i,uint(capacity-1)); EvaluationNode n=nodes[at];
            float4 value=0;
            if(n.Kind==10) value=values[min(n.First,uint(capacity-1))]*n.A.x;
            else if(n.Kind==12) value=composite(values[min(n.First,uint(capacity-1))],values[min(n.Count,uint(capacity-1))],n.Mode);
            else if(n.Kind==18) value=((n.Mode>>sample)&1)!=0 ? values[min(n.First,uint(capacity-1))] : float4(0);
#if !LUMYTE_IMAGE_GRAPH_RECORDS
            else if(n.Kind==15)
            {
                float2 p=float2(dot(n.T0.xyz,float3(pixel,1)),dot(n.T1.xyz,float3(pixel,1)));
                value=values[min(n.First,uint(capacity-1))]*distanceFieldCoverage(n,p);
            }
#endif
            else value=leafValue(n,pixel,page.NumericPayload);
            values[at]=value;
        }
        result+=shapeCoverage(record,page,mask,pixel)*values[min(count-1,uint(capacity-1))];
    }
    return result/16;
}
#if LUMYTE_SIMPLE_RECORDS || LUMYTE_SOLID_PATH_RECORDS
float simpleShape(DrawRecord2D r,float2 pixel) {
    float2 p=float2(dot(r.InverseX.xyz,float3(pixel,1)),dot(r.InverseY.xyz,float3(pixel,1)));
    if(r.Kind==1) return all(p>=r.Shape0.xy) && all(p<r.Shape0.xy+r.Shape0.zw) ? 1 : 0;
    if(r.Kind==3) return distance(p,r.Shape0.xy)<r.Shape0.z ? 1 : 0;
    float radius=asfloat(r.ExtraBits);
    float2 halfSize=r.Shape0.zw/2,q=abs(p-r.Shape0.xy-halfSize)-halfSize+radius;
    return length(max(q,0))+min(max(q.x,q.y),0)<=radius && all(r.Shape0.zw>0) ? 1 : 0;
}
#endif
#if LUMYTE_SOLID_PATH_RECORDS
// Small WebGPU pipeline for solid UI shapes and outlines. Use the same
// 4x4 sample locations, path winding rule and accumulation as the leaf path,
// without compiling image sampling, gradients or arbitrary clipping.
[shader("fragment")]
float4 main(float4 position:SV_Position,nointerpolation uint index:TEXCOORD0):SV_Target0
{
    DrawRecord2D record=arguments.Records.Load(min(index,arguments.Records.Count-1));
    DrawPageMetadata2D page=arguments.PageMetadata.Load(0);
    DrawDirectoryEntry2D root=page.PaintDirectory.Load(min(record.PaintId,page.PaintDirectory.Count-1));
    if(root.Kind==0) return 0;
    float4 color=numericLoad(page.NumericPayload,root.PayloadOffset16);
    float2 origin=floor(position.xy);
    uint outer=viewportBits(origin);
    EvaluationNode n=(EvaluationNode)0; n.First=record.PayloadOffset16; n.Count=record.PayloadCount; n.Mode=record.Mode;
    float4 result=0;
    for(uint sample=0;sample<16;sample++)
    {
        if(((outer>>sample)&1)==0) continue;
        float2 pixel=localPixel(origin+(float2(sample%4,sample/4)+0.5)/4);
        float coverage=1;
        if(record.Kind==4)
        {
            if((record.Mode&2)!=0) pixel=floor(pixel)+0.5;
            float2 p=float2(dot(record.InverseX.xyz,float3(pixel,1)),dot(record.InverseY.xyz,float3(pixel,1)));
            coverage=pathCoverage(n,p,page.NumericPayload);
        }
        else if(record.Kind!=9) coverage=simpleShape(record,pixel);
        result+=coverage*color;
    }
    return result/16;
}
#elif LUMYTE_SIMPLE_RECORDS
[shader("fragment")]
float4 main(float4 position:SV_Position,nointerpolation uint index:TEXCOORD0):SV_Target0 {
    DrawRecord2D record=arguments.Records.Load(min(index,arguments.Records.Count-1));
    if(record.PaintId==0) return 0;
    float4 color=arguments.Palette.Load(min(record.PaintId-1,arguments.Palette.Count-1));
    float2 origin=floor(position.xy); float coverage=0;
    for(uint sample=0;sample<16;sample++) {
        float2 point=origin+(float2(sample%4,sample/4)+0.5)/4;
        if(!viewportContains(point)) continue;
        float2 pixel=localPixel(point);
        coverage+=simpleShape(record,pixel);
    }
    return color*(coverage/16);
}
#elif LUMYTE_STROKE_RECORDS
[shader("fragment")]
float4 main(float4 position:SV_Position,nointerpolation uint index:TEXCOORD0):SV_Target0
{
    DrawRecord2D record=arguments.Records.Load(min(index,arguments.Records.Count-1));
    DrawPageMetadata2D page=arguments.PageMetadata.Load(0);
    DrawDirectoryEntry2D root=page.PaintDirectory.Load(min(record.PaintId,page.PaintDirectory.Count-1));
    if(root.Kind==0) return 0;
    float4 color=numericLoad(page.NumericPayload,root.PayloadOffset16);
    float2 origin=floor(position.xy);
    uint outer=clipBits(page,record.ClipId,origin);
    if(outer==0) return 0;
    EvaluationNode n=(EvaluationNode)0; n.First=record.PayloadOffset16; n.Count=record.PayloadCount; n.Mode=record.Mode;
    if((record.Mode & 0x20000000u)!=0)
    {
        float2 points[16];
        [unroll] for(uint sample=0;sample<16;sample++)
        {
            float2 pixel=origin+(float2(sample%4,sample/4)+0.5)/4;
            points[sample]=float2(dot(record.InverseX.xyz,float3(pixel,1)),dot(record.InverseY.xyz,float3(pixel,1)));
        }
        float2 centre=origin+0.5;
        float2 p=float2(dot(record.InverseX.xyz,float3(centre,1)),dot(record.InverseY.xyz,float3(centre,1)));
        uint2 range=geometryRange(n,p,page.NumericPayload);
        bool indexed=(record.Mode & 0xc0000000u)!=0;
        uint hits=0;
        for(uint i=0;i<range.y;i++)
        {
            uint primitive=indexed ? asuint(numericLoad(page.NumericPayload,range.x+i/4))[i%4] : i;
            float4 a=numericLoad(page.NumericPayload,n.First+primitive*3);
            float4 b=numericLoad(page.NumericPayload,n.First+primitive*3+1);
            float4 c=numericLoad(page.NumericPayload,n.First+primitive*3+2);
            float2 segment=a.zw-a.xy;
            float squared=dot(segment,segment);
            float area=cross2(b.xy-a.xy,c.xy-a.xy);
            [unroll] for(uint sample=0;sample<16;sample++)
            {
                uint bit=1u<<sample;
                if((outer & bit)==0 || (hits & bit)!=0) continue;
                float2 point=points[sample];
                bool inside=false;
                if(c.w==2)
                {
                    if(abs(area)<1e-20) continue;
                    float u=cross2(b.xy-point,c.xy-point)/area;
                    float v=cross2(c.xy-point,a.xy-point)/area;
                    inside=u>=0 && v>=0 && 1-u-v>=0;
                }
                else
                {
                    float t=squared>0 ? dot(point-a.xy,segment)/squared : 0;
                    if(c.w==1 && (t<0 || t>1 || squared==0)) continue;
                    float2 delta=point-(a.xy+saturate(t)*segment);
                    inside=dot(delta,delta)<=b.x*b.x;
                }
                if(inside) hits|=bit;
            }
            if(hits==outer) break;
        }
        return color*(float(countbits(hits))/16);
    }
    float2 centre=origin+0.5;
    float2 p=float2(dot(record.InverseX.xyz,float3(centre,1)),dot(record.InverseY.xyz,float3(centre,1)));
    float2 footprint=float2(abs(record.InverseX.x)+abs(record.InverseX.y),abs(record.InverseY.x)+abs(record.InverseY.y))*0.375;
    if((record.Mode & 0x80000000u)!=0)
    {
        float4 bounds=numericLoad(page.NumericPayload,record.PayloadOffset16);
        uint4 header=asuint(numericLoad(page.NumericPayload,record.PayloadOffset16+1));
        if(any(footprint/bounds.zw*float2(header.xy)>0.9))
        {
            float4 result=0;
            [unroll] for(uint sample=0;sample<16;sample++)
            {
                if(((outer>>sample)&1)==0) continue;
                float2 pixel=origin+(float2(sample%4,sample/4)+0.5)/4;
                float2 point=float2(dot(record.InverseX.xyz,float3(pixel,1)),dot(record.InverseY.xyz,float3(pixel,1)));
                result+=meshCoverage(n,point,page.NumericPayload)*color;
            }
            return result/16;
        }
    }
    bool indexed=(n.Mode & 0xc0000000u)!=0;
    uint2 range=geometryRange(n,p,page.NumericPayload);
    float coverage[16];
    [unroll] for(uint sample=0;sample<16;sample++) coverage[sample]=0;
    for(uint i=0;i<range.y;i++)
    {
        uint primitive=indexed ? asuint(numericLoad(page.NumericPayload,range.x+i/4))[i%4] : i;
        float4 a=numericLoad(page.NumericPayload,n.First+primitive*3),b=numericLoad(page.NumericPayload,n.First+primitive*3+1),c=numericLoad(page.NumericPayload,n.First+primitive*3+2);
        if(any(p+footprint+0.0001<min(a.xy,min(b.xy,c.xy))) || any(p-footprint-0.0001>max(a.xy,max(b.xy,c.xy)))) continue;
        float area=cross2(b.xy-a.xy,c.xy-a.xy);
        if(abs(area)<1e-20) continue;
        [unroll] for(uint sample=0;sample<16;sample++)
        {
            if(((outer>>sample)&1)==0) continue;
            float2 pixel=origin+(float2(sample%4,sample/4)+0.5)/4;
            float2 point=float2(dot(record.InverseX.xyz,float3(pixel,1)),dot(record.InverseY.xyz,float3(pixel,1)));
            float u=cross2(b.xy-point,c.xy-point)/area;
            float v=cross2(c.xy-point,a.xy-point)/area;
            float w=1-u-v;
            if(u>=0 && v>=0 && w>=0) coverage[sample]=max(coverage[sample],saturate(u*a.z+v*b.z+w*c.z));
        }
    }
    float4 result=0;
    [unroll] for(uint sample=0;sample<16;sample++)
    {
        if(((outer>>sample)&1)!=0) result+=coverage[sample]*color;
    }
    return result/16;
}
#else
[shader("fragment")]
float4 main(float4 position:SV_Position,nointerpolation uint index:TEXCOORD0):SV_Target0
{
    DrawRecord2D record=arguments.Records.Load(min(index,arguments.Records.Count-1));
    DrawPageMetadata2D page=arguments.PageMetadata.Load(0);
    DrawDirectoryEntry2D root=page.PaintDirectory.Load(min(record.PaintId,page.PaintDirectory.Count-1));
    if(root.Kind==0) return 0;
    float2 origin=floor(position.xy);
#if LUMYTE_IMAGE_GRAPH_RECORDS
    uint outer=clipBits(page,record.ClipId,origin);
    if(outer==0) return 0;
    MaskDescriptor2D mask=(MaskDescriptor2D)0;
    uint ids[LUMYTE_CLOSURE_CAPACITY];
    uint count=reachable(page,record.PaintId,ids);
    return shadeGraph<8>(record,page,mask,outer,origin,ids,count);
#elif LUMYTE_IMAGE_OPACITY_RECORDS
    // CPU eligibility admits only rectangles and image/solid leaves, optionally
    // wrapped by one opacity node. Keep graph discovery out of this pipeline.
    uint outer=clipBits(page,record.ClipId,origin);
    bool hasOpacity=root.Kind==6;
    float opacity=1;
    if(hasOpacity)
    {
        float4 cell=numericLoad(page.NumericPayload,root.PayloadOffset16);
        opacity=cell.y;
        uint child=asuint(cell.x);
        root=page.PaintDirectory.Load(min(child,page.PaintDirectory.Count-1));
    }
    EvaluationNode image=(EvaluationNode)0;
    float4 solidColor=0;
    if(root.Kind==5) image=imageNode(loadImage(page,root.PayloadOffset16/8));
    else solidColor=numericLoad(page.NumericPayload,root.PayloadOffset16);
    float4 result=0;
    [unroll] for(uint sample=0;sample<16;sample++)
    {
        if(((outer>>sample)&1)==0) continue;
        float2 pixel=localPixel(origin+(float2(sample%4,sample/4)+0.5)/4);
        float2 point=float2(dot(record.InverseX.xyz,float3(pixel,1)),dot(record.InverseY.xyz,float3(pixel,1)));
        float coverage=record.Kind==9 || (all(point>=record.Shape0.xy) && all(point<record.Shape0.xy+record.Shape0.zw)) ? 1 : 0;
        float4 color=solidColor;
        if(root.Kind==5)
        {
            float2 texel=float2(dot(image.T0.xyz,float3(pixel,1)),dot(image.T1.xyz,float3(pixel,1)));
            color=imagePattern(image,texel);
        }
        if(hasOpacity) color*=opacity;
        result+=coverage*color;
    }
    return result/16;
#else
    float4 glyph;
    if(shadeGlyph(record,page,root,origin,glyph)) return glyph;
#if LUMYTE_GLYPH_RECORDS
    return 0; // Eligibility is validated for every record before selecting this pipeline.
#else
    uint outer=clipBits(page,record.ClipId,origin);
    if(outer==0) return 0;
    MaskDescriptor2D mask=(MaskDescriptor2D)0;
    if(record.Kind==7 || record.Kind==8) mask=loadMask(page,record.PayloadOffset16/5);
    if(root.Kind<=5 || root.Kind==10)
    {
        EvaluationNode leaf=paintLeaf(page,root); float4 result=0;
        float coverage[16]; bool grouped=geometrySamples(record,page,origin,outer,coverage);
        [unroll] for(uint sample=0;sample<16;sample++)
        {
            if(((outer>>sample)&1)==0) continue;
            float2 pixel=localPixel(origin+(float2(sample%4,sample/4)+0.5)/4);
            result+=(grouped ? coverage[sample] : shapeCoverage(record,page,mask,pixel))*leafValue(leaf,pixel,page.NumericPayload);
        }
        return result/16;
    }
#if LUMYTE_LEAF_RECORDS
    return 0; // Eligibility requires every paint directory entry to be a leaf.
#else
    uint ids[LUMYTE_CLOSURE_CAPACITY]; uint count=reachable(page,record.PaintId,ids);
#if LUMYTE_MEDIUM_PAINT_GRAPH
    return shadeGraph<16>(record,page,mask,outer,origin,ids,count);
#elif LUMYTE_SMALL_PAINT_GRAPH
    return shadeGraph<8>(record,page,mask,outer,origin,ids,count);
#else
    return count<=8 ? shadeGraph<8>(record,page,mask,outer,origin,ids,count)
        : count<=16 ? shadeGraph<16>(record,page,mask,outer,origin,ids,count)
        : shadeGraph<256>(record,page,mask,outer,origin,ids,count);
#endif
#endif
#endif
#endif
}

#endif
