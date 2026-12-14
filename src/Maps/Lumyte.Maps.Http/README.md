# Lumyte.Maps.Http

明示登録した有限のHTTP(S)タイルをResourcesへ接続する、BCL HttpClient adapter。
公開配信元への自動接続、料金の発生するサービス、ディスクcacheはない。
MVT decoderはLumyte.Maps.Mvtの既存実装をそのまま使う。

    // scope/endpointsは信頼したアプリ設定から作る。属性からURLを開かない。
    var tile = new MapTileId(0, 0, 0);
    var scope = new Uri("http://127.0.0.1:8080/tiles/");
    var profile = new MapTileLoadProfile("local-http");
    var policy = new HttpMvtPolicy(scope, accessPartition: "public-fixture");
    var registration = new HttpMvtRegistration("fixture", "v1", profile, policy,
        new Dictionary<MapTileId, Uri> { [tile] = new(scope, "0/0/0.pbf") });
    await using var source = new HttpMvtSource(registration);
    var stage = new MvtResourceStage(registration.Mvt);
    // source/stageを同じResourceManagerへ渡し、registration.GetKey(tile)を取得する。
    // managerとsessionを先に停止・解放し、その後sourceを解放する。

## identityと所有

- dataset/version、profile、全endpoint、HTTP policy、非秘密のaccess partitionがkey identityを作る。
  正規化XYZの重複を拒否し、stageは**同じregistration instance**のsnapshotだけを受け入れる。
- 認証が内容を変える場合は、権限集合を表す非秘密partitionを必ず分ける。
  token・token hashをpartitionやURL、dataset、versionへ入れない。credentialはAuthorization headerのみ。
  partitionが権限を正しく分けることはホストの責務で、権限が変わる場合は別registrationを作る。
- sourceがprivate immutable byte配列を保持し、snapshotはコピーせず借りる。revisionは受理した**展開後bytes**のSHA256。
  replacement後も旧snapshotのbytes/revisionは変わらない。snapshot解放まで旧bufferも容量を占める。
- MvtのBoundedMvtRegistration.CreateSnapshotは信頼したadapter境界。渡したmemoryを不変に保つ責任は呼出側にある。
  ReadOnlyMemory自体が任意の呼出側storageを不変にするものではない。decoder改変やMvt→Http依存はない。

## cache・容量・停止

GetRevisionAsyncとOpenSnapshotAsyncは同じ同期cacheを使う。Resourcesの構築前/後revision照会は、
通常freshness中は追加通信をしない。freshness終了後はETag付きconditional GET。304はpositive cacheと
送ったvalidatorがあり、返ったETagが同じ（または省略）で最終representation URIも一致する場合だけ受理する。偽revisionは作らない。
404はnegative TTL中null revision、snapshotはFileNotFound。401/403はauthorization fatalでretryしない。

- explicit endpoint数、positive/negative metadata数はMaxEntries以下。URI長2048、identity文字列長、ETag長1024も制限する。
- MaxResidentBytesはcacheと旧snapshotの**配列capacity全体**、受信buffer cap+1、展開workspace予約を含む。
  gzip/br decoderとstream scratch用に各処理で32 MiB + 8 KiBを保守的に予約する。
  小さいpayloadでも約32 MiB以上のtransport予算が必要。ネットワーク/TLSランタイム全体や
  Resourcesの出力cache、session、rendererを含むprocess全体の上限ではない。
- HTTP source全体を直列化して同一tileの競合・二重downloadを防ぐ。MaxInFlightは実行+待機の受付上限で、
  満杯は即時capacity error（無限queueではない）。parallel throughputの最適化は未実装。
- freshness中のcacheにもsnapshot pinを課す。容量不足は古い非pin cacheを退避し、なお不足なら取得前に拒否する。
- ResponseHeadersReadでcounted wire/expanded読み取りを行う。Content-Lengthの事前検査に加え実読取りを数え、
  不明/偽length、cap+1、gzip/br展開超過を拒否する。多重/未知encodingと未知media typeは受理しない。
  media typeとcontent-codingはHTTPの規則どおりOrdinalIgnoreCaseで照合し、GZip/BRも同じ展開器へ接続する。
  wireはContent-Encoding展開前のHTTP entity bodyであり、TLS/chunk framing/headerを含むTCP byte数ではない。
  owned handlerのresponse header上限は16 KiB。HTTP framingより後の余剰TCP bytesをentity bodyとは数えない。
