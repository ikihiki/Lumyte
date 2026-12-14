# 地図UIサンプル

## ローカルfixture

既存のlauncherから実行します。

```sh
dotnet run --project samples/Lumyte.Samples -c Release -- --sample maps --backend headless --configuration Release
dotnet run --project samples/Lumyte.Samples -c Release -- --sample maps --backend desktop --configuration Release
```

Headlessは時間と処理を制限したCPU／描画記録のみのアプリ試験で、デコード済みタイルの実際の採用を待ちます。GPU画像を検証したものではありません。Desktopでは同じ公開`IUiApplicationContent`実装を画面へ表示します。ウィンドウのタイトルには、OSMデータを使わない手作り試験であることを示します。公開タイル配信先へは接続しません。一時的な小さなMVTを生成し、停止後にサンプルが所有する一時ディレクトリを削除します。

contentは`MapSession`を所有し、`ResourceManager`を借用します。Initializeで`MapView`を公開し、Advanceで上限内の完了採用を進め、BeginStopで処理を停止します。ホストのGPU使用完了後にRetireAsyncでsessionを返却し、ReleaseAsyncではサービスの所有権をアプリscopeに残します。CPUのみのcontentでも`IUiApplicationGraphicsContent`で復旧を明示的に確認し、旧GPU viewを保持しません。

試験形状には半透明の水域、穴付き建物、道路の縁取りと内側の別passを含みます。M4 の動的 session を使い、ドラッグによるパンとポインター基準のホイールズームに対応します。zoom 0～2 の全21 IDへ同じ小さな手作り MVT のローカルファイルを割り当てます。これは実都市の異なる解像度ではありません。常駐8 slot、先読み2候補で、不要 tile の LRU と Manager の未使用 generation 回収を進めます。HTTP は使いません。Native／Browserの検証範囲と現在の制約は[検証手順](../../tests/Maps/README.md)を参照してください。

Browser サンプルの検証スクリプトは CDP の実マウス入力を DOM へ配送し、40×20 論理 pixel のパンと +0.25 zoom のポインター基準を camera の公開観測値で確認します。これはブラウザーの実イベント経路の検証で、物理マウスや実画面での操作確認とは区別します。

Headless は 512×256 論理 pixel で zoom 2 の16中心を巡回して再訪する固定経路を実行します。各段の可視採用・配送／maintenance 終端を待ち、Manager の実解放を1回以上要求してから停止します。tile の保持 counter が減るだけの成功扱いにはしません。ローカル registration の21 ID／入力ファイルと host 記録の予算は session の CPU tile 予算とは別です。Browser サンプルは M3 の有限集合の互換確認を継続し、現在の Browser cleanup 例外を成功へ読み替えません。

## OpenFreeMapの実地図を表示する（明示opt-in）

```sh
dotnet run --project samples/Lumyte.Samples -c Release -- --sample maps --backend desktop --configuration Release -- --openfreemap --font /path/to/font.ttf
```

起動時に `https://tiles.openfreemap.org/planet` のTileJSONを最大64 KiBまで読み、現在の版付きタイルURLを解決します。通信先は `tiles.openfreemap.org` のHTTPS配下に限定します。東京駅を初期中心とし、zoom 12～14それぞれ中心付近5×5、合計75個の登録済みタイルから画面に必要なものだけを取得します。これは全世界の無制限ストリーミングではありません。登録地域の外は背景になります。ドラッグでパン、ホイールでポインター基準ズームができます。

OpenMapTilesの `water` と `building` の面、`transportation` の線・面だけを明示選択し、元のレイヤー名を保持してLumyteへ接続します。実行サンプルの既定スタイルは、画素を確認した水域の面と道路の線に限定します。建物・道路面の大量塗りは今回の表示確認に含めません。地名・道路名・POI・ラベル配置や、配布されているMapLibreスタイルの完全再現は対象外です。従来の手作りfixture schemaは既定のまま厳密に検証し、この追加schemaとはcache identityを分離します。

フォントは利用者が明示指定します。帰属は画面下部へ表示します（OpenFreeMap / © OpenMapTiles / © OpenStreetMap contributors、<https://www.openstreetmap.org/copyright>）。配信条件は <https://openfreemap.org/tos/> を参照してください。アプリを識別するUser-Agentを送信し、HTTP sourceは直列取得します。ディスク保存、一括オフライン取得、公開サーバーを使う自動CIテストは追加しません。

検証時だけ `--verify` を追加すると、実タイルの可視集合を待ち、通常UIのwheelとpointer leaseでズーム・パンして再び到着を待ち、正常停止します。Desktopでは `--screenshot /path/to/output.png` を併用すると、完了したGPU frameのPNGを保存します。Headlessでも同じ実HTTP・decode・UI入力を確認できますが、画素の検証ではありません。

```sh
dotnet run --project samples/Lumyte.Maps.Sample -c Release -- headless --openfreemap --font /path/to/font.ttf --verify
dotnet run --project samples/Lumyte.Maps.Sample -c Release -- desktop --openfreemap --font /path/to/font.ttf --verify --screenshot /path/to/tokyo.png
```

