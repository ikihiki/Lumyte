# Sprite ownership and submissions

Prepared raster styles borrow graphics resources. Never put GPU images inside
resource-independent vector TextLayout2D snapshots.

MapSpriteAtlasOwner.AdoptUploaded(texture, view, sampler, manifest) transfers exclusive
ownership on success only. Complete upload and staging retirement before adoption.
A failed validation leaves all arguments caller-owned. The owner allocates no GPU
storage and does not infer device memory budgets or wait for an unknown upload.

For every frame:
1. Reserve owner.BeginUse() before recording or preparing cached styles/draw lists.
2. Use lease.Sprites with MapLibreStyle.ParseWithRasterIcons (or retain the cached
   style under a new live lease of the SAME owner).
3. Attach the consuming submission with lease.AttachSubmission(submission).
4. Confirm submission completion, then lease.Retire() BEFORE disposing its handle.
   One lease covers at most one submission; reserve another lease for another submit.
5. Dispose the atlas owner only after all submitted/unsubmitted uses can retire.

If a wait is cancelled, the GPU may still be active. Do not unwind a submitted
lease and expect Dispose to release it: it deliberately throws while unconfirmed.
Drain WaitAsync without cancellation and retire before leaving the frame scope.
An unsubmitted abandoned preparation may Dispose/Retire its lease directly.
Keep failed/disposed-unconfirmed submission leases available for explicit host
recovery; device-loss force-release is not implemented. Owner DisposeAsync waits
for registered leases and cannot establish completion after their proof was lost.

Stop rejects new leases and waits for live ones, then disposes view, sampler and
texture. If disposal throws, repeat DisposeAsync: already successful resource
cleanup is not repeated. No resources are automatically released by map/style/
session disposal; ownership and submission accounting remain explicit.

Directly borrowed MapPreparedSprite remains available when the host already owns
equivalent GPU lifetime management. CPU MapLibreSpritePixels can be disposed after
a completed upload has independently established GPU content; no raster style
borrows CPU pixel storage.

## Namespaced multi-atlas frame catalogs

MapSpriteCatalogUse.Acquire(namespaceOwners) reserves all member uses before recording.
It supports1..16 namespaces,4096 total qualified images and an explicit flattened
metadata budget. Namespace default keeps image names; others produce id:name.
Qualified collisions (including default image names containing namespace prefixes)
reject instead of overwriting. The same owner under multiple namespace aliases is
pinned once. Preparation failure/cancellation rolls back all acquired unsubmitted
uses; original owners are never transferred to the catalog.

Pass catalog.Sprites to ParseWithRasterIcons, attach the consuming submission to the
catalog, then retire it after confirmed completion and BEFORE disposing the handle.
The same submission pins every distinct member atlas. Catalog disposal follows
the same unsubmitted/completed-only rules as single-atlas uses; cancelled/failed/
unconfirmed waits do not allow release. Keep handles and catalog available on
attachment/retirement errors; never force rollback a possibly submitted atlas.
Access after retirement begins rejects; pre-retirement references are borrowed,
not independent owners. Each atlas owner still stops/disposes independently.

## Background patterns

`MapStyleLayer.BackgroundPatternPass` and `ParseWithRasterIcons` accept a copied
prepared catalog for `background-pattern`. The same live atlas/catalog-use
requirement covers these cached styles, recording, retained draw lists and GPU
submissions: a paint graph borrows its source view and never owns the atlas.
No loading, decoding or upload occurs in `Record`.

The initial implementation repeats the exact source region in both axes,
converts texels using the entry pixelRatio, anchors phase at the Mercator world
origin and scales periods by `2^(zoom-floor(zoom))`. Double-precision modulo
reduces camera displacement before producing the float sampling matrix.
Image names and opacity may depend on camera zoom, not features; missing image
names omit the pass instead of drawing background-color. Background order,
visibility, zoom intervals and opacity remain independent. Catalogs are copied
with at most4096 entries and513 characters per name. Sampling requires matching
min/mag filters and anisotropy1, as for fractional-opacity raster icons.

This is not official pattern crossfade/transition or SDF support. Fractional
zoom phase parity with MapLibre, seam behavior at world wrapping, arbitrary
minification, hardware/Browser/AOT and all other pattern layer types still need
separate implementation/comparison. Current software-Vulkan readback proves
subregion repetition without neighboring atlas texels, camera pan, opacity,
source alpha and DPI1/2, not comprehensive visual equivalence.