- injected TimeProviderがtotal deadlineとRetry-After（delta/date）を支配する。retryは429/500/502/503/504だけ、
  有限回。過大/不正Retry-Afterは即時拒否。接続・headers・body・retry待ちを同じdeadlineに含める。
- caller cancellationとsource disposalは待機/読取り/retry待ちへ伝える。source disposalは全admitted処理の終端を回収。
  sessionが共有ResourcesのRetain待機を取り消しても共有構築そのものを中断する保証は追加しない。

## handlerと配信条件

owned native SocketsHttpHandlerはautomatic redirects/decompression/cookies/ambient proxyを無効にする。
MaxResponseDrainSize=0で、拒否・redirect・retryの未読bodyをDispose後にhandlerが非同期drainする経路も無効にする。
未読bodyはconnectionを閉じ、sourceのdeadline/容量/停止台帳の外に読取りを残さない。
manual redirectは有限回で、同じscheme/authority/portとdirectory scope内のみ。別originへのAuthorization転送はない
（別origin自体を拒否する）。URL userinfo/query/fragmentとpercent-encoded path/backslashを拒否する。
BorrowTrustedClientはredirect/decompression/cookies/response draining/credential自動挿入無効、default headerなし、取消を順守するhandlerの
**検証不能なtrusted handler contract**を明示承認した場合だけ使える。借用clientの所有権は移らない。

strict transportはBrowser fetchでは保証できないため**Browserでは明示的に未対応として拒否**する。
M1のportable memory経路とBrowser HTTPを混同しない。Browser向け配信には別途CORS、fetchのredirect/encoding、
認証の設計と検証が必要。アプリはデータの帰属表示（OSMならOpenStreetMap contributors等）、配信元の利用条件、
取得頻度と認可を確認する。loopback fixtureはOSMデータを使わず、外部利用条件を代行しない。

## 検証

dotnet test tests/Maps/Lumyte.Maps.Tests。scripted handlerと実loopback TCP fixtureのみを利用し、
外部公開サーバーに依存しない。200/304/404/401/429/selected5xx、conditional ETag、redirect/auth、
body framing/length、gzip/br cap、deadline/cancel/stop、旧snapshot寿命、Resourcesの実decodeを検査する。

review回帰試験はkeep-aliveの未読bodyをbarrierで保留し、redirect/retry/rejectionの終端後に
connectionが閉じ、停止後に遅延bodyを書き込む対象が残らないことをsocket側のcounterで検査する。
1秒のfixture cleanup deadlineは機能の終端条件であり、性能測定値・合否指標の公表ではない。

## TileJSONから既存Sessionへ接続

取得済みstyleの1ソースをMapLibreVectorSource.Parseで選択し、
ResolveAsync(loader)でinline/URLのTileJSONを準備する。Record内で取得しない。
MapLibreHttpTileSet.Create(manifest, datasetId, version, profile, finiteCandidates,
fallbackAttribution)は範囲外候補を除外し、有限の登録とMapTileSetを同時に作る。

- tiles.RegistrationをHttpMvtSourceとMvtResourceStageの両方へ渡す。
- MapLibreStyle.Parseにはtiles.SchemaIdと同じschemaを渡す。
- 固定集合MapSessionにはtilesとtiles.TileIdsを渡す。既存sessionのslot/CPU制限は緩和しない。
  単一zoom制約も既存どおり。全件が範囲外なら空集合となる。
- manifestにattributionがなければアプリの明示fallbackが必須。
- TileIdsは正規化・安定順序のread-only copy。GetKeyは未登録tileを拒否する。
- TileSetはnetwork/managerを所有しない。session→manager→HTTP sourceの順で停止・解放する。
- 空間的な無限tile demand・自動再登録・複数ソースの描画統合はこのAPIの対象外。

## 複数ソースの取得・デコード

HttpMvtSourceGroup(registrations, maxResidentBytes, maxInFlight)は最大16の有限登録を
1つのIResourceSourceへまとめる。ResourceManagerにはgroupと[group.Stage]を渡す。
各sourceのnative HTTP制限とcache identityは維持し、同じXYZ／source-layer名でも
dataset/route/policyが異なる内容を混同しない。明示した集約予算は各policy上限の合計以上が必須、
登録tile総数は4096以下。重複resource identityを作成前に拒否する。

groupは各HTTP sourceを所有し、DisposeAsyncで全sourceを停止して終端を回収する。
managerと利用sessionを先に解放する。現在のgroupはnative公開配信向けで、
認証header・borrowed client注入を持たない。styleの複数sourceレイヤーを1枚へ描画する
painter統合には以下のcomposite graphと対応style準備を利用する。
この取得group単体は表示を開始しない。

