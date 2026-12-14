# 容量制限付きのローカルMVT入力

非圧縮のMVT 2を容量検査付きで読み込みます。MapLibreの任意の`source-layer`に対応するため、非空のレイヤー名とfeature自身のPoint／LineString／Polygon型を保持します。名前から形状型を決めつけず、未知レイヤー名や同一layer内の形状型混在だけを理由に拒否しません。従来の`MvtDecoder.SchemaId`は既存アプリ向けの既定スキーマ識別子として維持しますが、decoderによるOSMタグの意味解釈やスキーマ推測を表しません。アプリ側でtile setとstyleのスキーマ一致を管理してください。OSM XML/PBFの変換やスタイル適用はdecoderの責務ではありません。点は正のcountを持つMoveToだけを受け付け、符号付き差分、重複点、余白座標を保持します。LineTo／ClosePath、空形状、切れたbatch、座標overflowは拒否し、頂点数・確保前予算は線・面と共通です。属性はprotobufのスカラー型を保持し、意味の暗黙変換は行いません。レイヤーの省略を許可します。extentを省略した場合だけMVTの既定値を使い、指定された正のuint32値はそのまま保持します。

## 既存ライブラリとアプリ側の責務

protobufのwire読み取りにはApache-2.0ライセンスのNuGetパッケージ`protobuf-net.Core 3.4.40`を使用します。`ProtoBuf.ProtoReader.State.Create(ReadOnlyMemory<byte>, model: null)`、field header、primitive、`SkipField`、subitem、`ReadBytes(Span<byte>, out int)`だけを使い、手書きのvarint・長さ・fixed・skip処理やタイル全体のSerializer／動的モデルは持ちません。符号付きprotobuf値の変換もライブラリに委譲し、MVT形状commandのZigZag差分と累積座標はアプリ側で処理します。

bertt/mapbox-vector-tile-csの`ecefc028181e0197aca77b2d7ac2ea278f55cbbf`（`src/VectorTileParser.cs`）とNetTopologySuite.IO.VectorTilesの`16c930fc14f2ba912111684310d9da25370f759d`（`MapboxTileReader.Read`）で調査した公開入口は、アプリの容量検査前にタイル全体をデシリアライズします。このためwireは既存ライブラリに任せつつ、確保前の数え上げ・容量検査・厳密UTF-8・必須field・wire型・スキーマ・形状検証は本decoderが担当します。汎用ライブラリ全体が不適切という判断ではありません。

`StartSubItem`は宣言長を直ちに入力境界と照合せず、primitiveやheader読み取りもsubitem境界を越える場合があります。メッセージは走査後に必ず`EndSubItem`で終端を検証し、検証済み範囲のmemory viewだけを次段へ渡します。packed値も`EndSubItem`で検証します。アプリの構造はtile→layer→feature/valueの浅い固定階層に限定し、未知fieldは再帰せずskipし、groupは未知fieldでも拒否します。uint32はuint64読み取り後の範囲検査で切捨てを防ぎます。形式エラーは公開APIで`InvalidDataException`に統一します。

公開入力は`ReadOnlySpan<byte>`から`ReadOnlyMemory<byte>`に変更しました。`byte[]`用の明示overloadもあり曖昧さはありません。既存の所有メモリ／配列を渡し、呼出中は変更しないでください。Spanだけを持つ呼出元は所有メモリの取得方法を変更する必要があります。decoder内部で入力全体を`ToArray`しません。

Coreのreader APIに対する独立したNativeAOT probeの成功だけでは、decoder全体のBrowser／NativeAOT互換性の証明にはなりません。使用する入力形式とconsumerでNativeAOTとBrowserを別々に検証してください。異なるruntimeのメモリ配置を保証するものでもありません。

## 登録方法

不変のデータ集合・内容版、制限profile、明示的なタイルとファイルの対応表から`LocalMvtRegistration`を一つ生成します。同じインスタンスを`LocalMvtSource`と`MvtResourceStage`へ渡し、通常の`ResourceManager`へsourceとstageを登録します。`GetKey`はXYZを正規化し、profile全体のSHA256を`ResourceId`とdecoder／スキーマのvariantの両方へ含めます。stageはvariantの不一致を拒否します。入力は`ResourceBuildContext.OpenSourceAsync`を通して開き、snapshotのSHA256 revisionを`MapTileContent.SourceRevision`へ引き継ぎます。