## Polygon fill patterns

`MapStyleLayer.FillPatternPass` uses the same copied, bounded borrowed catalog
and source-relative world-phase sampler as background patterns. Feature and
camera expressions may select names and opacity. A missing image omits the
fill, while invalid selector/opacity values fail whole-record preflight before
any canvas writes. `fill-color` does not tint images. Existing polygon winding
preserves holes; geometry and pattern phase follow `fill-translate` together.
Tile ownership clipping and existing CPU/geometry reservations remain in force.

The importer handles this path separately from solid dynamic paints so image
metadata cannot be lost through an unrelated color resolver clone. It rejects
explicit `fill-outline-color` together with patterns and does not yet translate
legacy stops, pattern transitions/crossfades, SDF patterns or provide official
world-wrap/fractional zoom phase equivalence. All source views still need live
atlas/catalog-use pins through final consuming GPU completion. No network,
decoding, upload or extra texture ownership is introduced inside recording.

Software-Vulkan readback checks actual attribute-selected polygon fill regions,
source alpha plus camera-opacity expression, holes/outside exclusion, translated
pattern phase and DPI1/2. This is not full MapLibre rasterization parity, nor
line-pattern support.

## Explicit alpha-SDF point sprites

`MapPreparedSprite.CreateSdf` requires an entry marked sdf plus an immutable
`MapSpriteSdfEncoding` (source-texel range in(0,256], contour in(0,1)). Sprite JSON
alone does not describe these encoder values; callers must supply verified
parameters. Data must use a raw linear Rgba8Unorm/Rgba16Float sampled view, never
sRGB decoding. Field reconstruction explicitly uses native linear filtering,
independent of the retained Image2D color sampler. Ordinary constructor/adoption
continue rejecting sdf entries instead of guessing.

`MapSpriteAtlasOwner.AdoptSdfUploaded` adopts an already uploaded all-SDF atlas
with the same fail-without-transfer, nonqueued use cap, stopped admission,
submission proof, drained disposal and retry contracts as color atlases. GPU
allocation/upload are still application-managed and must already be complete.
Never dispose a source view while a style/draw list/submission can use it.

`RasterIcons` recognizes explicit fields in all-SDF or mixed prepared catalogs and
supplies the default black field tint. `WithSdfColor` clones prepared data and
validates through existing color/opacity preflight; it requires at least one field.
Mixed color images retain sampled RGB and are not tinted. Color-only bitmap tinting
remains unsupported. Native field masking applies tint/opacity once, with
existing point size/rotation/anchors/collision and candidate/resource limits.

This preparation does not add single-physical-atlas mixed-format adoption, field generation,
encoder auto-detection, automatic upload or official contour/AA/anchor parity.
Pattern layers reject a selected SDF explicitly; unused fields in a mixed catalog are allowed. Dedicated software-Vulkan checks
cover actual imported SDF icons, feature tint/opacity, subregions, rotation/DPI,
collision and real consuming atlas-use retirement; they are not comprehensive
MapLibre visual-equivalence or hardware/Browser/AOT proof.

## Padding-bounded SDF halos

The three-argument MapSpriteSdfEncoding overload adds caller-verified minimum
outward padding in source texels. The two-argument constructor still declares
zero padding, so existing preparations cannot silently grow a halo. Positive
padding must be finite, smaller than contour*range, and no larger than half the
sprite's smaller dimension. These checks bound an explicit declaration; they do
not inspect GPU pixels or prove that a caller supplied truthful encoder padding.

WithSdfHalo clones an all-SDF point style, shares immutable sources, copies the
icon-charge table and reserves both halo/fill geometry. Its width argument uses
the existing label stroke convention: twice the outward logical radius. The
importer converts icon-halo-width accordingly. Feature/camera color and width,
shared icon opacity, point-scale compensation and pixelRatio conversion apply.
For every selected field, whole-record preflight rejects expansion beyond the
declared source padding or encoded contour capacity before any canvas commands.
The halo is drawn using a lowered distance contour, then the original fill mask;
no path-stroke substitute or implicit source-format conversion is used.