## 複数ソースを1つのSessionへ合成

1. 各MapLibreHttpTileSetを準備し、style source IDをkeyにした辞書を作る。
2. MapCompositeTileSet.Createへ辞書・有限candidate・集約profile・全sourceのattributionを渡す。
   各candidateをcoverageに含むsourceは同じXYZを登録する。範囲外sourceは取得せず空入力とする。最大256candidate／16source。
3. group.Stageの代わりにcomposite.CreateStage(group.Stage)をmanagerへ登録する。
4. composite.Composition.ParseStyleで同じsource IDを持つstyleを準備する。
   prepared bitmap／SDF画像やpatternを使う場合はParseStyleWithRasterIconsへ
   catalog-use.Spritesと元のstyle layer IDで引いたtext catalogを渡す。
   source namespaceはimage名・text catalog IDを書き換えない。
   atlas-useは全sourceの描画を含む実submissionの完了まで保持する。
5. 既存MapSessionへcomposite、準備style、composite.TileIdsを渡す。

sourceの取得・デコードはResourcesのresident依存として追跡する。片方が失敗すれば
合成全体が失敗し、片方だけの描画データは採用しない。集約profileには各sourceの
decoded/peak/feature/vertex最大値の合計に加え、wrapper8Mi／scratch64Ki以上が必要。
sessionのresident予算もこの集約profile以上にする。停止順はsession→manager→group。
metadataで既知のzoom／地理範囲外は空入力になるが、範囲内の未登録tileやHTTP404は失敗のまま。
明示的ancestor overzoom以外の一般的なresamplingやviewportでの再登録は未対応。

### 明示的なsource overzoom

MapCompositeTileSet.CreateのmaxOverzoom:1..8で、source.MaxZoomより深いcandidateに
登録済み祖先tileを使い、子tile座標へ図形を変換できる（default0は無効）。
同じ親を使う兄弟candidateはResourcesの依存・HTTP cacheを共有する。
sourceのMinZoomより浅いtileの統合や、祖先の自動登録は行わない。

有効時のprofileは従来の合計予算に加え、各sourceのprojection上限
1024 +4096*128 +MaxFeatures*256 +MaxVertices*136 bytes（peakにはさらに4096）を
予約する。上限が大きいsource profileでは必要予算も大きくなるため、
実データに合う有限feature/vertex上限を指定する。容量不足は通信前に拒否する。
祖先の地理coverage判定は保守的で、境界seam/GPU画素一致は未検証。

## Bounded style URL acquisition

`HttpMapLibreStyleLoader` acquires a version8 style outside `Record`. Its copied
`MapLibreStyleDocument` retains `Json`, the original scoped `Uri` and copied
`VectorSourceIds`. `SelectVectorSource(id)` prepares existing inline/TileJSON
metadata; `SelectSprites(pixelRatio)` prepares scoped1x/2x sprite declarations.
Selection makes no HTTP requests. Use the existing TileJSON/sprite loaders and
caller-owned prepared catalogs explicitly, then compile `document.Json` with
`MapLibreStyle` or a matching `MapLibreSourceComposition`. The snapshot remains
usable after loader/response disposal. Unsupported source types remain in the
original JSON; structural acquisition does not promise their rendering support.

The native loader shares the counted transport core with `HttpTileJsonLoader`:
no redirects, retries, decompression, cookies, proxy, response draining or hidden
cache. Borrowed clients require the same explicit unverified handler contract and
empty default headers. Browser fetch cannot provide these native controls and
is rejected. TileJSON's262144-byte limit is unchanged. Style bodies default to
512KiB, at most4MiB, and must fit both wire/expanded policy limits and a16x
`(maxStyleBytes + 1) * MaxInFlight` active buffer/parse scratch reservation.
An explicit larger policy/admission budget is required for larger styles.
Returned immutable snapshots are caller-owned retained memory, not an internal
cache; separate loaders do not share a global aggregate budget. These limits do
not claim process-wide networking/TLS/GC memory bounds.

Style structure is limited to depth32/4Mi characters,64 top-level properties,
256 sources,4096 layers,256-character source/layer identities, and64 properties
per source/layer entry. Duplicate root/source/layer keys and duplicate identities
reject. Full rendering/property compatibility is checked by the later importer,
not by successful download. Resource selection enforces the original policy scope
before any later request. Cancellation/deadline covers body read and metadata
parse; bounded synchronous JSON parsing checks cancellation at cooperative entry
boundaries rather than claiming immediate parser interruption. Stop rejects new
admission, cancels active work and waits for every admitted response/body/parser
to release, even when a borrowed test stream ignores cancellation. No font/glyph
fetch, GPU upload, resource owner transfer or complete map materialization occurs.