HTTP sourceの入力cache（128 MiB）、sessionの予約・保持（512 MiB）、記録変換（512 MiB）は別予算です。finite modeでは採用済みタイルを終了まで保持します。ネットワークやTLS、ホストのGPU資源、他のResources資源を含むprocess全体の上限を保証する値ではありません。取得・デコード失敗は `--verify` ではエラーとして報告し、架空の地図を代替表示して成功扱いにはしません。

### 東京駅周辺を MapLibre スタイルで表示

```sh
dotnet run --project samples/Lumyte.Maps.Sample -c Release -- desktop --openfreemap --font C:/Windows/Fonts/NotoSansJP-VF.ttf --map-detail MapLibre --scene-viewport
```

`TokyoStyle.cs` に収録した Style v8 JSON を読み込み、OpenFreeMap のベクトルタイルに適用します。主要道路、鉄道、行政界、建物、緑地、水域を描き分け、交通機関や観光施設を点で示します。日本語の地名、道路名、施設名、番地などは既存の Parley とタイル単位のラベル配置を使います。上部の「MapLibre」で従来の表示から切り替えられます。

取得範囲は既存の東京サンプルと同じです。番地、空港施設、空港名、山頂・稜線もタイルに含まれる場合に読み込みます。表示される文字はズームやラベル同士の衝突で変わります。`--verify` で確認すると、取得したタイルで地物が見つかったレイヤー名がログに出ます。

`--map-detail MapLibre --scene-viewport` で起動すると、画面を 1 回送信するごとに最大 2 区画を順に描画します。ほかの表示モードで起動した場合は既定の 1 区画です。実行中に表示を切り替えても起動時の設定を維持します。

同じ起動条件で、次の環境変数を個別に指定して初期表示を比較できます。いずれも既定では無効です。

- `LUMYTE_MAP_GEOMETRY_PREVIEW=1` で、水域・土地利用・土地被覆・公園の簡易地図を先に描きます。その後、ラベル付きのタイルで順次置き換えます。簡易表示では道路・建物・文字は表示されません。診断ログの `IsPreview` で判別できます。
- `LUMYTE_MAP_COMPOSITE_LABELS=1` はラベルの先行準備と GPU 合成をまとめて有効にします。タイルのデコード時に集めた名前を地物描画と並行して処理し、同じ文字列・書式のレイアウトを最大 16,384 件まで共有します。合成後は地物だけの画像を解放します。この設定がほかの表示方式より優先されます。診断ログの `CompositedCount` は合成済みの可視タイル数です。終了時の `Tile labels` 行に文字組み回数、キャッシュ利用数、先行処理数と文字組みの累積時間を出力します。
- `LUMYTE_MAP_SEPARATE_LABELS=1` で道路や建物を含む地物を先に描き、その画像を残したまま、透明なタイルに描いた文字を重ねます。簡易地図の設定より優先されます。再利用した地物の枚数は診断ログの `ReusedGeometryCount` で確認できます。
- `LUMYTE_MAP_PARALLEL_PREPARATION=1` で同時に準備するタイルを最大 2 枚にします。フォント処理や描画の待ち時間によっては、ラベルの表示が遅くなる場合があります。

### 比較用描画方式を実ウィンドウで表示

`--stroke-method` で `CpuTriangles`、`GpuPatches`、`SparseStrips`、`ComputeTiles` を選択できます。最適化済みの比較用rendererへ実画面の描画を接続し、ドラッグとホイールで操作します。

```sh
dotnet run --project samples/Lumyte.Maps.Sample -c Release -- desktop --openfreemap --font C:/Windows/Fonts/segoeui.ttf --stroke-method GpuPatches
```

`--screenshot <output.png> --keep-open` を追加すると、タイル採用と診断APIのパン・ズームを検証して実画面を保存し、ウィンドウを開いたままにします。画面表示にはUI記録・presentと別submissionの待機も含まれるため、offscreen比較の時間をそのまま画面のFPSとしては扱いません。方式指定を省略すると従来のrendererを使います。

`--navigation-check <directory>` は診断APIから520論理pixelのパン、zoom 12・13・14、4096論理pixelの範囲外パン、元の位置への復帰を順に実行します。各段階のカメラ・可視タイル・採用数・失敗を`navigation.json`へ、実画面をPNGへ保存します。範囲外では登録済みの可視タイルが0件になり、新しい取得は発生しません。ズーム切替直後も、その解像度のタイルが未採用の間は背景になる場合があります。これは有限登録のサンプルで、自由移動向けの動的な取得範囲更新や親タイルの代替表示は接続していません。

### 建物・緑地・日本語ラベルを表示

`--map-detail Dense`で、建物、土地利用、緑地、水路に加え、日本語の地名・道路名・水域名・公園名・POI名を表示します。日本語を含むfontを明示指定します。詳細表示では上部のボタンで基本、建物・緑地、通常ラベル、高密度ラベルを切り替えられます。

```sh
dotnet run --project samples/Lumyte.Maps.Sample -c Release -- desktop --openfreemap --font C:/Windows/Fonts/NotoSansJP-VF.ttf --map-detail Dense --stroke-method GpuPatches
```