Placement and visibility conservatively include the halo. Submission pins/stop
contracts do not change. Straight-edge reference-independent Vulkan readback
checks halo-only/fill/outside pixels with declared padded test data at rotations
0/90 and DPI1/2. Encoder calibration, exact corner/AA/reference rasterization,
translucent halo+fill group-opacity semantics and official blur calibration remain incomplete; this is
not comprehensive MapLibre visual parity.

## Outward SDF halo fades

WithSdfHaloBlur clones an explicitly prepared SDF halo style. Its logical-pixel
fade expression must produce finite numeric values in[0,512]; point-scale and
pixelRatio conversions happen before recording. Preflight checks the full sum
of outward radius plus fade against declared source padding and encoded range.
Collision/visibility margins include the entire fade, and the existing two-pass
geometry charges remain in force. Bitmap/vector icon blur still rejects.

The native distance-field node now carries a bounded source-texel Feather
half-width. The original factory overloads keep feather0. Both paint shader
paths preserve native antialiasing when it is wider; typed draw pages bit-pack
the feather through an existing reserved slot, without changing payload sizes.
Map halos lower the contour by radius+fade/2 and set feather=fade/2, producing
an outward linear fade: opaque at the halo boundary, zero at radius+fade. Fill
keeps its original unfeathered contour. No Gaussian/offscreen image filter,
texture allocation, upload, IO or new resource owner is introduced in Record.

Software-Vulkan tests verify actual imported feature fades, partial red pixels
(including DPI-dependent pixel-center sampling), unchanged fill and outside
black at rotation0/90,DPI1/2. This is not official MapLibre gamma/corner/transition
or translucent group-opacity parity. Caller-verified source padding remains
mandatory; blur never silently clamps requests that exceed it.

## Initial affine icon/text fitting

WithIconTextFit and paired importer settings fit ordinary prepared vector icons
or plain color sprite rectangles around the centered prepared text layout box.
Modes width/height/both replace fitted dimensions with text size plus literal
padding; unfitted axes retain intrinsic scaled icon size and stay centered.
Padding is top/right/bottom/left logical pixels, each[0,512], applied only on fit
axes. Output dimensions are positive and at most65536; finite nondegenerate
transforms are preflighted before recording. No text reshaping occurs.

This path rejects icon offsets, rotation/screen translation, noncentral icon
anchors and icon halos/blur. Explicit-profile halo-free alpha SDF is supported.
Fixed and bounded variable text anchors/offsets are supported. Ordinary images use
affine scaling; explicit stretch metadata preserves fixed borders and internal fixed regions. Dynamic icon/
text size remains supported within existing bounds. Optional missing text leaves
its intrinsic icon; missing optional icons leave text, with no invented fit box.
Existing collision/edge tests use the fitted geometry. Conservative visibility
includes padding, and two-member charges gain an additional fitting reservation.

Fitted bitmap commands borrow exactly the same atlas sources and must remain
inside live atlas/catalog-use pins until consuming GPU completion. There are no
new textures, uploads, IO or owners. Software-Vulkan tests check source subregion,
alpha, padding, text overlay and collision at DPI1/2. Official anchor/size/fit
semantics, full stretch/SDF behavior and hardware/Browser/AOT parity remain unfinished.


## Camera-controlled affine fitting

WithIconTextFitExpressions and imported fit settings accept bounded camera-only
mode/padding expressions; feature dependencies are rejected, matching the pinned
style-spec data-constant zoom declarations. Padding interpolates as four numbers
in[0,512], mode evaluates to none/width/height/both. Even inactive fit mode validates
its configured padding during preflight. Literal WithIconTextFit resets expressions.
The resolved padding controls visibility margin; one literal style snapshot per
render pass reaches the paired symbol recorder. Preflight resolves the same mode
and bounds before any canvas writes. Resource pins/submission retirement remain
unchanged. Existing affine fitting restrictions still apply to every possible
expression branch, even one whose current mode is none. No global-state/static
property typing or official full-layout parity is claimed.


## Fixed text anchors and local offsets in affine fitting