## Finite selected vector metadata batches

`document.ResolveVectorSourcesAsync(tileJsonLoader, selectedIds,
maxRetainedMetadataBytes, cancellationToken)` resolves one to16 explicit unique
vector sources outside recording. All ids, inline descriptors and remote manifest
URIs are checked before the first request, including both the document scope and
the supplied loader's manifest scope. Inline metadata performs no HTTP. Remote
metadata is fetched sequentially through the borrowed loader's existing finite
admission/deadline/stop contract. The same normalized remote URI is fetched once
per operation; this is operation-local snapshot reuse, not a persistent cache or
an implicit retry. Different URIs remain distinct even with identical JSON.

`MapLibreResolvedVectorSources.SourceIds` preserves copied selected order;
`Manifests` is immutable and keeps original source identities. An exception or stop
returns no partial result and never disposes the caller's loader. Already-issued
GETs are not rolled back. A remote manifest cannot widen the original document
scope by using a broader loader: every returned tile template is checked again
against the style document policy before publication. Subsequent tile-set/source
registration, finite tile demand, sprite acquisition and uploads remain explicit.

`MapLibreTileJson.RetainedMetadataBytes` reports a conservative managed charge for
copied URI/policy/template/attribution/schema data. A batch charges its id/wrapper
metadata and each distinct retained manifest object once, so remote aliases share
one charge. The positive supplied limit constrains returned metadata, not a global
allocation pool or exact GC/RSS/TLS accounting. Transport/parser/selection working
memory remains separately bounded and budgeted; a manifest can be acquired and
then rejected when its charge exceeds the remaining result allowance. No result
or global cache is published in that case, and the loader remains usable.

## Resolved metadata to finite own-session source graphs

Call `resolved.Prepare(bindings, candidates, maxOverzoom, cancellationToken)` with
exact selected source-id keys and immutable `MapLibreVectorSourceBinding` values.
Each binding supplies a distinct nonsecret dataset id/revision, decoder profile
and fallback attribution. Preparation copies bindings, examines at most256 root
identities including duplicates, normalizes/wraps and deduplicates/sorts them, and
creates matching `MapLibreHttpTileSet`/HTTP/decoder registrations for all sources.
It opens no clients and makes no requests. Root zoom must fit the selected union;
known source coverage/zoom exclusions do not become fictitious endpoint routes.

With explicit `maxOverzoom:1..8`, nearest source ancestors needed by selected root
children are registered automatically and shared across siblings. Default0 does
not enable projection. This does not invent ancestor content or register an
unbounded viewport: every leaf route derives from finite root demand, retains
per-source policy entry limits, and the total is at most4096 endpoints.

First call `prepared.CreateCompositeTileSet` with explicit aggregate decode/peak/
geometry budgets and complete attribution; existing composite wrapper/projection
allowances are still required. Then explicitly create the caller-owned source
transport with `prepared.CreateSourceGroup(maxResidentBytes, maxInFlight)`.
`TransportResidentBytes`/`TransportMaxInFlight` expose the minimum sums, not a new
shared global allocation pool. Owner creation starts no HTTP. Use
`tiles.CreateStage(group.Stage)` in the existing manager, prepare the corresponding
style with `tiles.Composition`, and pass `prepared.Candidates` for fixed session
demand. Stop/dispose in order session -> manager -> source group. Preparation
failure/cancellation owns nothing to stop and publishes no partial graph.

The helper does not construct font/sprite uploads, dynamic viewport registrations,
arbitrary resampling, Browser transports or a complete compatible renderer.
Registration/selection metadata and parser scratch remain separately bounded from
transport cache and tile decode/residency budgets. Creating additional groups is
an explicit additional owner/budget, never an implicit shared instance.

## 明示的なglyph rangeの準備と取得

`MapLibreStyleDocument.SelectGlyphs()`は、`glyphs`未指定ならnull、それ以外は元のscopeを
保持する`MapLibreGlyphSource`を返します。対応URL形は末尾`/{fontstack}/{range}.pbf`です。
固定prefixに未知placeholder・percent escape・backslashを認めず、元のorigin/directoryを
検証します。font名は1〜16個、各256文字まで、一意・順序保持で、path separator／comma／
query／fragment／percent／control／不正UTF16などを拒否します。許可されたfont名だけを
1つのpath segmentへpercent encodeするため、空白や日本語font名も使用できます。
汎用`HttpMvtPolicy.Validate(Uri)`のencoded-path拒否は変えていません。

