// Cached scanline masks retain all sixteen sample bits. Each shape owns its
// packed words, so odd widths and adjacent shapes never share a writer.
// Header: first shape, shape span, then four words per shape.
// Dense: [0, payload base, row word pitch, 0].
// Sparse: [1, tile map base, tile columns, 0], with 8x8 tiles.
// Tile values 0xfffffffe/0xffffffff encode empty/full; all other values are
// absolute payload offsets to 32 words of paired sixteen-bit pixel masks.
static const uint ScanlineEmpty=0xfffffffeu;
static const uint ScanlineFull=0xffffffffu;

uint scanlinePackedAddress(GpuRWBufferRef<uint> coverage,uint shape,uint2 pixel)
{
    uint header=2+(shape-coverage.Load(0))*4;
    uint base=coverage.Load(header+1),pitch=coverage.Load(header+2);
    if(coverage.Load(header)==0) return base+pixel.y*pitch+pixel.x/2;
    uint tile=coverage.Load(base+(pixel.y/8)*pitch+pixel.x/8);
    if(tile>=ScanlineEmpty) return tile;
    return tile+(pixel.y&7)*4+(pixel.x&7)/2;
}

uint loadScanlinePackedMask(GpuBufferRef<uint> coverage,uint shape,uint2 pixel)
{
    uint header=2+(shape-coverage.Load(0))*4;
    uint base=coverage.Load(header+1),pitch=coverage.Load(header+2),address;
    if(coverage.Load(header)==0) address=base+pixel.y*pitch+pixel.x/2;
    else
    {
        uint tile=coverage.Load(base+(pixel.y/8)*pitch+pixel.x/8);
        if(tile==ScanlineEmpty) return 0;
        if(tile==ScanlineFull) return 0xffffu;
        address=tile+(pixel.y&7)*4+(pixel.x&7)/2;
    }
    return (coverage.Load(address)>>((pixel.x&1)*16))&0xffffu;
}