Fitting now accepts all nine fixed text anchors and existing local text offsets
(literal or feature/camera expressions, including radial offsets). Fitted axes
follow the actual text layout origin after PointOffset and text scale; asymmetric
padding is outside that box. Unfitted icon axes remain intrinsic and centered on
the point. The original text snapshot is neither reshaped nor moved by fitting.
Icon anchor must remain centered with no icon offset; both members remain
unrotated without screen translation. Bounded text variable-anchor retries also
refit the icon per candidate. Icon halo/blur restrictions remain. Existing text offset preflight,
visibility bounds and GPU lifetime contracts are reused. Real atlas GPU checks
include a top-left text anchor plus em offset at DPI1/2; official renderer parity
is not established.


## Variable-anchor fitting and atomic placement

At each of at most nine prepared text anchor/offset candidates, fitting uses that
candidate's actual text origin and derives an independent icon placement. Test
both members against existing accepted boxes and edges before writing either;
rejected candidates publish neither boxes nor commands. Prefer any complete pair
before single-member optional fallback. If no pair fits, prefer the first allowed
text fallback, otherwise the first allowed icon fallback; record at most once.
Missing text still uses the intrinsic optional icon route, with no fitted text box.
Preflight validates all fitted transforms, and existing paired candidate/CPU
reservations account for every attempt before recording. Fixed icon anchors,
rotation and icon-halo/blur restrictions and resource pin/retirement/stop
contracts remain unchanged. Vulkan readback covers a blocked initial pair followed
by a successful fitted alternative, not official renderer placement parity.


## Explicit color sprite stretching

Sorted disjoint source-texel stretch intervals produce at most1024 clipped
placements of the original immutable raster rectangle per candidate. Nonstretch border widths
are converted by pixelRatio and scaled by icon-size; center intervals receive the
remaining fitted extent. An undeclared axis scales affinely. Reject target sizes
not exceeding fixed borders and any degenerate slice transform during preflight;
there is no silent border compression. Icon halos/blur and icon offsets/rotation remain unsupported for fitting.

Each placement borrows the same geometry/image/atlas source and adds a hard
half-open output-space ownership clip captured before its local transform. No CPU pixel copies, uploads,
views, samplers, allocations with disposal obligations or independent owners are
created. Collision/edge tests use slice bounds. CPU recording accounting includes
the actual bounded image/clip count per candidate and base preflight work even
for empty feature paths. Catalog-use pins must cover every slice through confirmed
GPU completion; existing stop/drain and failure-retention contracts are unchanged.

A real nearest-sampled ratio2 atlas test checks nine-band colors, opacity/source
alpha, border widths and outside pixels at DPI1/2 and icon-size1/2. Arbitrary
fractional seam behavior, linear filtering and official MapLibre content/stretch
layout equivalence remain unverified; no comprehensive nine-patch claim is made.


## Multi-band fitting and shared output endpoints

Accept up to256 sorted disjoint intervals per axis from immutable metadata, with
at most513 source slices on one axis and a hard1024 Cartesian patch cap per
candidate. Preserve fixed-region size at icon scale and allocate remaining target
extent proportionally across stretch lengths. Reject nonpositive remaining extent,
collapsed float scales or over-cap products in whole-record preflight. Account
65536 bytes per feature/candidate before allocating slice arrays, even without
source paths, then scale recording charges by actual patch count. No unbounded
candidate expansion, new graphics resources, uploads or disposal paths exist.

Store shared axis destination endpoints and derive output rectangles from them.
Capture ownership in output space before the piece transform, not by independently
transforming source clip bounds. Use these rectangles for collision bounds too.
Original geometry, image paint, atlas source and submission pins are still shared;
stop/drain/unknown completion retains all original resource contracts. Real Vulkan
readback includes multiple bands and internal alpha samples at DPI1/1.5/2 under
nearest filtering. This does not prove arbitrary filtering/seam or official content,
SDF and layout parity.


## Content-aware frame fitting

MapLibreSpriteEntry.Content is the designated interior text rectangle, not a source
pixel crop. On fitted axes, map this interior to prepared text bounds plus padding
and keep all outer source pixels. Ordinary images scale affinely; stretch images
solve from fixed/stretch lengths inside content, preserving all fixed regions.
Use the mapped source prefix to position the expanded frame. Axes not fitted keep
the whole intrinsic icon extent and original centered placement. Reject impossible
fixed-only content sizing and oversized/nonfinite whole frames before writes.