## メモリ計上の範囲

decoderはメッセージ木を確保せず借用memoryを走査し、反復フィールド数を数えてから必要な長さの配列を確保します。配列、文字列、ボックス化した値、モデルオブジェクトは確保前に計上を検査し、UTF-8の検証と文字数確認も文字列生成より先に行います。所有する固定長配列を、コピーやpoolを使わず不変配列へ変換します。形状command・タグ配列、レイヤーのキー／値表、文字列、スカラーのボックス化も計上します。作業領域の計上は構築中に返却せず、GC回収に依存しない保守的な累積確保量として制限します。`RetainedBytes`は作業用配列を除外しますが、未使用の辞書文字列・値は保守的に含めます。`PeakBuildBytes`はdecoderの累積計上に入力byte数を加えた値です。固定の256byte枠をdecoder管理情報とローカルsnapshot／streamラッパーへ割り当て、保持するrevision文字列は別途計上します。文字列用scratchは最初の使用前に長さ`min(input.Length, MaxAttributeBytes)`の配列を一度だけ確保し、配列ヘッダーと境界揃えを含む実長を作業領域へ計上して再利用します。単一文字列がscratchを超える場合はライブラリがコピー前に拒否し、全文字列のUTF-8 byte数は別途累積検査します。readerのCreate／再作成ごとに1024byteの保守的な作業予約を事前に累積計上します。これはライブラリ実装のpoolから借りるreader等の管理領域への固定予約であり、実測allocation量や全runtimeでの厳密な内部サイズ保証ではありません。

管理メモリの計上は、64bit CLRの8byte境界、配列ヘッダー24byte、終端を含む文字列基部26byte、境界に揃えたオブジェクトサイズを基準にします。これは所有領域の計上規約であり、process RSS、ランタイムのアロケーター、OSファイルハンドル、非同期基盤、暗号処理、Resourcesの管理情報・cache、rendererの変換領域を含む上限ではありません。周辺領域にはManagerとホストの独立した予算が必要です。Browser/AOTと異なるランタイム配置は未検証です。sourceはファイル長と予約容量を検査してから入力配列を一つだけ確保し、stageはその不変snapshotを借用するため、二つ目の入力コピーを作りません。アプリ側にArrayPoolや可変長コレクションはありません。依存ライブラリのreader poolと初期化・静的cacheのruntime領域はアプリが直接所有・制御する配列ではなく、上記予約とホスト予算の対象です。ゼロallocationを主張するものではありません。

形状検証ではcommandの数と順序、最小頂点数、明示的なClosePath、退化しない輪郭方向、先頭の外周、符号付き座標の累積overflow、タグ、UTF-8、protobufの長さ・wire型、varint overflowを検査します。外周・内周の順序とフラグで複数面のまとまりを保持します。汎用的な位相修復は行わず、自己交差や穴の幾何学的な包含関係は検査しません。試験データは手作りで、第三者のOSMデータを含みません。

## ファイルシステムに依存しないメモリ入力

XYZ IDと`ReadOnlyMemory<byte>`の明示的な辞書から`InMemoryMvtRegistration`を生成し、同じ登録インスタンスで`InMemoryMvtSource`と`MvtResourceStage`を構築します。登録時は、すべてのタイル長、profileの入力制限、配列の管理領域、sourceの予約枠を検査してから入力をコピーします。構築中の呼出側の変更は直列化してください。構築後に元のbufferや辞書を変更してもsnapshotとrevisionは変わりません。snapshotはbacking bufferを公開しない読取り専用streamを返し、登録が所有する非公開byte列を共有します。SHA256 revisionはResourcesを通して`MapTileContent`へ引き継がれます。論理keyが一致していても、異なる登録から来たsnapshotはstageが拒否します。

これは有限の先行読込みsourceであり、ストリーミングやHTTPではありません。登録したbyte列は登録の寿命中アプリが所有し、タイル単位の構築／session予算とは別にホストの先行読込み予算が必要です。欠損タイルは明示的に扱い、ファイルシステム、ネットワーク、暗黙の共通タイルサーバーへ切り替えません。

## transport-neutral bounded snapshot

BoundedMvtRegistrationはHTTP等の信頼したadapter向けの有限ID・profile・owner境界。
同じinstanceをMvtResourceStageへ渡し、CreateSnapshotで不変のprivate ReadOnlyMemoryと
その内容revisionを受理する。input/reservation上限はここでも検査し、stageはaddressのvariant/subresourceと
owner identityを検査する。adapterが元storageを変更しない責任を持つ。local/memory経路のowner検査は維持する。
Mvt assemblyはHttpへ依存しない。

