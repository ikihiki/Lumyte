# Optional sprite PNG preparation

MapLibreSpritePng.Decode uses the maintained managed StbImageNext decoder, pinned
to NuGet1.2.2 (Unlicense OR MIT). Package provenance:
<https://github.com/StbSharp/StbImageNext/commit/57c25bd9e65a3be2cbbfd78ba0988252ad80dbba>

This adapter supports static noninterlaced8-bit grayscale, grayscale-alpha, RGB,
RGBA and indexed PNG. Other bit depths, interlace, APNG and nonstandard critical
chunks explicitly reject. It does not implement general image/color-management
compatibility, HTTP acquisition, GPU upload or raster map drawing.

Prepare a bounded MapLibreSpriteManifest with expected image dimensions first.
Decode outside Record with an explicit per-call working capacity. Before invoking
the decoder, the adapter copies at most16Mi encoded bytes, checks signature,
IHDR/dimensions/format, <=1024 bounded chunks, chunk CRC32, consecutive IDAT and final
IEND/no trailing container bytes. Mutable input must not change during copying.

The exact pinned PNG source uses seekable IDAT streams and ~64Ki row blocks, not
unbounded full-image inflate storage. Noninterlace/8-bit restrictions bound managed
conversion arrays. Conservative per-call reservation is encoded bytes +8 RGBA
capacities +manifest storage +4Mi scratch allowance, including independent returned
pixel ownership. This is not a process-wide GC/native allocator/network bound or a
concurrent admission owner; callers must separately bound parallel preparations.

Cancellation is checked through validation/CRC blocks, decoder stream Read/ReadByte
and before/after decoding and output copying. Synchronous decoder row-filter loops
finish a bounded row block before the next stream check; cancellation is not hard
preemption. Decode returns MapLibreSpritePixels owning a private RGBA copy. No
GPU resources are borrowed and no decoder object is retained. The packaged1.2.2
ImageResult is a managed-array object, not IDisposable.

Tests cover exact transparent RGBA roundtrip, RGB/gray/gray-alpha and an independent
Python-zlib indexed palette+tRNS fixture, output region extraction, mismatched
dimensions, chunk checksum/truncation, capacity and pre-cancellation errors.

## Scoped native acquisition

HttpSpriteAtlasLoader accepts explicit JSON and PNG URIs under one immutable
HttpMvtPolicy origin/directory. Both bodies and decoding share one total deadline,
caller cancellation and owner stop. It queues no work: maxOperations<=policy
MaxInFlight and aggregate conservative per-operation working reservation must fit
policy.MaxResidentBytes before creating a client. Per-operation allowance is
16*(jsonCap+1)+2*(pngCap+1)+8*rgbaCap+12Mi, covering metadata, encoded buffers,
decode copies and scratch, not runtime TLS/process allocations or caller-retained
returned atlases.

Native handlers disable redirects, decompression, cookies, proxy, credential
injection and response draining, with16Ki response headers. Bodies are counted to
cap+1; non-success/redirect/compressed/unsupported declared media reject. No retries,
disk/memory cache or style URL discovery is introduced. Browser strict native
handler behavior is explicitly unsupported.

DisposeAsync stops admission, cancels HTTP and bounded decoder preparation, drains
all admitted operations and then disposes owned transport. BorrowTrustedClient
requires explicit acknowledgement of an uninspectable cancellation/handler
contract; its client remains caller-owned. Returned pixel owners remain caller-owned
and usable after loader shutdown; keep/release them with explicit application budgets.

## Style sprite declarations

MapLibreSpriteSource.Parse(styleJson, styleUri, policy, pixelRatio:1 or2) prepares
a legacy sprite URL string or up to16 named {id,url} entries, outside recording.
Relative base URLs resolve against styleUri, then append .json/.png or @2x.json/
@2x.png. Both base and expanded URLs must satisfy the immutable origin/directory
scope; query/fragment/credentials are not allowed and no density fallback is hidden.
Absent sprite gives no declarations.

LoadSourceAsync(declaration) uses the same bounded LoadAsync acquisition/stop
contract; it does not fetch every declaration or retain an unbounded atlas catalog.
Keep the declaration ID with the returned pixel owner. QualifyImageName maps default
sprites to their original names and other namespaces to id:name. Actual image
logical sizes still use each entry's pixelRatio metadata, not the URL suffix alone.
Namespace merging, duplicate qualified image handling and GPU icon binding are
separate preparation work, not automatically established by URL parsing.