Cache expansion metadata during sprite/style preparation. Demand margin includes
potential frame decoration, using the existing whole-frame output cap. Rendering
uses the same immutable image/geometry/atlas views and existing output ownership
clips; no pixel copy, IO, upload, font work or new disposal obligation occurs.
Resource pins must cover the complete expanded frame through confirmed GPU
completion. Existing candidate/patch/recording budgets and stop/drain behavior hold.

Real nearest-sampled readback includes content insets at DPI1/1.5/2, icon sizes1/2
and opacity1/0.5 with retained outer colors and source alpha. Content/stretch sizing
against the official renderer, broad filtering, SDF and platform parity remain
unverified; this is not a complete style-spec claim.


## Halo-free alpha-SDF fitting

Explicit-profile alpha-SDF icons participate in affine and piecewise text fitting,
including content boxes. Keep raw linear storage, verified distance range/contour,
explicit field admission and native field reconstruction; never reinterpret
encoded field alpha as image opacity or infer encoder values from sdf=true.
Original field geometry/atlas references and tint/opacity remain shared. Icon
halo/blur fitting is rejected, so local anisotropic transforms do not silently
change outward halo/padding semantics. Rotation/icon-offset limitations remain.

No shader or graphics ownership changes occur. Existing preflight capacity,
candidate/CPU/patch bounds, content visibility, source ownership clips and confirmed
submission retirement cover fitted fields just like prepared color sprites. Atlas
pins must remain live until all consuming field-mask work completes; stop/drain
and unknown completion retention are unchanged. New actual Vulkan checks use a
verified analytic RGB0/alpha field with affine and content/stretch fits, three DPI
scales and two opacities, retaining resource fences. These checks do not prove
arbitrary field generators, detailed antialiasing/gamma, halo fitting or official
MapLibre/platform parity.


## Mixed prepared color and field catalogs

Keep each sprite's own Image2D/view/profile. A namespaced catalog may combine color
and explicit SDF resources acquired from separate owners; selecting one preserves
its encoding, alpha and sampler behavior. SDF tint applies only to masks, never to
sampled bitmap RGB. Mixed halo/blur styles require at least one encoded field. Selected bitmap
entries skip the halo pass and its collision margin; selected fields retain
strict padding validation and native halo/blur reconstruction. Caller-supplied
color/opacity results retain strict preflight validation.

Pattern catalogs may contain unused fields if at least one ordinary color sprite
exists. Resolve the selected entry before any commands: color repeats normally,
encoded SDF selection throws, never reinterprets alpha distance as color opacity.
SDF-only pattern preparation remains unsupported. No owner is adopted or released
by a style. Existing catalog acquisition pins every distinct participating owner,
attaches each once to the consuming submission, and retires only after confirmed
completion; stop/drain/unknown failure retention are unchanged.

Actual Vulkan checks combine an sRGB color texture and a separate raw SDF texture
under one catalog use, including untinted bitmap alpha, tinted field opacity and
background pattern selection at three DPI scales. This does not establish mixed
views over one physical atlas, upload automation or official parity. Extended
readbacks cover field halos/blur without duplicating half-alpha bitmap draws.
Halo/fill alpha remains independent rather than verified group-opacity parity.

## Composed vector sources with shared prepared images

Use `MapLibreSourceComposition.ParseStyleWithRasterIcons` (also available through
`MapCompositeTileSet.Composition`) to compile the existing source-qualified style
with a global prepared color/SDF catalog and optional text catalogs keyed by the
original style layer ids. Only source-layer identities are qualified; image names,
text catalog ids and interleaved painter order remain unchanged. Background/fill
patterns, mixed point icons and paired fitted text retain the single-source
preparation contracts. Legacy `ParseStyle` still accepts vector snapshots.

Acquire the catalog use outside recording and retain it through the one actual
submission consuming all source passes. Source composition does not acquire,
adopt, upload or dispose an atlas, and it does not multiply pins per source.
Cancellation of style preparation transfers no ownership: caller-owned catalogs
and already-acquired uses remain the caller's responsibility. Preparation checks
cancellation before rewriting, between bounded source/layer entries and before
returning the compiled style; this is not interruptible network acquisition or a
new render-time cancellation mechanism. Existing unknown/pending submission pin
retention, confirmed retirement and stop/drain ordering are unchanged.