`--map-detail`の既定値は`Base`です。`Geometry`は追加の面・線だけ、`Labels`は衝突を避けた通常文字、`Dense`は文字を小さくして衝突余白と道路名の繰り返し間隔を縮めた表示です。通常・高密度ともハローとPOIの点記号を使わず、文字追加の差を比較します。

名前は非同期デコード後に最大4096組まで受け取り、通常・高密度の2サイズをUI所有者上で段階的に整形します。1回のAdvanceでは最大16組、約5 msを目安に進め、Record中には整形しません。描画する文字・記号は最大512件です。実タイルの採用順と4096組の上限により、別起動の名前集合や採用ラベル数は変わる場合があります。

詳細表示は`OpenMapTilesCartography`として、水面・道路だけのschemaとresource identityを分けます。デコードの累積割り当て上限は256 MiB、1タイル予約272 MiB、sessionの常駐・記録用予算はそれぞれ2 GiBです。入力cache、整形済み文字、UI/GPU資源を含むprocess全体の上限ではありません。登録地域とzoom 12～14の制限は共通です。

```sh
dotnet run --project samples/Lumyte.Maps.Sample -c Release -- headless --openfreemap --font C:/Windows/Fonts/NotoSansJP-VF.ttf --detail-comparison /path/to/detail-results
```

同じ位置で4密度×5方式を比較し、`details.json`に採用文字数・描画命令数・記録時間を保存します。方式別のPNGと静止時の計測値を各密度のディレクトリへ保存し、画素比較で基準を超えたモードは`validation-failures.json`へ残します。大量のpassでtimestamp数の上限に達するため、この比較ではGPU timestampを無効にします。frame全体の時間であり、GPU単独時間や実ウィンドウのFPSではありません。[表示密度の比較結果](../../docs/performance/maps-label-density.md)を参照してください。

### 複雑な面の方式比較

穴や自己交差のある面の比較は`--fill-comparison <directory>`、実地図とUI文字込みの比較は`headless --openfreemap --font <font.ttf> --fill-map-comparison <directory>`で実行できます。StencilCover、EdgeCompute、CpuScanline、CurveCompute、GpuScanlineを同じ塗り規則と16点サンプリングで比較します。線にはGpuPatchesを使い、描画順を維持します。方式の範囲、画素検証、実測値は[面の比較資料](../../docs/performance/drawing2d-fill-methods.md)と[GPU走査線の再比較](../../docs/performance/drawing2d-gpu-scanline.md)を参照してください。

### 動的形状の最適化ヒント

破線以外で単色paintの地図パスはタイル内の局所座標で保持し、パンはCanvasの変換で表します。パスには`ReuseGeometry | PreferLowPreparationCost`を付けます。ヒントはDrawing2Dの方式選択用であり、地図側がGPU bufferや三角形を管理する必要はありません。既存の引数なし`Build()`も使えます。

```csharp
Path2D road = builder.Build(
    PathOptimizationHints2D.ReuseGeometry
    | PathOptimizationHints2D.PreferLowPreparationCost);
canvas.StrokePath(road, paint, style);
```

