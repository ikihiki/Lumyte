#include "lumyte.slang"

struct DrawingInstruction
{
    float4 T0; float4 T1; float4 A; float4 B; float4 C; float4 D;
    uint Kind; uint First; uint Count; uint Mode;
    GpuTextureRef Texture; GpuSamplerRef Sampler;
};
struct DrawingArguments
{
    GpuBufferRef<DrawingInstruction> Instructions;
    GpuBufferRef<float4> Data;
    uint Count; uint Root; uint GraphMode; float Opacity;
    float4 SourceBounds; float4 OriginalBounds; float4 PixelOrigin;
    GpuTextureRef SourceTexture; GpuTextureRef OriginalTexture; GpuSamplerRef GraphSampler;
};
ConstantBuffer<DrawingArguments> arguments;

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
float4 colorLineRaw(DrawingInstruction n, float t)
{
    if(n.Count == 0) return 0;
    if(n.Count == 1) return arguments.Data.Load(n.First+1);
    float start = arguments.Data.Load(n.First).x;
    float end = arguments.Data.Load(n.First+(n.Count-1)*2).x;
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
    if(t < start) return arguments.Data.Load(n.First+1);
    uint left = 0;
    for(uint i=1; i<n.Count; i++)
    {
        float offset = arguments.Data.Load(n.First+i*2).x;
        if(t < offset)
        {
            float before = arguments.Data.Load(n.First+left*2).x;
            return lerp(arguments.Data.Load(n.First+left*2+1), arguments.Data.Load(n.First+i*2+1), (t-before)/(offset-before));
        }
        left=i;
    }
    return arguments.Data.Load(n.First+(n.Count-1)*2+1);
}
// SVG gradients interpolate premultiplied encoded sRGB, not linear-light stops.
float4 colorLine(DrawingInstruction n, float t)
{
    float4 value=colorLineRaw(n,t);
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
float4 imageTap(DrawingInstruction n, int2 pixel)
{
    int x=tiled(pixel.x,int(n.A.z),uint(n.B.z));
    int y=tiled(pixel.y,int(n.A.w),uint(n.B.w));
    if(x<0 || y<0) return 0;
    float2 uv=(n.A.xy+float2(x+0.5,y+0.5))/n.B.xy;
    float4 color=LumyteSampleGrad(n.Texture,n.Sampler,uv,0,0);
    if(n.C.y==0) color.rgb*=color.a;
    return color;
}
float4 imagePattern(DrawingInstruction n,float2 p)
{
    if(n.C.x==0) return imageTap(n,int2(floor(p)));
    float2 point=p-0.5, fraction=frac(point);
    int2 corner=int2(floor(point));
    return lerp(lerp(imageTap(n,corner),imageTap(n,corner+int2(1,0)),fraction.x),
                lerp(imageTap(n,corner+int2(0,1)),imageTap(n,corner+int2(1,1)),fraction.x),fraction.y);
}
float distanceFieldCoverage(DrawingInstruction n,float2 p)
{
    float4 distances=imagePattern(n,p);
    uint sampling=uint(n.D.w)&3u;
    if(sampling>=2) return sampling==2 ? distances.r : distances.g;
    float sd=n.D.y==2 ? distances.a : max(min(distances.r,distances.g),min(max(distances.r,distances.g),distances.b));
    // This is the affine equivalent of fwidth(sourceTexel), independent of divergent
    // paint evaluation. Distances are numerical data, never decoded as sRGB or alpha-premultiplied.
    float2 footprint=max(abs(float2(n.T0.x,n.T1.x))+abs(float2(n.T0.y,n.T1.y)),float2(1e-10));
    if(n.D.y==1)
    {
        // Singular values distinguish real minification from rotation: a 1:1 rotated
        // glyph must retain RGB sharp corners even though its fwidth exceeds one texel.
        float a=dot(n.T0.xy,n.T0.xy),b=dot(n.T0.xy,n.T1.xy),c=dot(n.T1.xy,n.T1.xy);
        float maximumScale=sqrt(max(0,0.5*(a+c+sqrt((a-c)*(a-c)+4*b*b))));
        sd=lerp(sd,distances.a,saturate(maximumScale-1));
    }
    float screenRange=n.D.x*0.5*(1/footprint.x+1/footprint.y);
    if(sampling==1) sd=0.5-abs(distances.a-0.5);
    // evaluate is integrated over 4x4 correlated shape/clip samples. A quarter-pixel
    // ramp here avoids applying a full-pixel reconstruction filter sixteen times.
    float slope=screenRange*4;
    float feather=n.C.z;
    if(feather>0) slope=min(slope,n.D.x/(2*feather));
    return saturate((sd-n.D.z)*slope+0.5);
}
float pathCoverage(DrawingInstruction n,float2 p)
{
    int winding=0;
    for(uint i=0;i<n.Count;i++)
    {
        float4 edge=arguments.Data.Load(n.First+i);
        // Half-open intervals count shared vertices once and exclude horizontal edges.
        bool upward=edge.y<=p.y && p.y<edge.w;
        bool downward=edge.w<=p.y && p.y<edge.y;
        if(!upward && !downward) continue;
        float side=cross2(edge.zw-edge.xy,p-edge.xy);
        if(upward && side>0) winding++;
        if(downward && side<0) winding--;
    }
    return (n.Mode&1)==0 ? (winding!=0 ? 1 : 0) : ((abs(winding)%2)!=0 ? 1 : 0);
}
float meshCoverage(DrawingInstruction n,float2 p)
{
    float result=0;
    for(uint i=0;i<n.Count;i++)
    {
        float4 a=arguments.Data.Load(n.First+i*3),b=arguments.Data.Load(n.First+i*3+1),c=arguments.Data.Load(n.First+i*3+2);
        float area=cross2(b.xy-a.xy,c.xy-a.xy);
        if(abs(area)<1e-20) continue;
        float u=cross2(b.xy-p,c.xy-p)/area;
        float v=cross2(c.xy-p,a.xy-p)/area;
        float w=1-u-v;
        if(u>=0 && v>=0 && w>=0) result=max(result,saturate(u*a.z+v*b.z+w*c.z));
    }
    return result;
}
float2 polylineImageCoordinates(DrawingInstruction n,float2 p)
{
    float best=3.4e38;
    float2 coordinate=0;
    for(uint edge=0;edge<min(uint(n.D.y),1024u);edge++)
    {
        float4 points=arguments.Data.Load(uint(n.D.x)+edge*2);
        float4 metric=arguments.Data.Load(uint(n.D.x)+edge*2+1);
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
    float4 row0=arguments.Data.Load(n.First),row1=arguments.Data.Load(n.First+1);
    return float2(dot(row0.xyz,float3(coordinate,1)),dot(row1.xyz,float3(coordinate,1)));
}
float polylineProgress(DrawingInstruction n,float2 p)
{
    float best=3.4e38, progress=0;
    for(uint edge=0;edge<min(uint(n.D.y),1024u);edge++)
    {
        float4 points=arguments.Data.Load(uint(n.D.x)+edge*2);
        float4 metric=arguments.Data.Load(uint(n.D.x)+edge*2+1);
        float2 delta=points.zw-points.xy, relative=p-points.xy;
        float along=saturate(dot(relative/metric.y,delta/metric.y));
        float2 residual=relative-delta*along;
        float distance=dot(residual,residual);
        if(distance<best) { best=distance; progress=n.D.w>0 ? metric.z+along*metric.w : (metric.x+along*metric.y)/n.D.z; }
    }
    return saturate(progress);
}
float4 evaluate<let capacity : int>(float2 pixel)
{
    float4 values[capacity];
    for(uint clearIndex=0;clearIndex<capacity;clearIndex++) values[clearIndex]=0;
    for(uint i=0;i<arguments.Count;i++)
    {
        // Physical-pointer loads may be scalarized for an inactive SIMD loop-exit lane.
        // Bound the fetch by the independently supplied buffer range, not the loop bound.
        // Valid programs still read i; an inactive i == Count cannot read one-past-end.
        DrawingInstruction n=arguments.Instructions.Load(min(i,arguments.Instructions.Count-1));
        float2 p=float2(dot(n.T0.xyz,float3(pixel,1)),dot(n.T1.xyz,float3(pixel,1)));
        float4 value=0;
#if defined(LUMYTE_CLIP_ONLY)
        if(n.Kind==0) value=n.A;
        else if(n.Kind==16)
        {
            float2 sampleIndex=floor(pixel*4);
            value=all(sampleIndex>=n.A.xy) && all(sampleIndex<n.A.zw) ? values[n.First] : float4(0);
        }
        else if(n.Kind==17)
        {
            int2 point=int2(floor(pixel))-int2(n.A.xy);
            if(all(point>=0) && all(point<int2(n.A.zw)))
            {
                uint index=uint(point.y)*uint(n.A.z)+uint(point.x);
                float4 packed=arguments.Data.Load(min(n.Count+index/4,arguments.Data.Count-1));
                uint bits=uint(packed[index%4]);
                uint2 sub=uint2(floor(frac(pixel)*4));
                value=((bits>>(sub.y*4+sub.x))&1)!=0 ? values[n.First] : float4(0);
            }
        }
#else
        if(n.Kind==0) value=n.A;
        else if(n.Kind==1) value=all(p>=n.A.xy) && all(p<n.A.xy+n.A.zw) ? 1 : 0;
        else if(n.Kind==2)
        {
            float2 halfSize=n.A.zw/2, q=abs(p-n.A.xy-halfSize)-halfSize+n.B.x;
            value=length(max(q,0))+min(max(q.x,q.y),0)<=n.B.x && all(n.A.zw>0) ? 1 : 0;
        }
        else if(n.Kind==3) value=distance(p,n.A.xy)<n.A.z ? 1 : 0;
        else if(n.Kind==4)
        {
            float2 center=floor(pixel)+0.5;
            float2 pathPoint=(n.Mode&2)!=0 ? float2(dot(n.T0.xyz,float3(center,1)),dot(n.T1.xyz,float3(center,1))) : p;
            value=pathCoverage(n,pathPoint);
        }
        else if(n.Kind==5)
        {
            float2 center=floor(pixel)+0.5;
            float2 meshPoint=n.Mode==1 ? float2(dot(n.T0.xyz,float3(center,1)),dot(n.T1.xyz,float3(center,1))) : p;
            value=meshCoverage(n,meshPoint);
        }
        else if(n.Kind==18)
        {
            float coverage=0;
            for(uint slice=0;slice<min(n.Count,16u);slice++)
            {
                float4 header=arguments.Data.Load(n.First+slice);
                DrawingInstruction part=n; part.First=uint(header.x); part.Count=uint(header.y);
                coverage+=header.z*meshCoverage(part,p);
            }
            value=saturate(coverage);
        }
        else if(n.Kind==6)
        {
            float2 perpendicular=float2(n.B.y-n.A.y,n.A.x-n.B.x);
            float denominator=dot(n.A.zw-n.A.xy,perpendicular);
            value=denominator!=0 ? colorLine(n,dot(p-n.A.xy,perpendicular)/denominator) : float4(0);
        }
        else if(n.Kind==7)
        {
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
            value=found ? colorLine(n,t) : float4(0);
        }
        else if(n.Kind==8)
        {
            float angle=atan2(p.y-n.A.y,p.x-n.A.x);
            if(angle<0) angle+=6.28318530718;
            if(n.A.w!=n.A.z) value=colorLine(n,(angle-n.A.z)/(n.A.w-n.A.z));
            else if(n.Mode==0 && n.Count>0)
            {
                // All stop angles coincide for a pad sweep with zero angular span.
                // Rays below that angle use the first color and the rest the last.
                value=arguments.Data.Load(n.First+(angle<n.A.z ? 1 : (n.Count-1)*2+1));
            }
        }
        else if(n.Kind==19) value=colorLine(n,polylineProgress(n,p));
        else if(n.Kind==20) value=imagePattern(n,polylineImageCoordinates(n,p));
        else if(n.Kind==9) value=imagePattern(n,p);
        else if(n.Kind==10) value=values[n.First]*n.A.x;
        else if(n.Kind==11) value=values[n.First]*values[n.Count];
        else if(n.Kind==12) value=composite(values[n.First],values[n.Count],n.Mode);
        else if(n.Kind==13 || n.Kind==14)
        {
            if(all(p>=n.A.xy) && all(p<n.A.xy+n.A.zw))
            {
                float2 texel=n.B.xy+(p-n.A.xy)*n.B.zw/n.A.zw;
                float2 dx=float2(n.T0.x,n.T1.x)*n.B.zw/n.A.zw;
                float2 dy=float2(n.T0.y,n.T1.y)*n.B.zw/n.A.zw;
                float4 sample=LumyteSampleGrad(n.Texture,n.Sampler,texel/n.C.xy,dx/n.C.xy,dy/n.C.xy);
                if(n.Kind==13) value=sample.r;
                else
                {
                    float distance=n.Mode==0 ? sample.r : max(min(sample.r,sample.g),min(max(sample.r,sample.g),sample.b));
                    float rate=max(length(dx),length(dy));
                    value=saturate(0.5+(distance-0.5)*n.C.z/max(rate,1e-8));
                }
            }
        }
        else if(n.Kind==15) value=values[n.First]*distanceFieldCoverage(n,p);
        else if(n.Kind==16)
        {
            float2 sampleIndex=floor(pixel*4);
            value=all(sampleIndex>=n.A.xy) && all(sampleIndex<n.A.zw) ? values[n.First] : float4(0);
        }
        else if(n.Kind==17)
        {
            int2 point=int2(floor(pixel))-int2(n.A.xy);
            if(all(point>=0) && all(point<int2(n.A.zw)))
            {
                uint index=uint(point.y)*uint(n.A.z)+uint(point.x);
                float4 packed=arguments.Data.Load(min(n.Count+index/4,arguments.Data.Count-1));
                uint bits=uint(packed[index%4]);
                uint2 sub=uint2(floor(frac(pixel)*4));
                value=((bits>>(sub.y*4+sub.x))&1)!=0 ? values[n.First] : float4(0);
            }
        }
#endif
        values[i]=value;
    }
    return values[arguments.Root];
}
float4 graphSample(GpuTextureRef textureRef,float4 bounds,float2 pixel)
{
    if(any(pixel<bounds.xy) || any(pixel>=bounds.xy+bounds.zw)) return 0;
    return LumyteSampleGrad(textureRef,arguments.GraphSampler,(pixel-bounds.xy)/bounds.zw,0,0);
}
[shader("fragment")]
float4 main(float4 position : SV_Position) : SV_Target0
{
    float4 result=0;
    float totalCoverage=0;
    float2 origin=floor(position.xy);
    for(uint y=0;y<4;y++)
    {
        for(uint x=0;x<4;x++)
        {
            float2 p=origin+(float2(x,y)+0.5)/4;
#if defined(LUMYTE_DRAWING_CAPACITY)
            // A separate pipeline keeps common clips out of the 256-value interpreter.
            float4 sample=evaluate<LUMYTE_DRAWING_CAPACITY>(p);
#elif defined(LUMYTE_WGSL)
            // SwiftShader compiles the whole interpreter for each specialization at first
            // use. Emit one copy on WebGPU, keeping the full instruction budget.
            float4 sample=evaluate<256>(p);
#else
            // Common shapes and short paint/clip graphs avoid the large scratch
            // array. Keep the full interpreter for the existing 256-node budget.
            float4 sample=arguments.Count<=8 ? evaluate<8>(p) : arguments.Count<=16 ? evaluate<16>(p) : evaluate<256>(p);
#endif
            if(arguments.GraphMode!=0)
            {
                float coverage=sample.a;
                totalCoverage+=coverage;
                float2 global=p+arguments.PixelOrigin.xy;
                float4 source=graphSample(arguments.SourceTexture,arguments.SourceBounds,global)*arguments.Opacity;
                sample=source*coverage;
                if(arguments.GraphMode>=2)
                {
                    float4 backdrop=graphSample(arguments.OriginalTexture,arguments.OriginalBounds,global);
                    sample=arguments.GraphMode==2 ? sample+backdrop*(1-coverage)
                        : composite(source,backdrop,arguments.GraphMode-3)*coverage+backdrop*(1-coverage);
                }
            }
            result+=sample;
        }
    }
    if(arguments.GraphMode>=2 && totalCoverage==0) discard;
    return result/16;
}