## 追加のカートグラフィlayer

従来のlayerに加え、railways／waterways／boundariesはLineString、landuse／landcover／parks／aerowaysはPolygonとして受理します。道路階層・橋・トンネル等の原始タグを文字列属性へ残すと、`MapStyleRule`で描き分けられます。
decoder variantを更新してcache identityを分離します。任意の第三者MVT schemaやCartoCSSへの互換性を意味しません。[表現とデータ契約](../../../docs/design/map-cartographic-capabilities.md)を参照してください。

## MapLibre glyph PBFのCPU準備

`MapLibreGlyphDecoder.Decode(input, expectedFontStack, rangeStart, profile, token)`は、
明示した1 font stack／256コードポイント範囲の文字画像とmetricsを入力からコピーします。
`MapLibreGlyphRange.Glyphs`は最大256の一意なUnicode scalarを入力順に保持し、欠損文字を
補完しません。font stack／range宣言の完全一致、正しいwire型、required field、重複、
UTF8、符号付きbearing、bitmapの寸法を検証します。画像は3texel borderを含むraw byte列で、
ink幅・高さ各256まで、空白glyphは幅・高さ・bitmap全て0を受理します。advance／bearingは
有限の準備上限4096、入力はprofileと別に4MiB hard capです。

既存protobuf-net.Coreと共通wire adapter／DecodeBudgetを利用します。
profileのMaxFeaturesはglyph数、MaxVerticesはbitmap texel総数、MaxAttributeBytesは
metadataと共通scratch上限、MaxDecodedBytes／MaxReservationBytesPerTileはそれぞれ
累積decoder領域／入力を含む領域を制限します。RetainedBytes／PeakBuildBytesは保守的な
managed領域の課金で、process RSS／protobuf runtimeの全内部領域を保証するものではありません。
入力はDecode中に変更しないでください。完了後は入力を変更・解放してもsnapshotは独立します。
wire scanとglyph処理の境界でtokenを検査し、キャンセル／不正入力は部分結果を返しません。

これはCPU bitmap／metricsの準備だけです。URL選択・有限Unicode demand・取得は別の
Lumyte.Maps.HttpのMapLibreGlyphSource／HttpMapLibreGlyphLoaderが担当します。cache・shaping・
atlas upload・描画への自動接続はまだありません。SDFのrange／contour／sampling profileを推測せず、既存GPU
owner・submission完了・MapSession stop契約を変更しません。

## glyph bitmapの明示的なalpha-distance atlas準備

`MapLibreGlyphAtlas.Prepare(ranges, width, height, encoding, pixelRatio, budget, token)`は、
同一font stackの1〜16個の一意range／最大4096glyphをID昇順でdeterministic shelf配置します。
入力bitmapは変更・保持せず、RGBA8のalphaへコピーしRGBは0、各bitmapの外側に1texelの
clear gutterを設けます。atlasは各辺4〜4096、pixelsとmetadata／JSON／manifest scratchを
含む保守的なPreparationBytesを明示予算で制限します。source rangeの常駐分は別予算です。
容量・配置を大きなpixel配列の確保前に検査し、range／glyph／bitmap row間で停止を検査します。

`Glyphs`はbearing／ink寸法／advanceを元の単位のまま保持し、画像領域にはprotocolの3texel
borderを含みます。blank glyphはadvanceを保持する一方、描画用Manifestには登録しません。
metricsによるbaseline配置・kerning・折返し・文字整形はこのAPIでは行いません。
`pixelRatio`はcallerが指定するtexels/logical pixelであり、文字サイズから推測しません。

Encodingはcallerが検証した`MapSpriteSdfEncoding`が必須です。range／contourを画像から
推測せず、宣言halo paddingもprotocol border3を超えられません。`Pixels`はtightなraw-linear
RGBA8で、alphaに元のdistance値が入ります。base-level bilinear用のgutterであり、任意mipmap／
anisotropy／公式文字rendering互換性の保証ではありません。