Drawing2Dの固定record経路では線分・円・joinを内部で評価し、16サンプルのcoverageを維持します。一般のrendererはヒントを無視できます。形状のCPU保持と描画バッチのGPU保持は別予算です。方式の範囲と制約は[比較資料](../../docs/design/drawing2d-dynamic-shape-algorithms.md#初期実装)を参照してください。

### 診断APIによる固定ドラッグ入力

`--profile-input /path/to/input.json` は実タイルの到着後、`IUiAutomationHost.AcquireInputAsync` と `IUiAutomationInputLease.Dispatch` から通常UIのポインター入力を注入します。OSのマウスは操作しません。2秒静止、60回のMoveで60×30論理pixelを往復するドラッグ、2秒静止を実行して終了します。目標入力周期は60Hzですが、UIが遅い場合は入力を間引かず全入力を順番に配送します。JSONの実配送時刻とカメラ座標で遅延・移動・復帰を検証でき、入力周期は描画FPSの測定値とは区別します。入力leaseの破棄は失敗時もポインターcaptureを解放します。

```sh
dotnet run --project samples/Lumyte.Maps.Sample -c Release -- desktop --openfreemap --font /path/to/font.ttf --profile-input /path/to/input.json
```

EventPipe provider `Lumyte-Maps-Input-Profiling` の `Phase` イベントで `idle-before`、`drag`、`idle-after`、`complete` を記録します。CPU/GPUプロファイルの区間をこのイベントと照合できます。同じ入力列の比較でも実HTTPデータとタイル到着条件の差には注意してください。

### 仮想ディスプレイとGPU読戻し

`--compact` は640×480・10pxの表示に切り替えます（既定1024×768・14px）。
Xvfb等がDRI3を提供しない場合、ハードウェアVulkan adapterはそのsurfaceへpresentできません。
その環境では `headless --offscreen --verify --screenshot /path/to/tokyo.png` を使うと、
同じUIの実入力・タイル到着を確認した後、Mapsの画素試験と同じ明示的なbarrier・readback手順で、Desktopと同じwgpuのoffscreen targetへ描き、
GPU完了・readbackを待ってPNGを保存できます。これはnative windowへのpresent検証ではありません。
`VK_DRIVER_FILES` で対象ICDを明示し、software GPUとhardware GPUの結果を区別してください。

実データ・GPU・presentを分けた今回の結果は[OpenFreeMap検証記録](../../docs/maps/openfreemap-verification.md)を参照してください。

## GPU描画時間の比較

次の明示的な診断は実タイルの到着後に水域・道路・全体を分け、静止と半画素移動をそれぞれ3フレーム計測します。画像キャッシュは使用せず、毎フレーム形状を再描画します。通常の60fps設定は変更しません。

```sh
dotnet run --project samples/Lumyte.Maps.Sample -c Release -- headless --openfreemap --font /path/to/font.ttf --gpu-benchmark /path/to/results
```

`results.json`にrender passの実GPUタイムスタンプ（ms）、CPU側の準備・提出・完了待ち・画素読戻しを含む経過時間、RGBA画素のSHA-256を保存します。従来の線形探索経路と改善経路の全画素が一致しなければ失敗します。GPU時間にはCPU準備・buffer転送・presentを含めないため、その値だけでアプリ全体の60fpsを達成したとは判断できません。公開サーバーを使うため自動CIには追加しません。

再比較時は`LUMYTE_MAPS_BENCHMARK_REFERENCE`に前回の`results.json`を指定できます。同じ描画条件の基準ハッシュと照合し、改善経路だけを計測します。実データやフォントが変われば画素不一致として失敗します。

native wgpuのrender pass計測だけを有効にする場合は、device作成前に`LUMYTE_WGPU_GPU_TIMINGS`へJSONLの出力先を設定します。通常実行ではqueryやreadbackを追加しません。計測時だけ`timestamp-query`を要求し、非対応adapterでは明示的に失敗します。非同期readbackとファイル出力によるCPU時間への影響があるため、これはGPU区間の診断用です。

RTX 4080 SUPERでの測定値、回帰試験と未達の項目は[GPU形状評価の検証記録](../../docs/maps/gpu-geometry-verification.md)を参照してください。

形状の改善は、辺のY方向索引、道路の三角形と交差する小領域への分割、領域ごとの候補三角形、完全な内側にある面の簡略化を使います。境界では元の形状と16サンプルのcoverage評価を維持します。物理buffer上限を超える最適化は従来形式へ戻します。同じ色・clipの連続するSrcOver描画と、同一形状内の互いに重ならない領域だけをまとめ、異なる色の描画順は維持します。

### 道路描画の方式を比較する

```sh
dotnet run --project samples/Lumyte.Maps.Sample -c Release -- headless --openfreemap --font /path/to/font.ttf --drawing-comparison /path/to/output
```

通常のGPU三角形描画、GPUでのパッチ展開、CPUで生成するSparse Strips、GPU computeでの被覆生成を実装した比較用経路です。このオプションはheadlessでもnative wgpuの実GPUを使います。診断APIから同じドラッグ入力を注入して描画列を取得し、各方式へ渡します。物理1536×1152相当の条件で、静止・パン・再静止を順方向と逆方向に測ります。compact時は論理サイズに従って小さくなります。

`results.json`、GPU timestampのJSONL、入力とカメラを記録した`inputs.json`、各方式の静止・パンのPNGを保存します。画素比較とPNG生成は性能区間から分離します。基準画像との差が許容範囲を超えた場合は、全方式の結果を書いた後に失敗を返します。対象は単色strokeと矩形clipで、水域などは既存rendererを共有します。対応範囲、画質の差、60fpsが未達の項目は[3方式の測定結果](../../docs/performance/drawing2d-three-stroke-methods.md)を参照してください。

比較用rendererはCPU三角形・GPUパッチ・computeで領域分割と作業リソースの再利用を行います。`LUMYTE_STROKE_REGIONS=0`を指定すると分割を無効にして比較できます。画素検査は分割なしのCPU三角形を基準にします。分割の条件と結果は[領域分割の測定](../../docs/performance/drawing2d-stroke-regions.md)を参照してください。

配置と候補リストも保持し、パンでは形状ごとの変換・色・clipだけを転送します。ラスタ描画は入力の全領域を保持して画面外の領域とページを除外します。`LUMYTE_STROKE_ALL_REGIONS=0`で、64pixel周辺だけを保持する中間案へ戻せます。computeは標準では64pixel周辺を保持し、`LUMYTE_STROKE_ALL_REGIONS=1`で全領域保持を比較できます。`LUMYTE_STROKE_PLACEMENTS=0`でこの保持を無効にできます。`LUMYTE_STROKE_METHOD=GpuPatches`などで1方式を選択し、`LUMYTE_STROKE_PAN_STEP=10`で長い往復を検査できます。計測前には動的経路を最低2周、かつ5秒以上実行し、そのGPU計測は別ファイルへ保存します。保持範囲と再構築の条件は[パン時の配置保持](../../docs/performance/drawing2d-stroke-placements.md)を参照してください。

`LUMYTE_STROKE_TUNING=0`で方式固有の追加最適化を無効にして比較できます。CPU三角形のGPUデータ圧縮、GPUパッチの円周座標共有、CPU被覆の区間イベント処理と並列化、computeの処理単位ごとの候補絞り込みなどは[4方式の個別最適化](../../docs/performance/drawing2d-stroke-method-tuning.md)を参照してください。記録とsubmit／waitの時間も保存します。

computeの処理と描画のGPU timestampは別に記録します。[compute方式の測定結果](../../docs/performance/drawing2d-compute-stroke-method.md)にはCPUから移せた費用と、GPU側に残った費用を記載しています。

### GPU走査線の最適化を計測する

`LUMYTE_FILL_METHOD=GpuScanline`で面の比較対象をGPU走査線だけに絞れます。`--detail-comparison`と`LUMYTE_SCANLINE_COMPARE=1`を組み合わせると、同じ描画列でバッチなし→あり→あり→なしを比較し、`results.json`の`scanlineBatched`へ記録します。比較対象を絞ってもCPU走査線の基準画像を作成します。

`LUMYTE_FILL_GPU_TIMINGS=0|1`でGPU timestampを明示的に切り替えられます。基準画像生成ではtimestampを無効にし、query数を消費しません。高密度のバッチなし経路は2048passの診断上限を超えるため、バッチ有無の比較はtimestamp無効で行ってください。最適化済み経路のGPU時間は別実行で取得します。

[バッチ化の結果と論文との比較](../../docs/performance/drawing2d-gpu-scanline.md)を参照してください。

`LUMYTE_SCANLINE_RETAIN_COMPARE=1`では、バッチ化を有効にしたまま、形状・Y索引・候補集合の保持なし→あり→あり→なしを比較します。`--fill-map-comparison`と組み合わせると、同じ診断入力で静止・パン・ズームを比較できます。`LUMYTE_SCANLINE_COMPARE`との同時指定はできません。`results.json`の`scanlineRetained`が切り替え状態です。

`LUMYTE_SCANLINE_ROW_PLAN_COMPARE=1`では、形状保持とバッチ化を有効にして、行ブロックの実行計画だけを保持なし→あり→あり→なしで比較します。上の二つの比較設定とは同時指定できません。行ブロック保持は通常起動では無効です。転送量削減に対してGPU処理の増加があり、比較実験として残しています。`scanlineRowPlans`が切り替え状態で、`RowPlanHits`／`RowPlanBuilds`とframe転送量を記録します。CPU比較は`LUMYTE_FILL_GPU_TIMINGS=0`、実GPU時間の比較は別実行で`1`を指定します。

各frameの`Preparation`には、面の形状生成・候補作成・共通描画の準備・buffer準備の時間と、形状／行候補のhit数、生成数、保持用bufferとframe用bufferの転送量を記録します。`CommonPreparation`は共通の道路描画について、形状・配置・descriptor・upload・bindingの準備を分けた値です。転送バイト数には共通renderer内部の転送を含めません。CPUキャッシュのバイト数は概算で、プロセス全体のメモリ上限ではありません。

保持内容、メモリとの交換条件、CPUと実GPU時間の結果は[形状・候補集合の保持](../../docs/performance/drawing2d-gpu-scanline-retention.md)に記載しています。

## GPU走査線で表示する

Desktopで`--fill-method GpuScanline`を指定すると、面と文字をGPU走査線、道路をGpuPatchesでライブ表示する。タイトルと`fill-preview: GpuScanline`ログで選択方式を確認できる。GPUでhostの描画先へ直接描き、表示のためのCPU readbackは行わない。`--stroke-method`との同時指定はできない。実験rendererの上限は各軸2,048物理pixel。

## CPU描画内容の保持を確認する

`--drawing-content-profile <output.json>`でタイルと文字のCPU構築を待ち、静止・パン・ズーム時の`MapSession.Record`の時間、割当量、直接命令数、leaf命令数を記録する。GPU準備・転送・FPSは含めない。`--drawing-cpu-bytes 0`で従来記録との比較ができる。既定は64 MiB。構築待ちや容量不足では直接記録を継続し、JSONに構築中件数と最後の失敗を残す。

### 独自Direct3D12 backendでの比較

最新の逐次準備経路を多数frameで測るには、`LUMYTE_FILL_PROGRESSIVE_COMPARE=1`と`LUMYTE_FILL_PROGRESSIVE_PROFILE=1`を設定する。`LUMYTE_FILL_GPU_TIMINGS=Compare`で同じ採取済み命令列のCPU測定とGPU timestamp測定を順に実行する。[再現手順と結果](../../docs/performance/drawing2d-direct3d12-latest.md)を参照。通常画面のpresentationは計測に含まない。

`LUMYTE_FILL_BACKEND=Direct3D12`で`--fill-map-comparison`と`--fill-comparison`の描画先を独自の`Lumyte.Graphics.Direct3D12`に切り替える。`Compare`を指定すると、一度採取した地図の命令列をwgpuとDirect3D12へ順に渡す。通常Desktopのbackendを切り替える設定ではない。

```powershell
$env:LUMYTE_FILL_BACKEND = 'Compare'
$env:LUMYTE_FILL_METHOD = 'GpuScanline'
$env:LUMYTE_FILL_GPU_TIMINGS = '0'
dotnet run --project samples/Lumyte.Maps.Sample -c Release -- headless --openfreemap --font C:/Windows/Fonts/NotoSansJP-VF.ttf --map-detail Dense --drawing-content-profile C:/path/to/warm.json --fill-map-comparison C:/path/to/comparison
```

CPU測定後、別実行で`LUMYTE_FILL_GPU_TIMINGS=1`を指定するとGPU timestampを採る。Direct3D12はcommand buffer全体、wgpuはpass時間の合計であり、測定範囲を区別する。`LUMYTE_D3D12_ADAPTER_INDEX`でDXGI adapter番号を指定でき、既定は0。選択したadapter名をログに残す。Direct3D12の実行にはWindowsと対応するAgility SDKが必要。

`LUMYTE_FILL_DIAGNOSTICS=1`はDirect3D12のdebug layerとfirst-chance例外ログを有効にする。性能測定では無効にする。描画結果、CPU工程、timestampと既存経路の修正内容は[Direct3D12の測定記録](../../docs/performance/drawing2d-direct3d12-map.md)を参照。

## CPU準備の保持比較

`LUMYTE_FILL_CPU_PREPARATION_COMPARE=1`と`LUMYTE_FILL_METHOD=GpuScanline`を指定して`--fill-map-comparison`を実行すると、同じ18入力で新しいCPU保持を無効・有効・有効・無効の順に比較する。CPU測定では`LUMYTE_FILL_GPU_TIMINGS=0`にする。他の走査線比較flagとは同時に指定しない。`results.json`の`retainedCpuPreparation`が方式、`warmup`が初回の準備、`measured`が再利用を含む次の準備を表す。既存の画素検査も各runで実行する。

形状の保持、領域索引、bufferの再利用、走査線cacheの退役と計数の意味は[CPU準備の測定](../../docs/performance/drawing2d-cpu-preparation.md)を参照。

## フレームをまたぐ準備

Desktopの`--fill-method GpuScanline`は、既定でタイル×style passごとの準備を2msの目標予算で分割する。完成した単位から元の描画順に表示し、準備中は旧視点の資源を再投影する。ラベルはMapの全体衝突判定を保ち、隣接するラベルpassをまとめて公開する。`LUMYTE_PROGRESSIVE_DRAWING=0`で従来の一括準備、`LUMYTE_PROGRESSIVE_PREPARE_MS`で準備予算を選べる。予算は厳密な時間上限ではない。

実地図比較は上の`--fill-map-comparison`に`LUMYTE_FILL_PROGRESSIVE_COMPARE=1`を指定する。通常方式の18入力と、初回逐次表示、連続パン・ズーム入力、最終視点への収束、準備済み12frameを同じdeviceで測定する。`results.json`の`frames`には準備単位数、表示数、旧結果の表示数、未完成数、転送量、常駐buffer量、準備待ち時間も保存する。`SubmitWaitMilliseconds`はGPU実行単体のtimestampではない。

測定範囲と制約は[逐次準備の記録](../../docs/performance/drawing2d-progressive-preparation.md)を参照。

## 仮想スクロールの比較

MapのCPU内容cacheは、既定で汎用の仮想viewportを使う。`LUMYTE_VIRTUAL_SCROLL=0`で従来の内容準備へ戻せる。可視範囲と周辺の内容を別に準備し、画面外の内容は描画せず、同じキーの内容を位置変更から独立して保持する。

`desktop --openfreemap --font <font.ttf> --map-detail Dense --fill-method GpuScanline --virtual-scroll-profile <output.json>`で、静止・小移動・タイル移動・zoom・復帰を同じ経路で測る。`--drawing-cpu-bytes 268435456`で命令と解析のcache予算を256MiBにできる。GPU timestamp、Map CPU、準備完了までの時間は別々に保存する。

計測は診断APIからカメラを操作し、OSのマウスを動かさない。[Mapへの適用結果](../../docs/performance/maps-virtual-scroll-content.md)に条件、実測値、未完了frameの扱いを記録した。

`LUMYTE_MAP_PAN_STRESS=16`を指定して`--navigation-check <directory>`を実行すると、先に大きなパンを128回連続再生し、元のカメラへ戻って描画完了を確認する。設定値は1〜128組へ制限され、一組は水平方向、垂直方向、正負4096×2048pxへの移動を含む8回のパンである。

`LUMYTE_MAP_CACHE_REVISIT=1`では960pxパンして元のカメラへ戻り、2D準備回数と転送量の累計差分が0であることを検査する。2Dは元命令・CPU解析・GPUバッファを一つのcache項目で保持し、予算による退避も一緒に行う。既定上限はCPU・GPU各1GiB、1024資産で、`LUMYTE_2D_CACHE_CPU_BYTES`、`LUMYTE_2D_CACHE_GPU_BYTES`、`LUMYTE_2D_CACHE_ENTRIES`で変更できる。[保持範囲と検証](../../docs/performance/drawing2d-paired-preparation-cache.md)を参照。

## Scene所有Viewportと共通Renderer

`desktop --openfreemap --font <font.ttf> --map-detail Dense --scene-viewport` では [Maps のタイル表示](../../src/Maps/Lumyte.Maps/README.md#タイル単位の準備と表示) を使います。[MapView](../../src/Maps/Lumyte.Maps.UI/README.md) で `MapRenderingMode.Tiled` を選びます。サンプルは地図の更新、スタイルと描画部品の指定、完了時の統計記録を担当します。タイルの取得結果を描画するための接続は Maps.UI が管理し、画面合成は UI ホストが行います。可視タイルを先に準備し、周囲 1 タイル分を最大 16 件まで先読みします。東京のサンプルは各ズームで登録済みの 5×5 の範囲だけが取得対象です。`LUMYTE_VIRTUAL_SCROLL=0` はこのモードでは先読みを止めます。

地名や道路名のレイアウト、衝突判定、文字画像の準備と転送、2D 命令列の構築は元タイル内で行います。文字がタイル外に出る配置は除外します。密度が高い場合は `DrawingTileRasterizer2D` が内部で描画領域を分割し、元タイル全体の GPU 描画が完了した順に表示します。GPU 区間は `drawing2d-tile` と `ui-image-layers` で識別できます。`--fill-method` とは同時指定できません。

画像のリングは各軸で最大可視数に両側各 3 タイルを足した大きさで、各軸の上限はそのズームの世界全体のタイル数です。保持画像はリング当たり 256 MiB が上限で、必要な分だけ割り当てます。命令は進行中の予約込みで 768 MiB、描画用セッションは別に 768 MiB が上限です。パンでは配置を更新します。ズーム、表示倍率、描画形式が変わると新しいリングへ切り替え、移行中は直前の表示画像を拡縮して使います。表示密度を変更した場合は新しいスタイルの画像だけを使います。移行中は旧リングの画像も一時的に残ります。

`LUMYTE_MAP_DESKTOP_DIAGNOSTICS` で指定した JSON Lines の `visibleResults` と `baseViewportTiles` は表示済み数と可視数です。`retainedTiles` は画面外も含む画像数、`commandBytes` は命令の推定保持量、`MapPreparationRetainedBytes` は画像の保持量です。`builds` と `MapPreparationBuilds` は命令準備と画像生成の開始回数、`visibleRenders` は可視状態で開始した画像生成数です。

`viewportMilliseconds` は `MapTileViewport.AcquireFrame` による配置の取得を含む時間、`viewportAllocatedBytes` は同じ区間で呼び出しスレッドに割り当てられたマネージドメモリのバイト数です。ワーカーでのタイル準備や GPU の実行時間は含みません。準備済みの表示負荷を測るには、可視タイルがすべて揃い、`builds` と `MapPreparationBuilds` が増えていない区間を比較します。

直近の命令準備が完了したタイルを `preparedTile` に記録します。`MapPreparationMilliseconds` はそのタイルの命令準備全体、`styleMilliseconds` は地名のレイアウトを含むスタイル解決、`atlasAccessWaitMilliseconds` は描画と共有する文字アトラスの利用権を待った時間です。タイルの取得と画像の描画・表示にかかる時間は別です。

`glyphs` 内の計測値は文字コンテキスト作成時からの累計です。区間の前後で差を取ります。`BatchMilliseconds` は一括準備の経過時間で、`GenerationWaitMilliseconds` は生成ジョブ待ち、`UploadRecordMilliseconds` は転送データ作成と命令記録、`UploadSubmitMilliseconds` は送信、`UploadWaitMilliseconds` は転送完了を待つホスト時間、`PublishMilliseconds` は準備済みの文字命令の公開です。`SourceMilliseconds`、`RasterMilliseconds`、`PackMilliseconds` は各ワーカーの輪郭取得、画像生成、ブロックへの格納の合計で、並列に進むためホスト時間に加算できません。Direct3D 12 で `LUMYTE_DIRECT3D12_GPU_TIMINGS` の出力先を指定すると、`text.atlas-upload` の `queueWaitMilliseconds` でキュー待ち、`totalMilliseconds` で GPU 実行を確認できます。

このモードで `--navigation-check <directory>` と `LUMYTE_MAP_CACHE_REVISIT=1` を併用すると、960 論理ピクセルの往復時に復路で可視タイルの再描画が増えていないことを検査します。先読みの開始は別に扱います。各地点の画像と可視タイルの情報は指定先の PNG と `navigation.json` に保存されます。

### デスクトップのバックエンド比較

Windows では `Direct3D12`、`Vulkan`、`Wgpu` を同じ `MapView` と診断入力で比較できます。Linux X11 では `Vulkan` と `Wgpu` が選択できます。指定がなければ `Wgpu` です。

```powershell
$env:LUMYTE_UI_GRAPHICS_BACKEND = 'Vulkan'
$env:LUMYTE_MAP_INPUT_STEPS = '240'
$env:LUMYTE_MAP_INPUT_IDLE_SECONDS = '7'
$env:LUMYTE_MAP_DESKTOP_DIAGNOSTICS = 'frames-vulkan.jsonl'
dotnet run --project samples/Lumyte.Maps.Sample -c Release -- desktop --openfreemap --font C:/Windows/Fonts/NotoSansJP-VF.ttf --map-detail Dense --scene-viewport --profile-input input-vulkan.json
```

比較ごとに出力先を変えます。準備済みの表示だけを比較するときは、ドラッグ中に `visibleResults` がすべて揃い、`MapPreparationBuilds` が増えていないことを確認します。入力ログの `samples` にある最初と最後の `DispatchedTimestamp` の間で、フレームの `snapshotTimestamp` の差を `timestampFrequency` で秒に換算します。この間隔は UI のフレーム取得間隔です。画像レイヤーの `totalMilliseconds` はフレーム取得から描画完了までの経過時間で、CPU 準備と GPU 待ちを含みます。

`--profile-input <output.json>`の`desktopFrames`はUIプロファイルの実測時間を保存する。stage 8は描画・提示・完了待ち、9は描画準備（Scene描画とGPU完了待ちを含む）、13はPresent呼び出し、14は提示用submission待ち、15はimage release待ちを表す。CPU専用時間や表示器の走査完了時刻ではない。`LUMYTE_MAP_INPUT_STEPS`と`LUMYTE_MAP_INPUT_IDLE_SECONDS`で入力数と静止秒数を変更できる（既定60回・2秒）。

```csharp
using DrawingRenderer2D renderer = new DrawingPipelineBuilder2D()
    .Use(DrawingPipelineComponents2D.GpuScanline)
    .Build(session);
```

`DrawingPipelineComponents2D.Standard`へ交換してもSceneとMapの入力は同じである。`SelectCommand`で標準部品と走査線部品を命令ごとに選ぶ場合も、保持Sceneと即時入力で同じルールを使える。単色パスのfillはGPU走査線、strokeはGPU patches、その他は標準部品を元の順序で実行する。現在の走査線資源は描画先各辺2048pxまでに制限される。レイヤー効果付きの即時命令は標準部品を使用する。

`headless --openfreemap --font <font.ttf> --map-detail Dense --scene-viewport-profile <directory>`で静止、パン、往復、ズーム、取得完了後を計測する。`LUMYTE_FILL_BACKEND=Direct3D12`が既定である。`LUMYTE_SCENE_RASTERIZATION=Standard`で方式を交換する。`results.json`のrenderMillisecondsは準備・命令記録・送信・実GPU完了待ちの合計で、GPU timestampや画面提示のFPSではない。新規取得中のフレームはReady/Desiredも併せて確認する。

Wgpuでは走査線の連続再利用を確認したが、別の標準Rendererによるパス描画と同一device上で交互に実行するとnative device lossが再現する。この混在比較は未解決であり、Direct3D12の比較結果と区別する。

## 大量のMTSDF文字を動かす（Direct3D12）

Windowsでフォントファイルを指定し、地図データなしで実行できます。文字列ごとに塗りと縁取りを準備して保持し、1536×1020のオフスクリーン描画で全ラベルの親transformを毎フレーム移動・回転させます。

```powershell
dotnet run --project samples/Lumyte.Maps.Sample -c Release -- --moving-text C:/Windows/Fonts/meiryo.ttc artifacts/moving-text-768 768 240
```

引数はラベル数（1〜768）、移動フレーム数（1〜3600）、任意の文字APIモード（`fixed` または `variable`）、任意の描画品質（`auto`、`fast`、`high`）です。既定は `fixed auto` です。`variable` でも比較時は同じ12論理pxを要求します。192件を指定すると同じ画面と文字サイズで密度を下げられます。出力先は実行ごとに別ディレクトリを指定してください。

品質は `TextDrawingOptions2D.Quality` で既定値を設定し、`GlyphRunStyle2D.Quality` で上書きできます。Autoは画面上の字形の最大辺が24px以下なら被覆マスクを優先します。Fastは最大64pxのセルに収まる場合に被覆マスクを優先し、HighはMTSDFを優先します。マスクは準備した物理倍率付近で使います。サイズやDPIが変わる場合は新しい倍率で命令を準備します。

- `results.json` に初期文字準備時間、静止・移動フレームの時刻、配置・描画宣言時間、移動中のプロセスCPU時間、文字キャッシュの統計を出力します。描画後に完成済み命令を繰り返し取得し、その時間とmanaged確保バイト数も記録します。
- `gpu.jsonl` の `graphics-session` はDX12コマンドバッファのGPU時間です。完了時刻を対応するフレームの開始・完了時刻と照合できます。
- `final.png` は最後の移動フレームです。読み戻しとPNG保存はフレームの計測後です。

フレーム時間にはGPU完了待ちとタイムスタンプ診断の処理が含まれます。ウィンドウへの表示や垂直同期を含まないため、描画負荷を比較する指標として使います。