`CreateRequest(fonts, rangeStart)`は明示的な256コードポイント範囲、`Plan(fonts, texts, ...)`
は最大256文字列・合計65536 UTF16 unitsからUnicode scalar単位で必要範囲を抽出します。
重複範囲を除き昇順で返し、surrogate半分を別requestにしません。範囲数は最大256かつpolicy
entry上限内（既定128）、返却metadataは別の明示予算で検査します。空文字列群は空planです。
planは取得・cache・bitmap・font/GPU ownerを作らず、出力後は元のlist／文字列配列と独立します。

`HttpMapLibreGlyphLoader(policy, decodeProfile, maxGlyphBytes)`は生成済みrequestだけを受け、
元のsource scopeとloader scopeの両方を検査します。arbitrary encoded URIは受けません。
counted body capは既定256KiB・最大4MiBで、profile入力上限にも収まる必要があります。
`(body cap+1 + decode reservation) * MaxInFlight`がownerのresident予算内にあることを
構築時に検証し、既存共通readerの保守的なbuffer/scratch guardも維持します。
例えば既定64MiB／4並列policyではdecode reservationを8MiB程度に明示的に制限できます。
各ownerの予算は独立しており、複数ownerと返却snapshotの合計予算はホストが管理してください。

取得はredirect／decompression／retry／cookie／proxy／暗黙cacheなしのnative GETです。
body読取りと既存glyph PBF decoderまでcaller／total deadline／owner stopを連結し、過剰な
同時要求はqueueせず失敗させます。DisposeAsyncは新規受付を止め、未協力の進行中bodyも
終了・response解放するまで待ちます。BorrowTrustedClientは既存と同じ未検証handler契約の
明示承認と空default headersが必要で、borrowed clientは解放しません。
返却CPU bitmap／metricsはresponseと独立しますが、atlas upload／SDF encoding profile／
文字整形／MapSession描画への自動接続はまだありません。Browserのstrict transportは非対応です。

Finite glyph preparation:
HttpMapLibreGlyphLoader.LoadPlanAsync(plan, maxPreparedBytes, token) acquires
unique Unicode ranges in plan order, sequentially. It validates every request
scope before IO and reserves one full decode allocation beside retained prior
ranges. Transport limits are independently enforced by the existing reader.
The immutable result charges plan/container/range memory and owns no HTTP/GPU
resources; callers account its lifetime separately after return. Failures,
cancellation or owner stop return no partial batch. This is not a shared cache,
parallel scheduler, font shaper or atlas uploader.

MapLibreGlyphCache is an explicit host-managed CPU snapshot cache, not an HTTP
cache. Store only after the host authorizes retention (including response
Cache-Control/authentication rules). Exact absolute URI including query,
font stack and Unicode range identify entries. Current transport policy must
still be validated before consuming cached content; the cache grants no scope.
Entry count and conservative retained bytes are capped; least-recently-used
entries are evicted, and monotonic fixed expiration is not extended by hits.
Oversized replacement returns false without evicting current entries.
Dispose clears cache references, not borrowed immutable snapshots; the host
continues accounting those outstanding references separately. No network,
revalidation, coalescing, disk persistence or GPU upload occurs in this cache.

LoadPlanAsync(plan, budget, cache, token) can explicitly borrow an authorized CPU
cache for exact hits. Every request is scope-validated before any lookup; stale
or absent entries take the original strict HTTP path. Misses are NOT inserted
automatically, so response retention authorization remains with the host.
Hits still charge batch-held range memory; misses reserve decoder scratch.
MapLibreGlyphBatch.PrepareAtlas accounts the batch beside the entire existing
atlas preparation budget and requires an explicit verified SDF encoding.
It retains existing atlas limits (one font stack, at most16 ranges) and does
not allocate/upload GPU resources.

OpenFreeMapの明示opt-in接続と帰属表示を含むUI例は
[地図サンプル](../../../samples/Lumyte.Maps.Sample/README.md#openfreemapの実地図を表示する明示opt-in)を参照してください。
HTTP sourceは `Lumyte.Maps/1.0` のUser-Agentを送信します。
OpenMapTilesのbase geometryを読む場合はregistrationに `MvtSchema.OpenMapTilesBaseGeometry` を明示します。