GPU転送は依然としてhostの責任です。raw RGBA8 texture/viewへの転送完了を確認した後、既存の
`MapSpriteAtlasOwner.AdoptSdfUploaded(texture, view, sampler, atlas.Manifest, atlas.Encoding)`
で所有し、BeginUse／AttachSubmission／完了確認後Retireを使えます。g65等のGlyphs.Nameが
既存のprepared SDF sprite keyになります。atlas準備はnative資源の所有を取らず、upload失敗の
自動復旧・device recovery・cache・文字runの自動生成は行いません。

Explicit glyph GPU upload
-------------------------
MapLibreGlyphUpload.StartAsync(device, atlas, maxPreparationBytes, token)
submits a row-aligned RGBA8-unorm copy with explicit host/copy/sample barriers.
It returns an operation owning destination, staging, commands and submission.
Use await using even if CompleteAsync is cancelled or fails. CompleteAsync
waits for confirmed completion and transfers the destination exactly once into
MapSpriteAtlasOwner; the original BeginUse/consuming-submission retirement
contract still applies to that returned owner. A cancelled completion wait never
releases in-flight resources. DisposeAsync waits without cancellation; failed
waits retain allocations for explicit retry, not early release. Before ownership
transfer, view/sampler creation failures remain operation-owned for cleanup.
The borrowed device must outlive both operation and atlas owner.

The explicit per-operation charge includes CPU atlas retention, padded CPU copy,
staging bytes, logical destination texels and bookkeeping. It is not driver RSS
or a global concurrent-device budget; the host accounts simultaneous operations,
retained owners and opaque native allocation overhead separately. No upload is
performed by MapSession.Record. Automatic device recovery, response-cache
freshness policy and a managed global upload scheduler remain separate work.

## Bounded GeoJSON line-metric preparation

`GeoJsonLinePreparation.Parse` is an explicit synchronous CPU preparation API,
not an HTTP loader, source registration or general GeoJSON renderer. It accepts
an implicit-WGS84 FeatureCollection containing LineString/MultiLineString only,
two-dimensional positions inside the supported Mercator latitude interval,
unsigned-integer IDs and nonnull scalar properties. Nested properties, explicit
CRS, antimeridian-crossing edges, sub-quantization nonzero edges, degenerate
components and duplicate object keys reject rather than silently losing data.
Adjacent identical positions normalize away. Every component is bounded to
2..1025 input positions.

The result is a single application-named world-tile layer (XYZ0/0/0) with
extent2^30. It is not tiled or clipped; high-zoom precision is consequently
limited. Geometry positions are quantized only after projected source arclength
has been computed. Typed long/ulong/double/bool/string attributes retain their
representation, and output retains no mutable input-buffer references.

`MapTilePath.LineMetrics` is nullable; ordinary decoded MVT has no inferred
whole-source progress. `MapLineMetrics` snapshots strictly increasing fractions,
the total source-component projected length (normalized Mercator world units,
not ground meters), and exposes whether the full0..1 range is covered. Prepared
GeoJSON components cover0..1 independently. Future clipped pieces may retain a
narrower original fraction range; they must not renormalize that range to0..1.
Clipping itself is not implemented by this API.

MapTileLoadProfile limits input, feature/vertex/attribute counts, cumulative
decoded allocation charges and combined input/build reservation. A conservative
16x-input transient DOM charge is checked before JsonDocument parsing; it may
reject input below MaxInputBytes when another capacity is tighter. Charges are
logical conservative accounting, not a runtime RSS guarantee. Cancellation is
checked before/after the bounded DOM parse and throughout preparation. Failure
returns no partial content and starts no native work, I/O or asynchronous task.

MapLibre source orchestration, lineMetrics:true validation, line-progress
expression evaluation, style import, tiling and gradient connection are still
unfinished. This API does not make paint.line-gradient supported.

### Explicit registered GeoJSON source pipeline

The limited world-line preparation can be hosted through
`GeoJsonLineRegistration`, `GeoJsonLineSource`,
`GeoJsonLineResourceStage` and `GeoJsonLineTileSet`. Supply the same exact
registration to source and stage, and explicitly pass `lineMetrics: true`.
The registration preflights input/DOM limits before copying, then owns a private
bounded UTF8 copy. Raw input SHA256, dataset/content policy, profile fingerprint,
layer identity and the versioned decoder/lineMetrics marker partition keys.
Malformed JSON is rejected by the preparation stage, not hidden during admission.

Snapshots expose only full read-only streams, reject new reads after disposal
and allow previously admitted streams to finish over immutable storage. A stage
rejects foreign registration snapshots and mismatched address variants before
preparation. The world-only tile set exposes the exact expected source SHA256
for ordinary Session revision checks, and requires explicit bounded attribution.

The host owns registration/source/manager lifetimes; registration input storage
is not duplicated per snapshot or counted as decoded Session tile storage.
`RetainedInputBytes` reports its conservative input-array charge, not all CLR
metadata or a process RSS guarantee. No worker, source refresh, network access
or automatic cache is started. Existing Session disposal/resource retirement
remain the completion boundary; the borrowed manager must outlive the Session.

This is explicit source orchestration with manually constructed schema-bound
MapStyle passes, not automatic parsing of GeoJSON `sources` declarations,
line-gradient/line-progress style support, general geometry, HTTP loading or
world-source tiling. The world-tile quantization/high-zoom limitations above
still apply.

### Atomic inline GeoJSON style/source binding

`GeoJsonLineStylePreparation.Create` accepts one selected MapLibre v8 source
declaring `type: geojson`, `lineMetrics: true` and an inline line-only
FeatureCollection. It validates the complete source, then returns the coherent
`Registration`, `Tiles` and imported `Style`. Callers no longer synthesize
a fake source-layer or manually copy paint rules. Internally the validated
source lowers to the existing strict layer importer; that private normalized
document is not exposed as an exportable vector style.

Only source fields type/data/lineMetrics/attribution are accepted. URL data,
multiple sources, GeoJSON source-layer, unsupported source options or unsupported
visible layer settings reject rather than fetching or silently dropping behavior.
Source attribution is used when present; otherwise explicit fallback credit is
required. Prepared font/image catalogs are never automatically fetched.
`CreateWithRasterIcons` additionally accepts a prepared borrowed image catalog,
so line-pattern passes and separate line-gradient passes can share the same
validated inline source and finite tile policy without caller-side lowering.
The existing `Create` signature and metric-free resource pipeline are unchanged.
A cancellation-aware catalog snapshot (at most4096 names of1..513 characters)
and conservative per-pass dictionary charges are admitted under the cumulative
preparation budget before the final style is constructed. These CPU charges do
not include borrowed GPU allocations. Keep atlas owners and submission leases
alive through every consuming GPU completion; the bundle never adopts/disposes
them. Include the catalog policy/revision in `contentVersion`: the JSON hash
does not identify external textures. Font catalogs, fetching, uploading and
all-resource orchestration remain separate host responsibilities.
World-line geometry restrictions from the source preparer still apply.

Keys/revisions for raw source data remain independent of paint-only changes.
The immutable style version adds the exact original style-document SHA256 to
the application content policy version. Dataset/profile/layer/source identity
and manifest revision checks remain those of the exact registered source.

Preparation preflights a conservative style DOM/normalization/model/metadata
charge, then validates source geometry under remaining decoded/combined capacity
before exposing a bundle. `PeakPreparationBytes` reports cumulative logical
charges, not CLR RSS or future Session residency. Sharing one MapTileLoadProfile
for both preparation and resource decoding intentionally rejects styles below
the4MiB character limit when a smaller capacity binds. Bounded synchronous JSON
parses are checked for cancellation before/after; object/layer/data loops also
check it. No manager, worker, upload, network task or partial published result is
created by this helper.

This adds limited inline source/style orchestration with the bounded prepared-source
line-gradient connector described below. Source tiling/clipping, HTTP GeoJSON
and comprehensive MapLibre compatibility remain unfinished.


#### Bounded inline line gradients

Validated inline GeoJSON sources with lineMetrics:true may use line-gradient.
The bundle opts into the explicit prepared-source schema/importer and existing
strict source metric preflight; ordinary MVT styles do not gain inferred progress.
Gradient color samples are prepared once, while independent numeric opacity
may vary by feature/camera. Source preparation reserves an additional4MiB of
logical cumulative sampler work/string/boxed-value capacity per declared gradient
before native style construction. Existing shared profile limits can reject a
bundle below document/layer count maxima; no policy is automatically increased.

The connector supports translated/blurred lines, gap/offset side geometry and
legacy numeric opacity functions. Dash combinations still reject explicitly. Original source fractions remain
unchanged, including narrower supplied ranges; data tiling/clipping itself is
still unimplemented. Sampled color curves/nearest-segment joins are approximate,
not official render parity or comprehensive property support.

#### Explicit one-tile source-metric clipping

`GeoJsonLineTilePreparation.Parse` prepares one zoom0..16 XYZ tile from the same
strict inline line-only FeatureCollection. X wraps; invalid Y/unsupported zoom
reject before parsing. Source preparation and output clipping share one cumulative
profile reservation. The output extent is `WorldExtent >> zoom`, so tile-local
vertices keep the world quantization scale rather than silently resampling into
an unrelated fixed MVT extent.

Liang-Barsky cuts interpolate the **original source fractions** at cut endpoints,
retain original total source-component length/IDs/attributes/revision, split
exit/reentry into separate paths, and omit point-only tangencies. Positive-length
pieces that collapse at quantization precision reject rather than quietly
changing coverage. Output is immutable and detached from caller UTF8 bytes;
shared immutable source metadata is conservatively included in retained charges.
Cancellation is checked before preparation and between bounded vertices/features.

This method alone is explicit CPU preparation, not registration or a general
GeoJSON source. The finite policy route below connects it to resource staging;
no automatic HTTP/cache/source discovery is introduced. Tile bounds are inclusive; default buffer is zero;
boundary-aligned paths can appear in both adjacent tiles. An optional nonnegative
tile-coordinate buffer (at most one extent, within signed coordinate capacity)
keeps cut caps outside owner regions without changing the reported extent. The
host must select sufficient buffer for its stroke envelope and preserve exact
owner clipping/order; the zero-buffer default does not guarantee seam-free caps. World-coordinate
quantization and interpolation of fractions on quantized segments remain explicit
precision limits; no arbitrary curved/buffered seam or official parity claim.


#### Finite tiled source registration and atomic style binding

Pass an explicit `GeoJsonLineTilePolicy` using the optional `tilePolicy:` parameter
of `GeoJsonLineRegistration` or `GeoJsonLineStylePreparation.Create`. It snapshots
1..256 unique normalized XYZ IDs at one zoom0..16 and a caller-selected buffer.
Coverage, zoom, buffer and clip-version form a canonical order-independent policy
fingerprint; tile keys additionally contain exact source SHA, dataset/content,
layer/profile and XYZ identity. Null policy preserves the original world-only
keys and decoder. Unknown tiles never fall back to a world tile.

The existing source shares one private immutable input across all addresses;
its stage validates exact registration reference/address/variant before invoking
bounded tile clipping. TileSet supplies exact finite coverage, fixed source zoom
and expected original source revision. A host can feed the same finite universe
to MapSession; existing owner clipping, admission, retirement and completed-stop
contracts remain unchanged. No new workers, manager ownership or native owners.

`RetainedInputBytes` counts only the host input array. `RetainedAddressBytes`
separately reports a conservative host address/dictionary preparation charge,
admitted before input copying under profile decoded/combined limits. These host
charges are not automatically added to each tile's ResourceManager residency.
Style binding reserves address metadata and validates **every** declared clipped
tile cumulatively under the shared preparation budget before exposing a bundle.
There is no aggregate unlimited allowance per tile; a larger finite universe may
exceed the style preparation budget despite fitting the256-address policy cap.

Source decoding currently reparses the full immutable source for each requested
tile under the existing per-tile/concurrency/residency limits; no shared decoded
world cache or HTTP freshness is claimed. The host must choose adequate buffer
for its stroke envelope and configure Session finite-input/residency limits;
policy capacity is not automatic admission of256 resident tiles. Mixed source
zooms, automatic source discovery, general GeoJSON geometry and complete official
buffered join/cap parity remain unfinished.

## 明示的なOpenMapTilesの部分対応

`MvtSchema.OpenMapTilesBaseGeometry` をdecodeまたはlocal/bounded/HTTP registrationに指定すると、
`transportation` の線・面と `building` / `water` の面を、元のレイヤー名のまま読みます。
その他のレイヤーは描画対象外です。外側のwireと属性の読取り・割当ても同じ容量制限へ計上しますが、
対象外featureのgeometryの意味検証はしません。全OpenMapTiles仕様や任意のMapLibre Styleの互換性を意味しません。
対応するtile setとstyleには `MvtDecoder.OpenMapTilesSchemaId` を指定してください。
既定の `MvtSchema.Fixture` は上記の明示的なカートグラフィlayerだけを受理し、未知のlayerを拒否します。OpenMapTilesのlayer名を自動推測しません。
schemaの異なるlocal/bounded/HTTP登録はResourceIdとvariantを共有しません。
