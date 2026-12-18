# 地図を動かす：同梱データから東京駅周辺へ

[ブラウザー版を実行](../../../samples/Lumyte.Documentation.Runner/wwwroot/maps/browser/index.html) ／ [地図：ブラウザーで表示する](browser.md)

ブラウザー版は同梱の小さな地図データを使うので、外部サービスのキーは不要です。下のローカル版とは実行環境が異なります。

## ローカルfixture

まずはネットワークを使わず、形の違う水域・建物・道路を見分けます。小さなテスト用データを fixture と呼びます。

1. [ブラウザー版](browser.md)で地図をドラッグし、ホイールで拡大します。マウスの下の地点が動かないことを確認します。
2. 手元に[開発環境](../../development-environment.md)があれば、下の `desktop` で同じ操作を試します。`headless` はウィンドウを出さず処理だけを検証します。
3. 実在する場所を表示したい場合だけ、[実地図の手順](openfreemap.md)に進みます。

[2D で地図を描く](../graphics/drawing2d/map.md) ／ [UI に地図を置く](../ui/map-view.md) ／ [タイルとリソース](../resources/README.md) ／ [部品のレイアウト](../ui/layout.md)

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow headless
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow desktop
```

## 手元での実行と検証

Headlessは時間と処理を制限したCPU／描画記録のみのアプリ試験で、デコード済みタイルの実際の採用を待ちます。GPU画像を検証したものではありません。Desktopでは同じ公開`IUiApplicationContent`実装を画面へ表示します。ウィンドウのタイトルには、OSMデータを使わない手作り試験であることを示します。公開タイル配信先へは接続しません。一時的な小さなMVTを生成し、停止後にサンプルが所有する一時ディレクトリを削除します。

contentは`MapSession`を所有し、`ResourceManager`を借用します。Initializeで`MapView`を公開し、Advanceで上限内の完了採用を進め、BeginStopで処理を停止します。ホストのGPU使用完了後にRetireAsyncでsessionを返却し、ReleaseAsyncではサービスの所有権をアプリscopeに残します。CPUのみのcontentでも`IUiApplicationGraphicsContent`で復旧を明示的に確認し、旧GPU viewを保持しません。

試験形状には半透明の水域、穴付き建物、道路の縁取りと内側の別passを含みます。M4 の動的 session を使い、ドラッグによるパンとポインター基準のホイールズームに対応します。zoom 0～2 の全21 IDへ同じ小さな手作り MVT のローカルファイルを割り当てます。これは実都市の異なる解像度ではありません。常駐8 slot、先読み2候補で、不要 tile の LRU と Manager の未使用 generation 回収を進めます。HTTP は使いません。Native／Browserの検証範囲と現在の制約は[検証手順](../../../tests/Maps/README.md)を参照してください。

Browser サンプルの検証スクリプトは CDP の実マウス入力を DOM へ配送し、40×20 論理 pixel のパンと +0.25 zoom のポインター基準を camera の公開観測値で確認します。これはブラウザーの実イベント経路の検証で、物理マウスや実画面での操作確認とは区別します。

Headless は 512×256 論理 pixel で zoom 2 の16中心を巡回して再訪する固定経路を実行します。各段の可視採用・配送／maintenance 終端を待ち、Manager の実解放を1回以上要求してから停止します。tile の保持 counter が減るだけの成功扱いにはしません。ローカル registration の21 ID／入力ファイルと host 記録の予算は session の CPU tile 予算とは別です。Browser サンプルは M3 の有限集合の互換確認を継続し、現在の Browser cleanup 例外を成功へ読み替えません。

## OpenFreeMapの実地図を表示する（明示opt-in）

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow desktop --openfreemap --font /path/to/font.ttf
```

起動時に `https://tiles.openfreemap.org/planet` のTileJSONを最大64 KiBまで読み、現在の版付きタイルURLを解決します。通信先は `tiles.openfreemap.org` のHTTPS配下に限定します。東京駅を初期中心とし、zoom 12～14それぞれ中心付近5×5、合計75個の登録済みタイルから画面に必要なものだけを取得します。これは全世界の無制限ストリーミングではありません。登録地域の外は背景になります。ドラッグでパン、ホイールでポインター基準ズームができます。

OpenMapTilesの `water` と `building` の面、`transportation` の線・面だけを明示選択し、元のレイヤー名を保持してLumyteへ接続します。実行サンプルの既定スタイルは、画素を確認した水域の面と道路の線に限定します。建物・道路面の大量塗りは今回の表示確認に含めません。地名・道路名・POI・ラベル配置や、配布されているMapLibreスタイルの完全再現は対象外です。従来の手作りfixture schemaは既定のまま厳密に検証し、この追加schemaとはcache identityを分離します。

フォントは利用者が明示指定します。帰属は画面下部へ表示します（OpenFreeMap / © OpenMapTiles / © OpenStreetMap contributors、<https://www.openstreetmap.org/copyright>）。配信条件は <https://openfreemap.org/tos/> を参照してください。アプリを識別するUser-Agentを送信し、HTTP sourceは直列取得します。ディスク保存、一括オフライン取得、公開サーバーを使う自動CIテストは追加しません。

検証時だけ `--verify` を追加すると、実タイルの可視集合を待ち、通常UIのwheelとpointer leaseでズーム・パンして再び到着を待ち、正常停止します。Desktopでは `--screenshot /path/to/output.png` を併用すると、完了したGPU frameのPNGを保存します。Headlessでも同じ実HTTP・decode・UI入力を確認できますが、画素の検証ではありません。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow headless --openfreemap --font /path/to/font.ttf --verify
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow desktop --openfreemap --font /path/to/font.ttf --verify --screenshot /path/to/tokyo.png
```

HTTP sourceの入力cache（128 MiB）、sessionの予約・保持（512 MiB）、記録変換（512 MiB）は別予算です。finite modeでは採用済みタイルを終了まで保持します。ネットワークやTLS、ホストのGPU資源、他のResources資源を含むprocess全体の上限を保証する値ではありません。取得・デコード失敗は `--verify` ではエラーとして報告し、架空の地図を代替表示して成功扱いにはしません。

### 東京駅周辺を MapLibre スタイルで表示

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow desktop --openfreemap --font C:/Windows/Fonts/NotoSansJP-VF.ttf --map-detail MapLibre --scene-viewport
```

`TokyoStyle` に収録した Style v8 JSON を読み込み、OpenFreeMap のベクトルタイルに適用します。主要道路、鉄道、行政界、建物、緑地、水域を描き分け、交通機関や観光施設を点で示します。日本語の地名、道路名、施設名、番地などは既存の Parley とタイル単位のラベル配置を使います。上部の「MapLibre」で従来の表示から切り替えられます。

取得範囲は既存の東京サンプルと同じです。番地、空港施設、空港名、山頂・稜線もタイルに含まれる場合に読み込みます。表示される文字はズームやラベル同士の衝突で変わります。`--verify` で確認すると、取得したタイルで地物が見つかったレイヤー名がログに出ます。

### 比較用描画方式を実ウィンドウで表示

`--stroke-method` で `CpuTriangles`、`GpuPatches`、`SparseStrips`、`ComputeTiles` を選択できます。最適化済みの比較用rendererへ実画面の描画を接続し、ドラッグとホイールで操作します。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow desktop --openfreemap --font C:/Windows/Fonts/segoeui.ttf --stroke-method GpuPatches
```

`--screenshot <output.png> --keep-open` を追加すると、タイル採用と診断APIのパン・ズームを検証して実画面を保存し、ウィンドウを開いたままにします。画面表示にはUI記録・presentと別submissionの待機も含まれるため、offscreen比較の時間をそのまま画面のFPSとしては扱いません。方式指定を省略すると従来のrendererを使います。

`--navigation-check <directory>` は診断APIから520論理pixelのパン、zoom 12・13・14、4096論理pixelの範囲外パン、元の位置への復帰を順に実行します。各段階のカメラ・可視タイル・採用数・失敗を`navigation.json`へ、実画面をPNGへ保存します。範囲外では登録済みの可視タイルが0件になり、新しい取得は発生しません。ズーム切替直後も、その解像度のタイルが未採用の間は背景になる場合があります。これは有限登録のサンプルで、自由移動向けの動的な取得範囲更新や親タイルの代替表示は接続していません。

### 建物・緑地・日本語ラベルを表示

`--map-detail Dense`で、建物、土地利用、緑地、水路に加え、日本語の地名・道路名・水域名・公園名・POI名を表示します。日本語を含むfontを明示指定します。詳細表示では上部のボタンで基本、建物・緑地、通常ラベル、高密度ラベルを切り替えられます。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow desktop --openfreemap --font C:/Windows/Fonts/NotoSansJP-VF.ttf --map-detail Dense --stroke-method GpuPatches
```

`--map-detail`の既定値は`Base`です。`Geometry`は追加の面・線だけ、`Labels`は衝突を避けた通常文字、`Dense`は文字を小さくして衝突余白と道路名の繰り返し間隔を縮めた表示です。通常・高密度ともハローとPOIの点記号を使わず、文字追加の差を比較します。

名前は非同期デコード後に最大4096組まで受け取り、通常・高密度の2サイズをUI所有者上で段階的に整形します。1回のAdvanceでは最大16組、約5 msを目安に進め、Record中には整形しません。描画する文字・記号は最大512件です。実タイルの採用順と4096組の上限により、別起動の名前集合や採用ラベル数は変わる場合があります。

詳細表示は`OpenMapTilesCartography`として、水面・道路だけのschemaとresource identityを分けます。デコードの累積割り当て上限は256 MiB、1タイル予約272 MiB、sessionの常駐・記録用予算はそれぞれ2 GiBです。入力cache、整形済み文字、UI/GPU資源を含むprocess全体の上限ではありません。登録地域とzoom 12～14の制限は共通です。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow headless --openfreemap --font C:/Windows/Fonts/NotoSansJP-VF.ttf --detail-comparison /path/to/detail-results
```

同じ位置で4密度×5方式を比較し、`details.json`に採用文字数・描画命令数・記録時間を保存します。方式別のPNGと静止時の計測値を各密度のディレクトリへ保存し、画素比較で基準を超えたモードは`validation-failures.json`へ残します。大量のpassでtimestamp数の上限に達するため、この比較ではGPU timestampを無効にします。frame全体の時間であり、GPU単独時間や実ウィンドウのFPSではありません。[表示密度の比較結果](../../performance/maps-label-density.md)を参照してください。

### 複雑な面の方式比較

穴や自己交差のある面の比較は`--fill-comparison <directory>`、実地図とUI文字込みの比較は`headless --openfreemap --font <font.ttf> --fill-map-comparison <directory>`で実行できます。StencilCover、EdgeCompute、CpuScanline、CurveCompute、GpuScanlineを同じ塗り規則と16点サンプリングで比較します。線にはGpuPatchesを使い、描画順を維持します。方式の範囲、画素検証、実測値は[面の比較資料](../../performance/drawing2d-fill-methods.md)と[GPU走査線の再比較](../../performance/drawing2d-gpu-scanline.md)を参照してください。

### 動的形状の最適化ヒント

破線以外で単色paintの地図パスはタイル内の局所座標で保持し、パンはCanvasの変換で表します。パスには`ReuseGeometry | PreferLowPreparationCost`を付けます。ヒントはDrawing2Dの方式選択用であり、地図側がGPU bufferや三角形を管理する必要はありません。既存の引数なし`Build()`も使えます。

```csharp
Path2D road = builder.Build(
    PathOptimizationHints2D.ReuseGeometry
    | PathOptimizationHints2D.PreferLowPreparationCost);
canvas.StrokePath(road, paint, style);
```

Drawing2Dの固定record経路では線分・円・joinを内部で評価し、16サンプルのcoverageを維持します。一般のrendererはヒントを無視できます。形状のCPU保持と描画バッチのGPU保持は別予算です。方式の範囲と制約は[比較資料](../../design/drawing2d-dynamic-shape-algorithms.md#初期実装)を参照してください。

### 診断APIによる固定ドラッグ入力

`--profile-input /path/to/input.json` は実タイルの到着後、`IUiAutomationHost.AcquireInputAsync` と `IUiAutomationInputLease.Dispatch` から通常UIのポインター入力を注入します。OSのマウスは操作しません。2秒静止、60回のMoveで60×30論理pixelを往復するドラッグ、2秒静止を実行して終了します。目標入力周期は60Hzですが、UIが遅い場合は入力を間引かず全入力を順番に配送します。JSONの実配送時刻とカメラ座標で遅延・移動・復帰を検証でき、入力周期は描画FPSの測定値とは区別します。入力leaseの破棄は失敗時もポインターcaptureを解放します。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow desktop --openfreemap --font /path/to/font.ttf --profile-input /path/to/input.json
```

EventPipe provider `Lumyte-Maps-Input-Profiling` の `Phase` イベントで `idle-before`、`drag`、`idle-after`、`complete` を記録します。CPU/GPUプロファイルの区間をこのイベントと照合できます。同じ入力列の比較でも実HTTPデータとタイル到着条件の差には注意してください。

### 仮想ディスプレイとGPU読戻し

`--compact` は640×480・10pxの表示に切り替えます（既定1024×768・14px）。
Xvfb等がDRI3を提供しない場合、ハードウェアVulkan adapterはそのsurfaceへpresentできません。
その環境では `headless --offscreen --verify --screenshot /path/to/tokyo.png` を使うと、
同じUIの実入力・タイル到着を確認した後、Mapsの画素試験と同じ明示的なbarrier・readback手順で、Desktopと同じwgpuのoffscreen targetへ描き、
GPU完了・readbackを待ってPNGを保存できます。これはnative windowへのpresent検証ではありません。
`VK_DRIVER_FILES` で対象ICDを明示し、software GPUとhardware GPUの結果を区別してください。

実データ・GPU・presentを分けた今回の結果は[OpenFreeMap検証記録](../../maps/openfreemap-verification.md)を参照してください。

## GPU描画時間の比較

次の明示的な診断は実タイルの到着後に水域・道路・全体を分け、静止と半画素移動をそれぞれ3フレーム計測します。画像キャッシュは使用せず、毎フレーム形状を再描画します。通常の60fps設定は変更しません。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow headless --openfreemap --font /path/to/font.ttf --gpu-benchmark /path/to/results
```

`results.json`にrender passの実GPUタイムスタンプ（ms）、CPU側の準備・提出・完了待ち・画素読戻しを含む経過時間、RGBA画素のSHA-256を保存します。従来の線形探索経路と改善経路の全画素が一致しなければ失敗します。GPU時間にはCPU準備・buffer転送・presentを含めないため、その値だけでアプリ全体の60fpsを達成したとは判断できません。公開サーバーを使うため自動CIには追加しません。

再比較時は`LUMYTE_MAPS_BENCHMARK_REFERENCE`に前回の`results.json`を指定できます。同じ描画条件の基準ハッシュと照合し、改善経路だけを計測します。実データやフォントが変われば画素不一致として失敗します。

native wgpuのrender pass計測だけを有効にする場合は、device作成前に`LUMYTE_WGPU_GPU_TIMINGS`へJSONLの出力先を設定します。通常実行ではqueryやreadbackを追加しません。計測時だけ`timestamp-query`を要求し、非対応adapterでは明示的に失敗します。非同期readbackとファイル出力によるCPU時間への影響があるため、これはGPU区間の診断用です。

RTX 4080 SUPERでの測定値、回帰試験と未達の項目は[GPU形状評価の検証記録](../../maps/gpu-geometry-verification.md)を参照してください。

形状の改善は、辺のY方向索引、道路の三角形と交差する小領域への分割、領域ごとの候補三角形、完全な内側にある面の簡略化を使います。境界では元の形状と16サンプルのcoverage評価を維持します。物理buffer上限を超える最適化は従来形式へ戻します。同じ色・clipの連続するSrcOver描画と、同一形状内の互いに重ならない領域だけをまとめ、異なる色の描画順は維持します。

### 道路描画の方式を比較する

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow headless --openfreemap --font /path/to/font.ttf --drawing-comparison /path/to/output
```

通常のGPU三角形描画、GPUでのパッチ展開、CPUで生成するSparse Strips、GPU computeでの被覆生成を実装した比較用経路です。このオプションはheadlessでもnative wgpuの実GPUを使います。診断APIから同じドラッグ入力を注入して描画列を取得し、各方式へ渡します。物理1536×1152相当の条件で、静止・パン・再静止を順方向と逆方向に測ります。compact時は論理サイズに従って小さくなります。

`results.json`、GPU timestampのJSONL、入力とカメラを記録した`inputs.json`、各方式の静止・パンのPNGを保存します。画素比較とPNG生成は性能区間から分離します。基準画像との差が許容範囲を超えた場合は、全方式の結果を書いた後に失敗を返します。対象は単色strokeと矩形clipで、水域などは既存rendererを共有します。対応範囲、画質の差、60fpsが未達の項目は[3方式の測定結果](../../performance/drawing2d-three-stroke-methods.md)を参照してください。

比較用rendererはCPU三角形・GPUパッチ・computeで領域分割と作業リソースの再利用を行います。`LUMYTE_STROKE_REGIONS=0`を指定すると分割を無効にして比較できます。画素検査は分割なしのCPU三角形を基準にします。分割の条件と結果は[領域分割の測定](../../performance/drawing2d-stroke-regions.md)を参照してください。

配置と候補リストも保持し、パンでは形状ごとの変換・色・clipだけを転送します。ラスタ描画は入力の全領域を保持して画面外の領域とページを除外します。`LUMYTE_STROKE_ALL_REGIONS=0`で、64pixel周辺だけを保持する中間案へ戻せます。computeは標準では64pixel周辺を保持し、`LUMYTE_STROKE_ALL_REGIONS=1`で全領域保持を比較できます。`LUMYTE_STROKE_PLACEMENTS=0`でこの保持を無効にできます。`LUMYTE_STROKE_METHOD=GpuPatches`などで1方式を選択し、`LUMYTE_STROKE_PAN_STEP=10`で長い往復を検査できます。計測前には動的経路を最低2周、かつ5秒以上実行し、そのGPU計測は別ファイルへ保存します。保持範囲と再構築の条件は[パン時の配置保持](../../performance/drawing2d-stroke-placements.md)を参照してください。

`LUMYTE_STROKE_TUNING=0`で方式固有の追加最適化を無効にして比較できます。CPU三角形のGPUデータ圧縮、GPUパッチの円周座標共有、CPU被覆の区間イベント処理と並列化、computeの処理単位ごとの候補絞り込みなどは[4方式の個別最適化](../../performance/drawing2d-stroke-method-tuning.md)を参照してください。記録とsubmit／waitの時間も保存します。

computeの処理と描画のGPU timestampは別に記録します。[compute方式の測定結果](../../performance/drawing2d-compute-stroke-method.md)にはCPUから移せた費用と、GPU側に残った費用を記載しています。

### GPU走査線の最適化を計測する

`LUMYTE_FILL_METHOD=GpuScanline`で面の比較対象をGPU走査線だけに絞れます。`--detail-comparison`と`LUMYTE_SCANLINE_COMPARE=1`を組み合わせると、同じ描画列でバッチなし→あり→あり→なしを比較し、`results.json`の`scanlineBatched`へ記録します。比較対象を絞ってもCPU走査線の基準画像を作成します。

`LUMYTE_FILL_GPU_TIMINGS=0|1`でGPU timestampを明示的に切り替えられます。基準画像生成ではtimestampを無効にし、query数を消費しません。高密度のバッチなし経路は2048passの診断上限を超えるため、バッチ有無の比較はtimestamp無効で行ってください。最適化済み経路のGPU時間は別実行で取得します。

[バッチ化の結果と論文との比較](../../performance/drawing2d-gpu-scanline.md)を参照してください。

`LUMYTE_SCANLINE_RETAIN_COMPARE=1`では、バッチ化を有効にしたまま、形状・Y索引・候補集合の保持なし→あり→あり→なしを比較します。`--fill-map-comparison`と組み合わせると、同じ診断入力で静止・パン・ズームを比較できます。`LUMYTE_SCANLINE_COMPARE`との同時指定はできません。`results.json`の`scanlineRetained`が切り替え状態です。

`LUMYTE_SCANLINE_ROW_PLAN_COMPARE=1`では、形状保持とバッチ化を有効にして、行ブロックの実行計画だけを保持なし→あり→あり→なしで比較します。上の二つの比較設定とは同時指定できません。行ブロック保持は通常起動では無効です。転送量削減に対してGPU処理の増加があり、比較実験として残しています。`scanlineRowPlans`が切り替え状態で、`RowPlanHits`／`RowPlanBuilds`とframe転送量を記録します。CPU比較は`LUMYTE_FILL_GPU_TIMINGS=0`、実GPU時間の比較は別実行で`1`を指定します。

各frameの`Preparation`には、面の形状生成・候補作成・共通描画の準備・buffer準備の時間と、形状／行候補のhit数、生成数、保持用bufferとframe用bufferの転送量を記録します。`CommonPreparation`は共通の道路描画について、形状・配置・descriptor・upload・bindingの準備を分けた値です。転送バイト数には共通renderer内部の転送を含めません。CPUキャッシュのバイト数は概算で、プロセス全体のメモリ上限ではありません。

保持内容、メモリとの交換条件、CPUと実GPU時間の結果は[形状・候補集合の保持](../../performance/drawing2d-gpu-scanline-retention.md)に記載しています。

## GPU走査線で表示する

Desktopで`--fill-method GpuScanline`を指定すると、面と文字をGPU走査線、道路をGpuPatchesでライブ表示する。タイトルと`fill-preview: GpuScanline`ログで選択方式を確認できる。GPUでhostの描画先へ直接描き、表示のためのCPU readbackは行わない。`--stroke-method`との同時指定はできない。実験rendererの上限は各軸2,048物理pixel。

## CPU描画内容の保持を確認する

`--drawing-content-profile <output.json>`でタイルと文字のCPU構築を待ち、静止・パン・ズーム時の`MapSession.Record`の時間、割当量、直接命令数、leaf命令数を記録する。GPU準備・転送・FPSは含めない。`--drawing-cpu-bytes 0`で従来記録との比較ができる。既定は64 MiB。構築待ちや容量不足では直接記録を継続し、JSONに構築中件数と最後の失敗を残す。

### 独自Direct3D12 backendでの比較

最新の逐次準備経路を多数frameで測るには、`LUMYTE_FILL_PROGRESSIVE_COMPARE=1`と`LUMYTE_FILL_PROGRESSIVE_PROFILE=1`を設定する。`LUMYTE_FILL_GPU_TIMINGS=Compare`で同じ採取済み命令列のCPU測定とGPU timestamp測定を順に実行する。[再現手順と結果](../../performance/drawing2d-direct3d12-latest.md)を参照。通常画面のpresentationは計測に含まない。

`LUMYTE_FILL_BACKEND=Direct3D12`で`--fill-map-comparison`と`--fill-comparison`の描画先を独自の`Lumyte.Graphics.Direct3D12`に切り替える。`Compare`を指定すると、一度採取した地図の命令列をwgpuとDirect3D12へ順に渡す。通常Desktopのbackendを切り替える設定ではない。

```powershell
$env:LUMYTE_FILL_BACKEND = 'Compare'
$env:LUMYTE_FILL_METHOD = 'GpuScanline'
$env:LUMYTE_FILL_GPU_TIMINGS = '0'
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow headless --openfreemap --font C:/Windows/Fonts/NotoSansJP-VF.ttf --map-detail Dense --drawing-content-profile C:/path/to/warm.json --fill-map-comparison C:/path/to/comparison
```

CPU測定後、別実行で`LUMYTE_FILL_GPU_TIMINGS=1`を指定するとGPU timestampを採る。Direct3D12はcommand buffer全体、wgpuはpass時間の合計であり、測定範囲を区別する。`LUMYTE_D3D12_ADAPTER_INDEX`でDXGI adapter番号を指定でき、既定は0。選択したadapter名をログに残す。Direct3D12の実行にはWindowsと対応するAgility SDKが必要。

`LUMYTE_FILL_DIAGNOSTICS=1`はDirect3D12のdebug layerとfirst-chance例外ログを有効にする。性能測定では無効にする。描画結果、CPU工程、timestampと既存経路の修正内容は[Direct3D12の測定記録](../../performance/drawing2d-direct3d12-map.md)を参照。

## CPU準備の保持比較

`LUMYTE_FILL_CPU_PREPARATION_COMPARE=1`と`LUMYTE_FILL_METHOD=GpuScanline`を指定して`--fill-map-comparison`を実行すると、同じ18入力で新しいCPU保持を無効・有効・有効・無効の順に比較する。CPU測定では`LUMYTE_FILL_GPU_TIMINGS=0`にする。他の走査線比較flagとは同時に指定しない。`results.json`の`retainedCpuPreparation`が方式、`warmup`が初回の準備、`measured`が再利用を含む次の準備を表す。既存の画素検査も各runで実行する。

形状の保持、領域索引、bufferの再利用、走査線cacheの退役と計数の意味は[CPU準備の測定](../../performance/drawing2d-cpu-preparation.md)を参照。

## フレームをまたぐ準備

Desktopの`--fill-method GpuScanline`は、既定でタイル×style passごとの準備を2msの目標予算で分割する。完成した単位から元の描画順に表示し、準備中は旧視点の資源を再投影する。ラベルはMapの全体衝突判定を保ち、隣接するラベルpassをまとめて公開する。`LUMYTE_PROGRESSIVE_DRAWING=0`で従来の一括準備、`LUMYTE_PROGRESSIVE_PREPARE_MS`で準備予算を選べる。予算は厳密な時間上限ではない。

実地図比較は上の`--fill-map-comparison`に`LUMYTE_FILL_PROGRESSIVE_COMPARE=1`を指定する。通常方式の18入力と、初回逐次表示、連続パン・ズーム入力、最終視点への収束、準備済み12frameを同じdeviceで測定する。`results.json`の`frames`には準備単位数、表示数、旧結果の表示数、未完成数、転送量、常駐buffer量、準備待ち時間も保存する。`SubmitWaitMilliseconds`はGPU実行単体のtimestampではない。

測定範囲と制約は[逐次準備の記録](../../performance/drawing2d-progressive-preparation.md)を参照。

## 仮想スクロールの比較

MapのCPU内容cacheは、既定で汎用の仮想viewportを使う。`LUMYTE_VIRTUAL_SCROLL=0`で従来の内容準備へ戻せる。可視範囲と周辺の内容を別に準備し、画面外の内容は描画せず、同じキーの内容を位置変更から独立して保持する。

`desktop --openfreemap --font <font.ttf> --map-detail Dense --fill-method GpuScanline --virtual-scroll-profile <output.json>`で、静止・小移動・タイル移動・zoom・復帰を同じ経路で測る。`--drawing-cpu-bytes 268435456`で命令と解析のcache予算を256MiBにできる。GPU timestamp、Map CPU、準備完了までの時間は別々に保存する。

計測は診断APIからカメラを操作し、OSのマウスを動かさない。[Mapへの適用結果](../../performance/maps-virtual-scroll-content.md)に条件、実測値、未完了frameの扱いを記録した。

`LUMYTE_MAP_PAN_STRESS=16`を指定して`--navigation-check <directory>`を実行すると、先に大きなパンを128回連続再生し、元のカメラへ戻って描画完了を確認する。設定値は1〜128組へ制限され、一組は水平方向、垂直方向、正負4096×2048pxへの移動を含む8回のパンである。

`LUMYTE_MAP_CACHE_REVISIT=1`では960pxパンして元のカメラへ戻り、2D準備回数と転送量の累計差分が0であることを検査する。2Dは元命令・CPU解析・GPUバッファを一つのcache項目で保持し、予算による退避も一緒に行う。既定上限はCPU・GPU各1GiB、1024資産で、`LUMYTE_2D_CACHE_CPU_BYTES`、`LUMYTE_2D_CACHE_GPU_BYTES`、`LUMYTE_2D_CACHE_ENTRIES`で変更できる。[保持範囲と検証](../../performance/drawing2d-paired-preparation-cache.md)を参照。

## Scene所有Viewportと共通Renderer

`desktop --openfreemap --font <font.ttf> --map-detail Dense --scene-viewport` では [Maps のタイル表示](../../../src/Maps/Lumyte.Maps/README.md#タイル単位の準備と表示) を使います。[MapView](../../../src/Maps/Lumyte.Maps.UI/README.md) で `MapRenderingMode.Tiled` を選びます。サンプルは地図の更新、スタイルと描画部品の指定、完了時の統計記録を担当します。タイルの取得結果を描画するための接続は Maps.UI が管理し、画面合成は UI ホストが行います。可視タイルを先に準備し、周囲 1 タイル分を最大 16 件まで先読みします。東京のサンプルは各ズームで登録済みの 5×5 の範囲だけが取得対象です。`LUMYTE_VIRTUAL_SCROLL=0` はこのモードでは先読みを止めます。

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
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow desktop --openfreemap --font C:/Windows/Fonts/NotoSansJP-VF.ttf --map-detail Dense --scene-viewport --profile-input input-vulkan.json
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
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/maps/README.md#workflow --moving-text C:/Windows/Fonts/meiryo.ttc artifacts/moving-text-768 768 240
```

引数はラベル数（1〜768）、移動フレーム数（1〜3600）、任意の文字APIモード（`fixed` または `variable`）、任意の描画品質（`auto`、`fast`、`high`）です。既定は `fixed auto` です。`variable` でも比較時は同じ12論理pxを要求します。192件を指定すると同じ画面と文字サイズで密度を下げられます。出力先は実行ごとに別ディレクトリを指定してください。

品質は `TextDrawingOptions2D.Quality` で既定値を設定し、`GlyphRunStyle2D.Quality` で上書きできます。Autoは画面上の字形の最大辺が24px以下なら被覆マスクを優先します。Fastは最大64pxのセルに収まる場合に被覆マスクを優先し、HighはMTSDFを優先します。マスクは準備した物理倍率付近で使います。サイズやDPIが変わる場合は新しい倍率で命令を準備します。

- `results.json` に初期文字準備時間、静止・移動フレームの時刻、配置・描画宣言時間、移動中のプロセスCPU時間、文字キャッシュの統計を出力します。描画後に完成済み命令を繰り返し取得し、その時間とmanaged確保バイト数も記録します。
- `gpu.jsonl` の `graphics-session` はDX12コマンドバッファのGPU時間です。完了時刻を対応するフレームの開始・完了時刻と照合できます。
- `final.png` は最後の移動フレームです。読み戻しとPNG保存はフレームの計測後です。

フレーム時間にはGPU完了待ちとタイムスタンプ診断の処理が含まれます。ウィンドウへの表示や垂直同期を含まないため、描画負荷を比較する指標として使います。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->

```csharp
using Lumyte.Graphics.Text;
using Lumyte.Maps;
using Lumyte.Maps.Mvt;
using Lumyte.Maps.Sample;
using Lumyte.Memory.DependencyInjection;
using Lumyte.Resources;
using Lumyte.Resources.DependencyInjection;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Desktop;
using Lumyte.UI.Application.Headless;
using Microsoft.Extensions.DependencyInjection;

if (args.FirstOrDefault() == "--moving-text")
{
    TextRenderingQuality2D quality = TextRenderingQuality2D.Auto;
    if (args.Length is < 5 or > 7
        || (args.Length >= 6 && args[5] is not ("fixed" or "variable"))
        || (args.Length == 7 && (!Enum.TryParse(args[6], true, out quality) || !Enum.IsDefined(quality)))
        || !int.TryParse(args[3], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int labels)
        || !int.TryParse(args[4], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int frames))
    {
        throw new ArgumentException("Use --moving-text <font-file> <output-directory> <label-count> <moving-frames> [fixed|variable] [auto|fast|high].");
    }

    await MovingTextSample.RunAsync(args[1], args[2], labels, frames, args.Length >= 6 && args[5] == "variable", quality);
    return;
}

if (args.Length == 2 && args[0] == "--fill-comparison")
{
    await FillMethodBenchmark.RunAsync(args[1], backend: Environment.GetEnvironmentVariable("LUMYTE_FILL_BACKEND") ?? "Wgpu");
    return;
}

if (args.Contains("--openfreemap", StringComparer.Ordinal))
{
    await OpenFreeMapSample.RunAsync(args);
    return;
}

bool desktop = args.Contains("desktop", StringComparer.Ordinal);
if (args.Any(argument => argument is not "headless" and not "desktop"))
{
    throw new ArgumentException("Use headless (bounded record-only smoke) or desktop (interactive).");
}

string directory = Path.Combine(Path.GetTempPath(), $"lumyte-maps-{Guid.NewGuid():N}");
Directory.CreateDirectory(directory);
try
{
    string file = Path.Combine(directory, "fixture.mvt");
    await File.WriteAllBytesAsync(file, LocalFixture.CreateTile());
    var files = new Dictionary<MapTileId, string>();
    for (int zoom = 0; zoom <= 2; zoom++)
    {
        int count = 1 << zoom;
        for (int x = 0; x < count; x++)
        {
            for (int y = 0; y < count; y++)
            {
                files.Add(new(zoom, x, y), file);
            }
        }
    }

    var registration = new LocalMvtRegistration("handmade", "v1", new MapTileLoadProfile("sample"), files);
    UiApplicationBuilder builder = UiApplication.CreateBuilder();
    if (desktop)
    {
        builder.UseDesktop(new() { Title = "Lumyte Maps — hand-authored fixture (no OSM data)", ClientSize = new(512, 256) });
    }
    else
    {
        builder.UseHeadless(new() { ClientSize = new(512, 256) });
    }

    builder.Services.AddMemoryManagement();
    builder.Services.AddSingleton(registration);
    builder.Services.AddResources(resources => resources.UseSource<LocalMvtSource>().AddSourcePipeline<MapTileContent, MvtResourceStage>());
    MapSampleContent? content = null;
    builder.UseContent(services => content = new MapSampleContent(services.GetRequiredService<ResourceManager>(), registration));
    await using UiApplication app = builder.Build();
    Task run = app.RunAsync();
    if (!desktop)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!await app.Dispatcher.InvokeAsync(() => content?.AdvanceSmokePath() == true, deadline.Token))
        {
            await Task.Delay(1, deadline.Token);
        }

        await app.StopAsync();
    }

    await run;
    Console.WriteLine(desktop ? "Map sample stopped cleanly." : "Map sample headless spatial path completed: actual tile arrivals, manager reclamation and orderly stop; record-only, no GPU pixel claim.");
}
finally
{
    Directory.Delete(directory, recursive: true);
}
```

## FillMethodBenchmark

<!-- lumyte:declarations -->

```csharp
using System.Numerics;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Wgpu;
using Lumyte.UI;
using Lumyte.UI.Automation;
using Lumyte.UI.SampleSupport;

namespace Lumyte.Maps.Sample;

internal static class FillMethodBenchmark
{
    internal static async Task RunAsync(string directory, IReadOnlyList<(string Phase, DrawList2D Source)>? captured = null, Vector2 capturedSize = default, bool staticOnly = false, bool gpuTimings = true, string backend = "Wgpu")
    {
        if (captured is not null && Environment.GetEnvironmentVariable("LUMYTE_FILL_PROGRESSIVE_COMPARE") == "1")
        {
            if (Environment.GetEnvironmentVariable("LUMYTE_FILL_PROGRESSIVE_PROFILE") == "1" && Environment.GetEnvironmentVariable("LUMYTE_FILL_GPU_TIMINGS") == "Compare")
            {
                try
                {
                    Environment.SetEnvironmentVariable("LUMYTE_FILL_GPU_TIMINGS", "0");
                    await ProgressiveFillBenchmark.RunAsync(Path.Combine(directory, "cpu"), captured, capturedSize, backend);
                    Environment.SetEnvironmentVariable("LUMYTE_FILL_GPU_TIMINGS", "1");
                    await ProgressiveFillBenchmark.RunAsync(Path.Combine(directory, "gpu"), captured, capturedSize, backend);
                }
                finally
                {
                    Environment.SetEnvironmentVariable("LUMYTE_FILL_GPU_TIMINGS", "Compare");
                }

                return;
            }

            await ProgressiveFillBenchmark.RunAsync(directory, captured, capturedSize, backend);
            return;
        }

        Directory.CreateDirectory(directory);
        string timingVariable = backend == "Direct3D12" ? "LUMYTE_DIRECT3D12_GPU_TIMINGS" : "LUMYTE_WGPU_GPU_TIMINGS";
        string? previous = Environment.GetEnvironmentVariable(timingVariable);
        string? timingOverride = Environment.GetEnvironmentVariable("LUMYTE_FILL_GPU_TIMINGS");
        if (timingOverride is not null)
        {
            gpuTimings = timingOverride == "1";
        }

        EventHandler<System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs>? diagnostic = null;
        if (backend == "Direct3D12" && Environment.GetEnvironmentVariable("LUMYTE_FILL_DIAGNOSTICS") == "1")
        {
            diagnostic = (_, args) =>
            {
                Console.Error.WriteLine(args.Exception);
                Console.Error.WriteLine(Environment.StackTrace);
            };
            AppDomain.CurrentDomain.FirstChanceException += diagnostic;
        }

        var results = new List<object>();
        bool valid = true;
        bool validationOnly = Environment.GetEnvironmentVariable("LUMYTE_FILL_VALIDATE_ONLY") == "1";
        try
        {
            (int, int, int, bool)[] workloads = captured is null ? [(768, 576, 1, true), (1536, 1152, 1, true), (1024, 768, 4, false)] : [((int)(capturedSize.X * 1.5f), (int)(capturedSize.Y * 1.5f), 1, true)];
            foreach ((int width, int height, int copies, bool mixed) in workloads)
            {
                string workload = $"{width}x{height}-{(mixed ? "mixed" : "fills")}-{copies}";
                var target = new DrawingTargetInfo2D { PixelScale = captured is null ? 1 : 1.5f, Description = new() { Width = (uint)width, Height = (uint)height, Format = Lumyte.Graphics.Abstractions.TextureFormat.Rgba8Srgb, Usage = Lumyte.Graphics.Abstractions.TextureUsage.RenderAttachment } };
                DrawList2D initial = captured?[0].Source ?? FillExperimentScenes2D.Create(width, height, Vector2.Zero, mixed: mixed, copies: copies);
                List<(string Phase, DrawList2D Source)> sources = captured?.ToList() ?? [];
                if (captured is null)
                {
                    sources.AddRange(Enumerable.Repeat(("static", initial), 6));
                    for (int index = 1; index <= 6; index++)
                    {
                        sources.Add(("pan", FillExperimentScenes2D.Create(width, height, new(index * 11.375f, -index * 3.125f), mixed: mixed, copies: copies)));
                    }

                    for (int index = 1; index <= 6; index++)
                    {
                        sources.Add(("zoom", FillExperimentScenes2D.Create(width, height, new(-17.25f, 8.125f), 1 + (index * 0.0375f), mixed, copies)));
                    }
                }

                SetTiming(Path.Combine(directory, "startup.jsonl"));
                using IDisposable deviceOwner = backend switch
                {
                    "Wgpu" => WgpuDevice.Create(),
                    "Direct3D12" => Direct3D12Device.Create(new() { AdapterIndex = uint.Parse(Environment.GetEnvironmentVariable("LUMYTE_D3D12_ADAPTER_INDEX") ?? "0", System.Globalization.CultureInfo.InvariantCulture), EnableDebugLayer = Environment.GetEnvironmentVariable("LUMYTE_FILL_DIAGNOSTICS") == "1" }),
                    _ => throw new ArgumentException("Choose Wgpu or Direct3D12."),
                };
                var device = (IGraphicDevice)deviceOwner;
                Console.WriteLine($"fill-backend: {backend}; device={device.GetType().FullName}");

                // Reference rendering may exceed the diagnostic query capacity.
                Environment.SetEnvironmentVariable(timingVariable, null);
                byte[][] references;
                int[] checkedFrames = staticOnly ? [0] : [0, 7, 11, 17];
                using (var baseline = new FillMethodRenderer2D(device, target, FillMethod2D.CpuScanline))
                {
                    var pixels = new List<byte[]>();
                    foreach (int index in checkedFrames)
                    {
                        pixels.Add((await baseline.RenderAsync(sources[index].Source)).Pixels);
                    }

                    references = pixels.ToArray();
                    await File.WriteAllBytesAsync(Path.Combine(directory, workload + "-reference.png"), UiSampleScreenshot.Encode((uint)width, (uint)height, references[0]));
                }

                FillMethod2D[] methods = Enum.GetValues<FillMethod2D>();
                string? selectedMethod = Environment.GetEnvironmentVariable("LUMYTE_FILL_METHOD");
                if (selectedMethod is not null)
                {
                    methods = [Enum.Parse<FillMethod2D>(selectedMethod, ignoreCase: true)];
                }

                int run = 0;
                bool compareBatching = Environment.GetEnvironmentVariable("LUMYTE_SCANLINE_COMPARE") == "1";
                bool compareRetention = Environment.GetEnvironmentVariable("LUMYTE_SCANLINE_RETAIN_COMPARE") == "1";
                bool compareRowPlans = Environment.GetEnvironmentVariable("LUMYTE_SCANLINE_ROW_PLAN_COMPARE") == "1";
                bool compareCpuPreparation = Environment.GetEnvironmentVariable("LUMYTE_FILL_CPU_PREPARATION_COMPARE") == "1";
                if ((compareCpuPreparation ? 1 : 0) + (compareBatching ? 1 : 0) + (compareRetention ? 1 : 0) + (compareRowPlans ? 1 : 0) > 1)
                {
                    throw new ArgumentException("Compare batching, geometry retention, row plans and CPU preparation in separate runs.");
                }

                IEnumerable<FillMethod2D> runs = validationOnly ? methods : methods.Concat(methods.Reverse());
                if (compareBatching || compareRetention || compareRowPlans || compareCpuPreparation)
                {
                    runs = Enumerable.Repeat(FillMethod2D.GpuScanline, 4);
                }

                foreach (FillMethod2D method in runs)
                {
                    int round = run++ / (compareBatching || compareRetention || compareRowPlans || compareCpuPreparation ? 1 : methods.Length);
                    bool scanlineBatched = !compareBatching || round == 1 || round == 2;
                    bool scanlineRetained = !compareRetention || round == 1 || round == 2;
                    bool scanlineRowPlans = compareRowPlans && (round == 1 || round == 2);
                    bool retainedCpuPreparation = !compareCpuPreparation || round == 1 || round == 2;
                    string label = $"{workload}-{method}-{round}";
                    using var renderer = new FillMethodRenderer2D(device, target, method, batchScanline: scanlineBatched, retainScanline: scanlineRetained, retainRowPlans: scanlineRowPlans, retainCpuPreparation: retainedCpuPreparation);
                    SetTiming(Path.Combine(directory, "startup.jsonl"));
                    var warmup = new List<object>();
                    foreach ((string phase, DrawList2D source) in validationOnly ? [] : sources)
                    {
                        FillMethodFrame2D frame = await renderer.RenderAsync(source, capturePixels: false);
                        warmup.Add(new { phase, frame.PrepareMilliseconds, frame.RecordMilliseconds, frame.UploadBytes, frame.Preparation });
                    }

                    // Return to static geometry before collecting the static interval.
                    if (!validationOnly)
                    {
                        await renderer.RenderAsync(initial, capturePixels: false);
                    }

                    string timing = Path.Combine(directory, label + ".jsonl");
                    File.WriteAllText(timing, string.Empty);
                    SetTiming(timing);
                    var measured = new List<object>();
                    foreach ((string phase, DrawList2D source) in validationOnly ? [] : sources)
                    {
                        object? argumentStatisticsBefore = device.GetType().GetProperty("ArgumentStatistics", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(device);
                        FillMethodFrame2D frame = await renderer.RenderAsync(source, capturePixels: false);
                        measured.Add(new { phase, frame.PrepareMilliseconds, frame.RecordMilliseconds, frame.SubmitWaitMilliseconds, frame.FrameMilliseconds, frame.UploadBytes, frame.DataBytes, frame.ScratchBytes, frame.GeometryCount, frame.Candidates, frame.Preparation, argumentStatisticsBefore, argumentStatistics = device.GetType().GetProperty("ArgumentStatistics", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(device) });
                        Console.WriteLine($"fill-method {label}/{phase}: frame={frame.FrameMilliseconds:F3}, prepare={frame.PrepareMilliseconds:F3}, submit={frame.SubmitWaitMilliseconds:F3} ms");
                    }

                    SetTiming(Path.Combine(directory, "startup.jsonl"));
                    var comparisons = new List<object>();
                    for (int index = 0; index < checkedFrames.Length; index++)
                    {
                        byte[] pixels = (await renderer.RenderAsync(sources[checkedFrames[index]].Source)).Pixels;
                        (double maximum, double mean, int large) = Compare(references[index], pixels);
                        bool passed = large == 0;
                        valid &= passed;
                        comparisons.Add(new { frame = checkedFrames[index], maximumLinearError = maximum, meanLinearError = mean, largeErrorChannels = large, passed });
                        if (round == 0 && index == 0)
                        {
                            await File.WriteAllBytesAsync(Path.Combine(directory, label + ".png"), UiSampleScreenshot.Encode((uint)width, (uint)height, pixels));
                        }

                        Console.WriteLine($"fill-pixels {label}/{checkedFrames[index]}: max={maximum:F6}, mean={mean:F8}, large={large}");
                    }

                    results.Add(new { backend, workload, method = method.ToString(), round, scanlineBatched, scanlineRetained, scanlineRowPlans, retainedCpuPreparation, width, height, copies, mixed, warmup, measured, comparisons, gpuTimings = timing });
                    await SaveAsync();
                }
            }

            await SaveAsync();
            if (!valid)
            {
                throw new InvalidOperationException("Fill comparisons exceeded the one-sample linear error tolerance; see results.json.");
            }
        }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException -= diagnostic;
            Environment.SetEnvironmentVariable(timingVariable, previous);
        }

        void SetTiming(string path) => Environment.SetEnvironmentVariable(timingVariable, gpuTimings ? path : null);

        async Task SaveAsync() => await File.WriteAllTextAsync(Path.Combine(directory, "results.json"), JsonSerializer.Serialize(new { backend, valid, validationOnly, gpuTimingsEnabled = gpuTimings, staticOnly, samplesPerPixel = 16, reference = "CPU scanline, flattened at 1/512 physical pixel; independent winding oracle is exercised by GPU tests", results }, new JsonSerializerOptions { WriteIndented = true }));
    }

    internal static async Task RunMapAsync(IUiAutomationHost host, Func<Task> waitForTiles, string directory)
    {
        var sources = new List<(string Phase, DrawList2D Source)>();
        Vector2 size = await host.RunOnUiThreadAsync(surface => surface.RootElement.Size);
        DrawList2D initial = await CaptureAsync();
        Directory.CreateDirectory(directory);
        var geometryChecks = new List<object>();
        foreach (FillPathCommand2D fill in initial.Commands.OfType<FillPathCommand2D>())
        {
            Matrix3x2 transform = fill.State.Transform * Matrix3x2.CreateScale(1.5f);
            Vector4[] edges = FillExperimentGeometry2D.Edges(fill.Path, transform).Where(edge => edge.Y != edge.W).ToArray();
            Vector4[] curves = FillExperimentGeometry2D.Curves(fill.Path, transform);
            bool allLines = fill.Path.Segments.All(segment => segment.Verb is PathVerb2D.Move or PathVerb2D.Line or PathVerb2D.Close);
            if (allLines && !edges.SequenceEqual(curves.Where((_, index) => index % 3 == 0)))
            {
                geometryChecks.Add(new { segments = fill.Path.Segments.Count, edges, curves });
            }
        }

        await File.WriteAllTextAsync(Path.Combine(directory, "inputs.json"), JsonSerializer.Serialize(new { fills = initial.Commands.OfType<FillPathCommand2D>().Count(), strokes = initial.Commands.OfType<StrokePathCommand2D>().Count(), geometryChecks }, new JsonSerializerOptions { WriteIndented = true, IncludeFields = true }));
        int movementSteps = Environment.GetEnvironmentVariable("LUMYTE_FILL_PROGRESSIVE_PROFILE") == "1" ? 60 : 6;
        sources.AddRange(Enumerable.Repeat(("static", initial), 6));
        await using (IUiAutomationInputLease lease = await host.AcquireInputAsync())
        {
            await DispatchAsync(UiPointerPhase.Down, new(500, 350));
            for (int index = 1; index <= movementSteps; index++)
            {
                await DispatchAsync(UiPointerPhase.Move, new(500 - (index * 72f / movementSteps), 350));
                await waitForTiles();
                sources.Add(("pan", await CaptureAsync()));
            }

            await DispatchAsync(UiPointerPhase.Move, new(500, 350));
            await DispatchAsync(UiPointerPhase.Up, new(500, 350));
            for (int index = 0; index < movementSteps; index++)
            {
                await host.RunOnUiThreadAsync(surface => lease.Dispatch(surface, new UiWheelInput(new(500, 350), new(0, 120f / movementSteps))));
                await waitForTiles();
                sources.Add(("zoom", await CaptureAsync()));
            }

            await host.RunOnUiThreadAsync(surface => lease.Dispatch(surface, new UiWheelInput(new(500, 350), new(0, -120))));
            await waitForTiles();

            async Task DispatchAsync(UiPointerPhase phase, Vector2 point) => await host.RunOnUiThreadAsync(surface => lease.Dispatch(surface, new UiPointerInput(lease.PointerId, phase, point)));
        }

        string[] backends = Environment.GetEnvironmentVariable("LUMYTE_FILL_BACKEND") switch
        {
            "Compare" => ["Wgpu", "Direct3D12"],
            "Direct3D12" => ["Direct3D12"],
            null or "Wgpu" => ["Wgpu"],
            _ => throw new ArgumentException("LUMYTE_FILL_BACKEND must be Wgpu, Direct3D12 or Compare."),
        };
        foreach (string backend in backends)
        {
            await RunAsync(backends.Length == 1 ? directory : Path.Combine(directory, backend), sources, size, backend: backend);
        }

        async Task<DrawList2D> CaptureAsync() => await host.RunOnUiThreadAsync(
            surface =>
        {
            surface.UpdateLayout();
            var canvas = new Canvas2D();
            canvas.Begin();
            surface.Record(canvas);
            return canvas.End();
        });
    }

    private static (double Maximum, double Mean, int Large) Compare(byte[] expected, byte[] actual)
    {
        double maximum = 0, sum = 0;
        int large = 0;
        for (int index = 0; index < expected.Length; index++)
        {
            double error = Math.Abs(Linear(expected[index], index % 4 == 3) - Linear(actual[index], index % 4 == 3));
            maximum = Math.Max(maximum, error);
            sum += error;
            if (error > (1.0 / 16) + 0.009)
            {
                large++;
            }
        }

        return (maximum, sum / expected.Length, large);
    }

    private static double Linear(byte value, bool alpha)
    {
        double channel = value / 255.0;
        return alpha ? channel : channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
    }
}
```

## FillMethodDesktopPreview

<!-- lumyte:declarations -->

```csharp
using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.UI.Application;

namespace Lumyte.Maps.Sample;

// Draws directly into the host intermediate; no readback or image upload for presentation.
internal sealed class FillMethodDesktopPreview(IGraphicDevice device, FillMethod2D method) : IUiDrawingPreview
{
    private static long _completedFrames;
    private readonly DrawingScenePlacementCache2D _placements = new();
    private FillMethodRenderer2D? _renderer;
    private ProgressiveFillRenderer2D? _progressive;
    private TextureDesc? _description;
    private float _pixelScale;
    private int _lastPending = -1;

    internal static bool IsSettled { get; private set; } = true;

    internal static ProgressiveFillFrame2D? LastFrame { get; private set; }

    internal static long CompletedFrames => Interlocked.Read(ref _completedFrames);

    public void Dispose()
    {
        _progressive?.Dispose();
        _renderer?.Dispose();
    }

    public async ValueTask<UiPreviewSubmit?> PrepareAsync(DrawingSnapshot2D scene, RenderTarget2D target, TextureBarrierDesc attachmentBarrier)
    {
        IGraphicsTexture texture = target.View.Texture;
        var description = new TextureDesc { Width = texture.Width, Height = texture.Height, Format = texture.Format, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        if (_description != description || _pixelScale != target.PixelScale)
        {
            _renderer?.Dispose();
            _progressive?.Dispose();
            _progressive = null;
            _renderer = null;
            _description = null;
            LastFrame = null;
            _lastPending = -1;
            var info = new DrawingTargetInfo2D { Description = description, PixelScale = target.PixelScale };
            if (method == FillMethod2D.GpuScanline && Environment.GetEnvironmentVariable("LUMYTE_PROGRESSIVE_DRAWING") != "0")
            {
                _progressive = new(
                    device,
                    info,
                    preparationMilliseconds: double.Parse(Environment.GetEnvironmentVariable("LUMYTE_PROGRESSIVE_PREPARE_MS") ?? "2", System.Globalization.CultureInfo.InvariantCulture),
                    maxResidentBytes: long.Parse(Environment.GetEnvironmentVariable("LUMYTE_2D_CACHE_GPU_BYTES") ?? "1073741824", System.Globalization.CultureInfo.InvariantCulture),
                    maxCpuResidentBytes: long.Parse(Environment.GetEnvironmentVariable("LUMYTE_2D_CACHE_CPU_BYTES") ?? "1073741824", System.Globalization.CultureInfo.InvariantCulture),
                    maxCachedAssets: int.Parse(Environment.GetEnvironmentVariable("LUMYTE_2D_CACHE_ENTRIES") ?? "1024", System.Globalization.CultureInfo.InvariantCulture));
                IsSettled = false;
            }
            else
            {
                _renderer = new(device, info, method);
                IsSettled = true;
            }

            _description = description;
            _pixelScale = target.PixelScale;
            Console.WriteLine($"fill-preview: {method}, {texture.Width}x{texture.Height}, DPI={target.PixelScale}, direct GPU target, strokes=GpuPatches, live window");
        }

        long placing = Stopwatch.GetTimestamp();
        IReadOnlyList<DrawingSceneEntry2D> entries = ((IDrawingSceneSource2D)scene).Entries;
        DrawList2D drawing = _placements.Get(entries);
        bool changed = _placements.Changed;

        double placementMilliseconds = Stopwatch.GetElapsedTime(placing).TotalMilliseconds;
        if (_progressive is not null)
        {
            ProgressiveFillFrame2D progressive = await _progressive.RenderToTargetAsync(drawing, target.View, attachmentBarrier, DrawingProgram2D.Linear(target.ClearColor));
            IsSettled = progressive.Complete;
            LastFrame = progressive;
            Interlocked.Increment(ref _completedFrames);
            if (_lastPending != progressive.PendingGroups)
            {
                _lastPending = progressive.PendingGroups;
                Console.WriteLine($"fill-progress: ready={progressive.CurrentGroups}/{progressive.DesiredGroups}; pending={progressive.PendingGroups}; deferred={progressive.DeferredGroups}; failed={progressive.FailedGroups}; complete={progressive.Complete}; error={progressive.Error}");
            }

            if (ProfileEvents.Log.IsEnabled())
            {
                ProfileEvents.Log.Frame(JsonSerializer.Serialize(new { changed, changeReason = _placements.ChangeReason, placementMilliseconds, progressive = true, frame = progressive with { Pixels = [] } }));
            }

            return null;
        }

        FillMethodFrame2D frame = await _renderer!.RenderToTargetAsync(drawing, target.View, attachmentBarrier, DrawingProgram2D.Linear(target.ClearColor));
        Interlocked.Increment(ref _completedFrames);
        if (ProfileEvents.Log.IsEnabled())
        {
            ProfileEvents.Log.Frame(JsonSerializer.Serialize(new { changed, changeReason = _placements.ChangeReason, placementMilliseconds, frame.PrepareMilliseconds, frame.RecordMilliseconds, frame.SubmitWaitMilliseconds, frame.FrameMilliseconds, frame.UploadBytes, frame.GeometryCount, frame.Candidates, frame.Preparation }));
        }

        return null;
    }

    internal static async Task WaitForSettledAsync(CancellationToken cancellationToken)
    {
        long after = Interlocked.Read(ref _completedFrames) + 2;
        long started = Stopwatch.GetTimestamp();
        while (Interlocked.Read(ref _completedFrames) < after || !IsSettled)
        {
            if (Stopwatch.GetElapsedTime(started).TotalSeconds > 30)
            {
                throw new TimeoutException($"Drawing did not settle: pending={LastFrame?.PendingGroups}, deferred={LastFrame?.DeferredGroups}, failed={LastFrame?.FailedGroups}, error={LastFrame?.Error}.");
            }

            await Task.Delay(16, cancellationToken);
        }
    }

    [EventSource(Name = "Lumyte-Maps-Fill-Preview")]
    private sealed class ProfileEvents : EventSource
    {
        internal static readonly ProfileEvents Log = new();

        [Event(1, Level = EventLevel.Informational)]
        public void Frame(string json) => WriteEvent(1, json);
    }
}
```

## MapDetail

<!-- lumyte:declarations -->

```csharp
namespace Lumyte.Maps.Sample;

internal enum MapDetail
{
    Base,
    Geometry,
    Labels,
    Dense,
    MapLibre,
}
```

## MapDetailBenchmark

<!-- lumyte:declarations -->

```csharp
using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using Lumyte.Graphics.Drawing2D;
using Lumyte.UI.Automation;

namespace Lumyte.Maps.Sample;

internal static class MapDetailBenchmark
{
    internal static async Task RunAsync(IUiAutomationHost host, MapSession map, Action<MapDetail> setDetail, Func<Task> waitForTiles, OnlineLabelCatalog labels, string directory, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(directory);
        var summaries = new List<object>();
        var failures = new List<object>();
        foreach (MapDetail detail in Enum.GetValues<MapDetail>())
        {
            await host.RunOnUiThreadAsync(
                _ =>
            {
                setDetail(detail);
                return true;
            },
                cancellationToken);
            await waitForTiles();
            (DrawList2D drawing, Vector2 size, object statistics) = await host.RunOnUiThreadAsync(
                surface =>
            {
                long started = Stopwatch.GetTimestamp();
                surface.UpdateLayout();
                var canvas = new Canvas2D();
                canvas.Begin();
                surface.Record(canvas);
                DrawList2D drawing = canvas.End();
                double record = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                object stats = new
                {
                    detail = detail.ToString(),
                    acceptedLabels = map.LastRecordedLabels,
                    visibleTiles = map.VisibleTiles.Count,
                    readyTiles = map.ReadyVisibleTiles,
                    labels.PreparedNames,
                    labels.ShapingMilliseconds,
                    recordMilliseconds = record,
                    commands = drawing.Commands.Count,
                    fills = drawing.Commands.OfType<FillPathCommand2D>().Count(),
                    strokes = drawing.Commands.OfType<StrokePathCommand2D>().Count(),
                    fillSegments = drawing.Commands.OfType<FillPathCommand2D>().Sum(fill => fill.Path.Segments.Count),
                };
                return (drawing, surface.RootElement.Size, stats);
            },
                cancellationToken);
            summaries.Add(statistics);
            await File.WriteAllTextAsync(Path.Combine(directory, "details.json"), JsonSerializer.Serialize(summaries, new JsonSerializerOptions { WriteIndented = true }), cancellationToken);
            Console.WriteLine($"detail-input: {JsonSerializer.Serialize(statistics)}");
            try
            {
                await FillMethodBenchmark.RunAsync(Path.Combine(directory, detail.ToString()), Enumerable.Repeat(("static", drawing), 3).ToArray(), size, staticOnly: true, gpuTimings: false);
            }
            catch (InvalidOperationException error) when (error.Message.StartsWith("Fill comparisons exceeded", StringComparison.Ordinal))
            {
                failures.Add(new { detail = detail.ToString(), error = error.Message });
                Console.WriteLine($"detail-validation-failed: {detail}; see per-method pixel comparisons.");
            }

            await File.WriteAllTextAsync(Path.Combine(directory, "validation-failures.json"), JsonSerializer.Serialize(failures, new JsonSerializerOptions { WriteIndented = true }), cancellationToken);
        }
    }
}
```

## MapDrawingContentProfile

<!-- lumyte:declarations -->

```csharp
using System.Diagnostics;
using System.Text.Json;
using Lumyte.Graphics.Drawing2D;
using Lumyte.UI.Automation;

namespace Lumyte.Maps.Sample;

/// <summary>Measures CPU recording only, after bounded asynchronous content preparation.</summary>
internal static class MapDrawingContentProfile
{
    internal static async Task RunAsync(IUiAutomationHost host, MapSession map, string output, CancellationToken cancellationToken)
    {
        int stable = 0;
        for (int attempt = 0; attempt < 1000 && stable < 4; attempt++)
        {
            bool ready = await host.RunOnUiThreadAsync(
                _ =>
            {
                Record();
                map.Advance();
                return map.PendingDrawingBuilds == 0;
            },
                cancellationToken);
            stable = ready ? stable + 1 : 0;
            await Task.Delay(10, cancellationToken);
        }

        object result = await host.RunOnUiThreadAsync(
            _ =>
        {
            MapCamera original = map.Camera;
            var samples = new List<object>();
            foreach (string phase in new[] { "static", "pan", "zoom" })
            {
                for (int index = 0; index < 32; index++)
                {
                    map.SetCamera(original);
                    if (phase == "pan")
                    {
                        map.Pan(new(index * .5f, index * .25f));
                    }
                    else if (phase == "zoom")
                    {
                        map.SetCamera(original with { Zoom = original.Zoom + (index * .002) });
                    }

                    long bytes = GC.GetAllocatedBytesForCurrentThread();
                    long started = Stopwatch.GetTimestamp();
                    DrawList2D drawing = Record();
                    double milliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                    long allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
                    samples.Add(new { phase, index, milliseconds, allocatedBytes = allocated, directCommands = drawing.Count, leafCommands = drawing.Commands.Count, labels = map.LastRecordedLabels });
                }
            }

            map.SetCamera(original);
            Record();
            return (object)new { scope = "MapSession.Record CPU only; no GPU/FPS claim", map.ReadyDrawingContents, map.PendingDrawingBuilds, map.RetainedDrawingCpuBytes, map.DrawingBuildReservedBytes, drawingError = map.DrawingBuildError?.Message, samples };
        },
            cancellationToken);
        string json = JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(output, json, cancellationToken);
        Console.WriteLine($"drawing-content-profile: {output}");

        DrawList2D Record()
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            map.Record(canvas);
            return canvas.End();
        }
    }
}
```

## MapGpuBenchmark

<!-- lumyte:declarations -->

```csharp
using System.Diagnostics;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Wgpu;
using Lumyte.UI.Automation;

namespace Lumyte.Maps.Sample;

// Explicit real-GPU diagnostic, never part of networked CI. Both routes use
// exactly the same immutable commands; every frame rerasterizes the geometry.
internal static class MapGpuBenchmark
{
    private const int Frames = 3;

    internal static async Task RunAsync(IUiAutomationHost automation, string directory, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(directory);
        string? previous = Environment.GetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS");
        string? reference = Environment.GetEnvironmentVariable("LUMYTE_MAPS_BENCHMARK_REFERENCE");
        using JsonDocument? baseline = reference is null ? null : JsonDocument.Parse(await File.ReadAllTextAsync(reference, cancellationToken));
        Environment.SetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS", Path.Combine(directory, "startup.jsonl"));
        try
        {
            using var device = WgpuDevice.Create();
            DrawList2D source = await automation.RunOnUiThreadAsync(
                surface =>
            {
                surface.UpdateLayout();
                var canvas = new Canvas2D();
                canvas.Begin();
                surface.Record(canvas);
                return canvas.End();
            },
                cancellationToken);
            Vector2 size = await automation.RunOnUiThreadAsync(surface => surface.RootElement.Size, cancellationToken);
            var results = new List<object>();
            foreach (string layer in new[] { "water", "roads", "all" })
            {
                foreach (string motion in new[] { "static", "pan" })
                {
                    string[] expected = new string[Frames];
                    if (baseline is not null)
                    {
                        JsonElement row = baseline.RootElement.GetProperty("results").EnumerateArray().Single(row => row.GetProperty("label").GetString() == $"{layer}-{motion}-linear");
                        expected = row.GetProperty("pixelHashes").EnumerateArray().Select(hash => hash.GetString()!).ToArray();
                        if (expected.Length != Frames)
                        {
                            throw new InvalidDataException("The reference must have the same frame count.");
                        }
                    }

                    foreach (bool indexed in baseline is null ? new[] { false, true } : new[] { true })
                    {
                        AppContext.SetSwitch("Lumyte.Drawing2D.DisableGeometryIndex", !indexed);
                        string label = $"{layer}-{motion}-{(indexed ? "indexed" : "linear")}";
                        string path = Path.Combine(directory, label + ".jsonl");
                        File.WriteAllText(path, string.Empty);
                        Environment.SetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS", path);
                        double[] frameWall = new double[Frames];
                        for (int frame = 0; frame < Frames; frame++)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            DrawList2D drawing = SelectionCanvas.Select(source, layer, motion == "pan" ? new(frame * 0.5f, frame * 0.25f) : Vector2.Zero);
                            if (frame == 0 && motion == "static")
                            {
                                DrawingRecordCompilation2D geometry = DrawingRecordCompiler2D.Compile(drawing, new() { Description = new() { Width = (uint)size.X, Height = (uint)size.Y, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource }, PixelScale = 1 }, device.Caps);
                                var records = geometry.Pages.SelectMany(p => p.Records.Select(r => new { r.Kind, r.Mode, r.PayloadCount, r.DeviceBounds, index = (r.Mode & GeometryIndex2D.Indexed) != 0 ? p.Numeric[(int)r.PayloadOffset16 + 1] : default }));
                                await File.WriteAllTextAsync(Path.Combine(directory, label + "-geometry.json"), JsonSerializer.Serialize(records, new JsonSerializerOptions { IncludeFields = true }), cancellationToken);
                            }

                            long start = Stopwatch.GetTimestamp();
                            byte[] pixels = await RenderAsync(device, drawing, (uint)size.X, (uint)size.Y);
                            frameWall[frame] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                            string hash = Convert.ToHexString(SHA256.HashData(pixels));
                            if (!indexed)
                            {
                                expected[frame] = hash;
                            }
                            else if (expected[frame] != hash)
                            {
                                throw new InvalidOperationException($"Geometry-index pixel mismatch: {label}, frame {frame}.");
                            }
                        }

                        double[] gpu = File.ReadLines(path).Select(line =>
                        {
                            using var row = JsonDocument.Parse(line);
                            return row.RootElement.GetProperty("totalMilliseconds").GetDouble();
                        }).ToArray();
                        if (gpu.Length != Frames || gpu.Any(value => !double.IsFinite(value) || value <= 0))
                        {
                            throw new InvalidOperationException("Missing or invalid native GPU timing samples.");
                        }

                        results.Add(new { label, gpuMilliseconds = gpu, gpuMean = gpu.Average(), gpuMax = gpu.Max(), frameWallMilliseconds = frameWall, pixelHashes = expected });
                        Console.WriteLine($"{label}: GPU mean {gpu.Average():F3} ms, max {gpu.Max():F3} ms; {Frames} frames, pixels checked.");
                    }
                }
            }

            await File.WriteAllTextAsync(Path.Combine(directory, "results.json"), JsonSerializer.Serialize(new { width = size.X, height = size.Y, baselineReference = reference, results }, new JsonSerializerOptions { WriteIndented = true }), cancellationToken);
        }
        finally
        {
            AppContext.SetSwitch("Lumyte.Drawing2D.DisableGeometryIndex", false);
            Environment.SetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS", previous);
        }
    }

    private static async Task<byte[]> RenderAsync(IGraphicDevice device, DrawList2D drawing, uint width, uint height)
    {
        using IGraphicsTexture target = device.CreateTexture(new() { Width = width, Height = height, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource });
        using IGraphicsTextureView view = target.CreateView();
        using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault());
        using PreparedDraw2D prepared = await renderer.PrepareAsync(drawing, new() { View = view, PixelScale = 1, LoadOp = AttachmentLoadOp.Clear, ClearColor = new(1, 1, 1, 1) });
        uint alignment = device.GetTextureCopyLayout(TextureFormat.Rgba8Srgb).BytesPerRowAlignment;
        uint pitch = (((width * 4) + alignment - 1) / alignment) * alignment;
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = pitch * height, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        var color = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorRead | ResourceAccess.ColorWrite);
        var copy = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead);
        commands.Barrier(new TextureBarrierDesc { Texture = target, Range = new(0, 1, 0, 1), Before = default, After = color, BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment });
        prepared.Record(commands);
        commands.Barrier(new TextureBarrierDesc { Texture = target, Range = new(0, 1, 0, 1), Before = color, After = copy, BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource });
        commands.CopyTextureToBuffer(new() { Texture = target, Width = width, Height = height }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = pitch, RowsPerImage = height });
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
        await readback.MapAsync();
        byte[] padded = new byte[readback.Count];
        readback.CopyTo(padded);
        readback.Unmap();
        byte[] pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            padded.AsSpan((int)(y * pitch), (int)(width * 4)).CopyTo(pixels.AsSpan((int)(y * width * 4)));
        }

        return pixels;
    }

    private sealed class SelectionCanvas : DrawingCanvas2D
    {
        internal static DrawList2D Select(DrawList2D source, string layer, Vector2 offset)
        {
            var canvas = new SelectionCanvas();
            canvas.Begin();
            foreach (DrawingCommand2D command in source.Commands)
            {
                bool geometry = command is FillPathCommand2D or StrokePathCommand2D;
                if ((layer == "water" && command is not FillPathCommand2D) || (layer == "roads" && command is not StrokePathCommand2D))
                {
                    continue;
                }

                canvas.AddCommand(geometry ? command with { State = command.State with { Transform = command.State.Transform * Matrix3x2.CreateTranslation(offset) } } : command);
            }

            return canvas.CompleteRecording();
        }
    }
}
```

## MapInputProfile

<!-- lumyte:declarations -->

```csharp
using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.Text.Json;
using Lumyte.UI;
using Lumyte.UI.Automation;

namespace Lumyte.Maps.Sample;

/// <summary>Replays a fixed logical pointer path through normal UI dispatch, without OS mouse input.</summary>
internal static class MapInputProfile
{
    internal static async Task RunAsync(IUiAutomationHost host, Func<MapCamera> camera, string output, CancellationToken cancellationToken)
    {
        int steps = int.TryParse(Environment.GetEnvironmentVariable("LUMYTE_MAP_INPUT_STEPS"), out int requestedSteps) ? requestedSteps : 60;
        double idleSeconds = double.TryParse(Environment.GetEnvironmentVariable("LUMYTE_MAP_INPUT_IDLE_SECONDS"), System.Globalization.CultureInfo.InvariantCulture, out double requestedIdle) ? requestedIdle : 2;
        if (steps <= 0 || !double.IsFinite(idleSeconds) || idleSeconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(output), "Profile steps and idle duration must be positive.");
        }

        const double IntervalMilliseconds = 1000.0 / 60;
        long startedTimestamp = Stopwatch.GetTimestamp();
        var clock = Stopwatch.StartNew();
        var samples = new List<InputSample>();
        using var frames = new DesktopFrames();
        await using IUiAutomationInputLease lease = await host.AcquireInputAsync(cancellationToken);
        MapCamera before = await host.RunOnUiThreadAsync(_ => camera(), cancellationToken);
        Phase("idle-before");
        await Task.Delay(TimeSpan.FromSeconds(idleSeconds), cancellationToken);
        Phase("drag");
        await DispatchAsync(UiPointerPhase.Down, 320, 240, 0);
        double dragStart = clock.Elapsed.TotalMilliseconds;
        for (int step = 1; step <= steps; step++)
        {
            // Fixed event count and coordinates; slow dispatch stretches time rather than dropping inputs.
            double due = dragStart + (step * IntervalMilliseconds);
            double remaining = due - clock.Elapsed.TotalMilliseconds;
            if (remaining > 0)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(remaining), cancellationToken);
            }

            double offset = step <= steps / 2 ? step * 2 : (steps - step) * 2;
            await DispatchAsync(UiPointerPhase.Move, 320 + offset, 240 + (offset / 2), step);
        }

        await DispatchAsync(UiPointerPhase.Up, 320, 240, steps + 1);
        Phase("idle-after");
        await Task.Delay(TimeSpan.FromSeconds(idleSeconds), cancellationToken);
        MapCamera after = await host.RunOnUiThreadAsync(_ => camera(), cancellationToken);
        bool moved = samples.Any(sample => Math.Abs(sample.Camera.Longitude - before.Longitude) > 0.000001);
        bool restored = Math.Abs(after.Longitude - before.Longitude) < 0.000001
            && Math.Abs(after.Latitude - before.Latitude) < 0.000001;
        Phase("complete");
        string json = JsonSerializer.Serialize(
            new
            {
                scenario = "pointer-pan-return-v1",
                targetHz = 60,
                steps,
                idleSeconds,
                before,
                after,
                moved,
                restored,
                elapsedMilliseconds = clock.Elapsed.TotalMilliseconds,
                startedTimestamp,
                timestampFrequency = Stopwatch.Frequency,
                samples,
                desktopFrames = frames.Snapshot(),
                desktopCounters = frames.CounterSnapshot(),
                graphStages = frames.GraphSnapshot(),
            },
            new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(output, json, cancellationToken);
        if (!moved || !restored)
        {
            throw new InvalidOperationException("Injected drag did not move and restore the map camera; see the input profile JSON.");
        }

        async Task DispatchAsync(UiPointerPhase phase, double x, double y, int step)
        {
            long queuedTimestamp = Stopwatch.GetTimestamp();
            double queued = clock.Elapsed.TotalMilliseconds;
            InputSample sample = await host.RunOnUiThreadAsync(
                surface =>
            {
                bool consumed = lease.Dispatch(surface, new UiPointerInput(lease.PointerId, phase, new((float)x, (float)y)));
                return new InputSample(step, phase.ToString(), x, y, queued, clock.Elapsed.TotalMilliseconds, consumed, camera(), queuedTimestamp, Stopwatch.GetTimestamp());
            },
                cancellationToken);
            samples.Add(sample);
        }

        void Phase(string name)
        {
            MapInputProfileEvents.Log.Phase(name);
            frames.Phase = name;
            Console.WriteLine($"Map input profile: {name} ({clock.Elapsed.TotalMilliseconds:F1} ms)");
        }
    }

    private sealed record InputSample(int Step, string Phase, double X, double Y, double QueuedMilliseconds, double DispatchedMilliseconds, bool Consumed, MapCamera Camera, long QueuedTimestamp, long DispatchedTimestamp);

    private sealed class DesktopFrames : EventListener
    {
        private readonly object _gate = new();
        private readonly Dictionary<(string Source, long Span), (long Started, string Phase, int Stage)> _pending = [];
        private readonly List<object> _frames = [];
        private readonly List<object> _graph = [];
        private readonly List<object> _counters = [];

        internal string Phase { get; set; } = "warmup";

        internal object[] Snapshot()
        {
            lock (_gate)
            {
                return _frames.ToArray();
            }
        }

        internal object[] CounterSnapshot()
        {
            lock (_gate)
            {
                return _counters.ToArray();
            }
        }

        internal object[] GraphSnapshot()
        {
            lock (_gate)
            {
                return _graph.ToArray();
            }
        }

        protected override void OnEventSourceCreated(EventSource source)
        {
            if (source.Name is "Lumyte-UI-Application-Profiling" or "Lumyte-RenderGraph-Profiling")
            {
                EnableEvents(source, EventLevel.Informational, (EventKeywords)(source.Name == "Lumyte-UI-Application-Profiling" ? 6 : 2));
            }
        }

        protected override void OnEventWritten(EventWrittenEventArgs data)
        {
            bool graph = data.EventSource.Name == "Lumyte-RenderGraph-Profiling";
            if (data.Payload is not { Count: >= 5 } payload || payload[2] is not long span || payload[4] is not int stage || (!graph && stage is not (8 or 9 or 10 or 11 or 12 or 13 or 14 or 15 or 16 or 17 or 18 or 19 or 20 or 22 or 34 or 35)))
            {
                return;
            }

            lock (_gate)
            {
                if (!graph && data.EventId == 3 && payload.Count >= 7 && stage is 8 or 34 or 35)
                {
                    _counters.Add(new { phase = Phase, frameId = payload[1], spanId = span, stage, counterId = payload[5], value = payload[6], timestamp = Stopwatch.GetTimestamp() });
                }
                else if (data.EventId == 1)
                {
                    _pending[(data.EventSource.Name, span)] = (Stopwatch.GetTimestamp(), Phase, stage);
                }
                else if (data.EventId == 2 && _pending.Remove((data.EventSource.Name, span), out (long Started, string Phase, int Stage) start))
                {
                    (graph ? _graph : _frames).Add(new { phase = start.Phase, frameId = payload[1], spanId = span, parentSpanId = payload[3], stage, milliseconds = Stopwatch.GetElapsedTime(start.Started).TotalMilliseconds, finishedTimestamp = Stopwatch.GetTimestamp() });
                }
            }
        }
    }

    [EventSource(Name = "Lumyte-Maps-Input-Profiling")]
    private sealed class MapInputProfileEvents : EventSource
    {
        internal static readonly MapInputProfileEvents Log = new();

        [Event(1, Level = EventLevel.Informational)]
        public void Phase(string name) => WriteEvent(1, name);
    }
}
```

## MapNavigationCheck

<!-- lumyte:declarations -->

```csharp
using System.Numerics;
using System.Text.Json;
using Lumyte.UI;
using Lumyte.UI.Automation;

namespace Lumyte.Maps.Sample;

internal static class MapNavigationCheck
{
    internal static async Task RunAsync(IUiAutomationHost host, MapSession map, UiAutomationPage page, Func<Task> waitForTiles, string directory, CancellationToken cancellationToken, Func<Task>? waitForDrawing, MapSceneDiagnostics diagnostics)
    {
        Directory.CreateDirectory(directory);
        var states = new List<object>();
        await using IUiAutomationInputLease lease = await host.AcquireInputAsync(cancellationToken);
        await CaptureAsync("initial");
        if (Environment.GetEnvironmentVariable("LUMYTE_MAP_CACHE_REVISIT") == "1")
        {
            MapCamera origin = await host.RunOnUiThreadAsync(_ => map.Camera, cancellationToken);
            await DragAsync(-960);
            await waitForTiles();
            await CaptureAsync("cache-away");
            long? visibleRenders = diagnostics.LastVisibleRenders;
            long beforeReturn = FillMethodDesktopPreview.LastFrame?.PreparationBuilds ?? 0;
            long uploadsBeforeReturn = FillMethodDesktopPreview.LastFrame?.TotalUploadBytes ?? 0;
            await host.RunOnUiThreadAsync(
                _ =>
            {
                map.SetCamera(origin);
                return true;
            },
                cancellationToken);
            await waitForTiles();
            await CaptureAsync("cache-return");
            if (visibleRenders is { } before)
            {
                if (diagnostics.LastVisibleRenders != before)
                {
                    throw new InvalidOperationException("The return trip started new renders for previously visible tiles.");
                }

                Console.WriteLine("cache-return: the ring supplied all visible tiles.");
            }
            else
            {
                ProgressiveCacheReturn(beforeReturn, uploadsBeforeReturn);
            }
        }

        if (int.TryParse(Environment.GetEnvironmentVariable("LUMYTE_MAP_PAN_STRESS"), out int cycles))
        {
            cycles = Math.Clamp(cycles, 1, 128);
            Vector2[] moves = [new(-960, 0), new(1920, 0), new(-960, 0), new(0, -768), new(0, 1536), new(0, -768), new(-4096, -2048), new(4096, 2048)];
            MapCamera origin = await host.RunOnUiThreadAsync(_ => map.Camera, cancellationToken);
            for (int cycle = 0; cycle < cycles; cycle++)
            {
                foreach (Vector2 move in moves)
                {
                    await host.RunOnUiThreadAsync(
                        surface =>
                    {
                        var start = new Vector2(500, 350);
                        lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Down, start));
                        lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Move, start + move));
                        lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Up, start + move));
                        return true;
                    },
                        cancellationToken);
                    await Task.Delay(16, cancellationToken);
                }

                Console.WriteLine($"pan-stress: cycle={cycle + 1}/{cycles}; pans={(cycle + 1) * moves.Length}");
            }

            await host.RunOnUiThreadAsync(
                _ =>
            {
                map.SetCamera(origin);
                return true;
            },
                cancellationToken);
            await waitForTiles();
            await CaptureAsync("stress-restored");
        }

        await DragAsync(-520);
        await waitForTiles();
        await CaptureAsync("new-tiles");
        await DragAsync(520);
        await waitForTiles();
        await WheelAsync(320);
        await waitForTiles();
        await CaptureAsync("zoom-12");
        await WheelAsync(-160);
        await waitForTiles();
        await CaptureAsync("zoom-13");
        await WheelAsync(-160);
        await waitForTiles();
        await CaptureAsync("zoom-14");
        await DragAsync(-4096);
        await CaptureAsync("outside-registration");
        await DragAsync(4096);
        await waitForTiles();
        await CaptureAsync("restored");
        await File.WriteAllTextAsync(Path.Combine(directory, "navigation.json"), JsonSerializer.Serialize(states, new JsonSerializerOptions { WriteIndented = true }), cancellationToken);

        async Task DragAsync(float delta)
        {
            await host.RunOnUiThreadAsync(
                surface =>
            {
                var start = new Vector2(500, 350);
                lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Down, start));
                lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Move, start + new Vector2(delta, 0)));
                lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Up, start + new Vector2(delta, 0)));
                return true;
            },
                cancellationToken);
        }

        async Task WheelAsync(float delta) => await host.RunOnUiThreadAsync(surface => lease.Dispatch(surface, new UiWheelInput(new(500, 350), new(0, delta))), cancellationToken);

        async Task CaptureAsync(string name)
        {
            if (waitForDrawing is not null)
            {
                await waitForDrawing();
            }

            object state = await host.RunOnUiThreadAsync(
                _ => new
                {
                    name,
                    map.Camera,
                    map.SourceZoom,
                    map.ReadyVisibleTiles,
                    visible = map.VisibleTiles,
                    map.InFlightTiles,
                    visibleRenders = diagnostics.LastVisibleRenders,
                    drawing = FillMethodDesktopPreview.LastFrame is { } frame ? new { frame.DesiredGroups, frame.VisibleGroups, frame.CurrentGroups, frame.PendingGroups, frame.DeferredGroups, frame.FailedGroups, frame.Complete, frame.Error, frame.CpuResidentBytes, frame.ResidentBytes, frame.CachedAssets, frame.CachedPreparingAssets, frame.CacheHits, frame.CacheEvictions, frame.PreparationBuilds, frame.UploadBytes, frame.TotalUploadBytes } : null,
                    failures = map.Failures.Select(failure => failure.ToString()).ToArray(),
                },
                cancellationToken);
            byte[] png = await page.ScreenshotAsync(cancellationToken);
            await File.WriteAllBytesAsync(Path.Combine(directory, name + ".png"), png, cancellationToken);
            states.Add(state);
            Console.WriteLine($"navigation-check: {JsonSerializer.Serialize(state)}");
        }

        void ProgressiveCacheReturn(long beforeReturn, long uploadsBeforeReturn)
        {
            long added = FillMethodDesktopPreview.LastFrame!.PreparationBuilds - beforeReturn;
            long uploaded = FillMethodDesktopPreview.LastFrame.TotalUploadBytes - uploadsBeforeReturn;
            Console.WriteLine($"cache-return: builds={added}; uploads={uploaded}; hits={FillMethodDesktopPreview.LastFrame.CacheHits}");
            if (added != 0 || uploaded != 0)
            {
                throw new InvalidOperationException("The warm cache return rebuilt or uploaded drawing assets.");
            }
        }
    }
}
```

## MapSampleContent

<!-- lumyte:declarations -->

```csharp
using Lumyte.Graphics.Drawing2D;
using Lumyte.Maps.Mvt;
using Lumyte.Maps.UI;
using Lumyte.Resources;
using Lumyte.UI.Application;

namespace Lumyte.Maps.Sample;

/// <summary>Owns one CPU-only map session through the public application lifetime hooks.</summary>
public sealed class MapSampleContent : IUiApplicationContent, IUiApplicationGraphicsContent
{
    private readonly MapSession _map;
    private int _smokeStep = -1;

    /// <summary>Initializes a new instance of the <see cref="MapSampleContent"/> class.</summary>
    /// <param name="resources">Borrowed application manager.</param>
    /// <param name="registration">Explicit local fixture source registration.</param>
    public MapSampleContent(ResourceManager resources, LocalMvtRegistration registration)
    {
        var style = new MapStyle(MvtDecoder.SchemaId, "sample-v1", new(0.94f, 0.93f, 0.88f, 1), [
            new("water", new(0.2f, 0.5f, 0.8f, 0.6f)),
            new("buildings", new(0.7f, 0.3f, 0.2f, 0.7f)),
            new("roads", new(0.2f, 0.2f, 0.2f, 1), new StrokeStyle2D { Width = 12 }),
            new("roads", new(1, 0.9f, 0.6f, 1), new StrokeStyle2D { Width = 7 }),
        ]);
        _map = new(resources, new FixtureTileSet(registration), style, new MapSessionOptions { MaxResidentTiles = 8, MaxPrefetchTiles = 2 });
        _map.SetCamera(new(0, 0, 0));
    }

    /// <summary>Gets the current interaction camera for the bounded smoke oracle.</summary>
    public MapCamera Camera => _map.Camera;

    /// <summary>Gets a value indicating whether the local tile was adopted for the bounded smoke oracle.</summary>
    public bool HasLoadedTile => _map.PublishedTiles > 0;

    /// <inheritdoc/>
    public bool IsStopped => _map.IsStopped;

    /// <summary>Advances a deterministic local path after demand settles; headless smoke verifies real manager reclamation.</summary>
    /// <returns>Whether all sixteen tile centers and a revisit were observed, with actual cleanup.</returns>
    public bool AdvanceSmokePath()
    {
        if (_smokeStep >= 0)
        {
            _map.Advance();
            if (_map.VisibleTiles.Count == 0)
            {
                return false;
            }
        }

        if (_map.Failures.Count != 0 || _map.MaintenanceFailure is not null)
        {
            throw new InvalidOperationException("Spatial sample resource processing failed.");
        }

        if (_smokeStep >= 0 && (_map.PendingTiles != 0 || _map.InFlightTiles != 0 || _map.IsMaintenanceInFlight
            || _map.ReadyVisibleTiles != _map.VisibleTiles.Count))
        {
            return false;
        }

        if (_smokeStep == 16)
        {
            if (_map.ReleasedGenerationCount == 0)
            {
                throw new InvalidOperationException("The bounded path must actually reclaim unused Manager generations.");
            }

            return true;
        }

        _smokeStep++;
        int index = _smokeStep % 16;
        double longitude = -135 + (90 * (index % 4));
        double y = ((index / 4) + 0.5) / 4;
        double latitude = Math.Atan(Math.Sinh(Math.PI * (1 - (2 * y)))) * 180 / Math.PI;
        _map.SetCamera(new(longitude, latitude, 2));
        return false;
    }

    /// <inheritdoc/>
    public ValueTask InitializeAsync(UiApplicationWindowContext context, CancellationToken cancellationToken) =>
        context.View.SetInitialRootAsync(new MapView { Session = _map, ClipToBounds = true, TestId = "map" }, cancellationToken);

    /// <inheritdoc/>
    public void Advance() => _map.Advance();

    /// <inheritdoc/>
    public void BeginStop() => _map.BeginStop();

    /// <inheritdoc/>
    public ValueTask RetireAsync() => _map.DisposeAsync();

    /// <inheritdoc/>
    public ValueTask ReleaseAsync() => ValueTask.CompletedTask;

    /// <inheritdoc/>
    public ValueTask RebuildGraphicsAsync(UiApplicationWindowContext context) => ValueTask.CompletedTask;

    private sealed class FixtureTileSet(LocalMvtRegistration registration) : MapTileSet(
        "handmade", "v1", MvtDecoder.SchemaId, 0, 2, "Hand-authored Lumyte fixture; no OSM data", registration.Profile)
    {
        public override ResourceKey<MapTileContent> GetKey(MapTileId id) => registration.GetKey(id);
    }
}
```

## MapSceneDiagnostics

<!-- lumyte:declarations -->

```csharp
using System.Diagnostics;
using System.Text.Json;
using Lumyte.Graphics.Text;
using Lumyte.Maps.UI;

namespace Lumyte.Maps.Sample;

/// <summary>Collects presentation statistics without participating in rendering.</summary>
internal sealed class MapSceneDiagnostics
{
    private readonly string? _diagnostics = Environment.GetEnvironmentVariable("LUMYTE_MAP_DESKTOP_DIAGNOSTICS");
    private Exception? _lastError;
    private long _frames;
    private MapTileFrame? _lastFrame;

    internal string? Variant { get; } = Environment.GetEnvironmentVariable("LUMYTE_MAP_DESKTOP_VARIANT");

    internal long? LastVisibleRenders => Volatile.Read(ref _lastFrame)?.VisibleRenders;

    internal void Record(MapTilePresentation presentation)
    {
        MapTileFrame tiles = presentation.Tiles;
        if (tiles.Error is not null && tiles.Error != _lastError)
        {
            Console.Error.WriteLine($"scene-map: tile preparation failed: {tiles.Error}");
        }

        _lastError = tiles.Error;
        Volatile.Write(ref _lastFrame, tiles);
        long number = Interlocked.Increment(ref _frames);
        double total = Stopwatch.GetElapsedTime(presentation.Timing.Started, presentation.Timing.Completed).TotalMilliseconds;
        if (_diagnostics is not null)
        {
            string line = JsonSerializer.Serialize(new
            {
                frame = number,
                camera = presentation.Camera,
                snapshotTimestamp = presentation.Captured,
                chromeChanged = presentation.Timing.Updated,
                chromeMilliseconds = presentation.Timing.RecordingMilliseconds,
                viewportMilliseconds = presentation.CaptureMilliseconds,
                viewportAllocatedBytes = presentation.AllocatedBytes,
                appendMilliseconds = presentation.Timing.AppendMilliseconds,
                submittedTimestamp = presentation.Timing.Submitted,
                totalMilliseconds = total,
                mapOffsetX = presentation.Transform.M31 / presentation.Transform.M11,
                mapOffsetY = presentation.Transform.M32 / presentation.Transform.M22,
                rootWidth = presentation.Timing.Width / presentation.Transform.M11,
                rootHeight = presentation.Timing.Height / presentation.Transform.M22,
                mapWidth = presentation.Size.X,
                mapHeight = presentation.Size.Y,
                targetWidth = presentation.Timing.Width,
                targetHeight = presentation.Timing.Height,
                builds = tiles.CommandBuilds,
                labelBuilds = tiles.Labels,
                PendingMapPreparations = tiles.IsComplete == true ? 0 : tiles.Pending,
                IsMapPresentationReady = tiles.IsComplete,
                PendingTextLabels = 0,
                MapPreparationBuilds = tiles.Renders,
                MapPreparationMilliseconds = tiles.PreparationMilliseconds,
                preparedTile = tiles.PreparedTile,
                styleMilliseconds = tiles.StyleMilliseconds,
                atlasAccessWaitMilliseconds = tiles.AtlasAccessWaitMilliseconds,
                MapPreparationError = tiles.Error?.Message,
                MapPreparationRetainedBytes = tiles.ImageBytes,
                MapPreparationReservedBytes = tiles.ReservedBytes,
                glyphs = tiles.Text,
                displayedLabels = tiles.Labels,
                publishedViewportTiles = tiles.Regions,
                totalViewportTiles = tiles.VisibleCount + tiles.Regions - tiles.ReadyCount,
                baseViewportTiles = tiles.VisibleCount,
                viewportUploadPending = tiles.Pending > 0,
                visibleRenders = tiles.VisibleRenders,
                visibleResults = tiles.ReadyCount,
                retainedTiles = tiles.RetainedCount,
                commandBytes = tiles.CommandBytes,
                completedTimestamp = presentation.Timing.Completed,
            });
            File.AppendAllText(_diagnostics, line + Environment.NewLine);
        }

        if (number % 120 == 0)
        {
            Console.WriteLine($"scene-map: frame={number}, cpu+gpu={total:F2}ms, registered={tiles.RetainedCount}, builds={tiles.CommandBuilds}, cpu={tiles.CommandBytes}, mapPending={tiles.Pending}, mapBuilds={tiles.Renders}");
        }
    }

    internal string TileDiagnostics()
    {
        MapTileFrame? frame = Volatile.Read(ref _lastFrame);
        return frame is null ? "waiting for first frame" : $"labels={frame.Labels}; retainedTiles={frame.RetainedCount}; commandBytes={frame.CommandBytes}; imageBuilds={frame.Renders}; drawingError={frame.Error?.Message}";
    }

    internal async Task WaitForGlyphsSettledAsync(CancellationToken token)
    {
        if (Variant == "ChromeOnly")
        {
            return;
        }

        long frame = -1, generations = -1, mapPreparations = -1;
        int quiet = 0;
        while (quiet < 12)
        {
            if (Volatile.Read(ref _frames) != frame)
            {
                frame = Volatile.Read(ref _frames);
                MapTileFrame? snapshot = Volatile.Read(ref _lastFrame);
                TextDrawingStatistics2D text = snapshot?.Text ?? default;
                long renders = snapshot?.Renders ?? 0;
                quiet = snapshot?.IsComplete == true && text.PendingBlocks == 0 && text.Generations == generations && renders == mapPreparations ? quiet + 1 : 0;
                generations = text.Generations;
                mapPreparations = renders;
            }

            await Task.Delay(20, token);
        }

        Console.WriteLine($"scene-map: glyph cache and map preparation settled; generations={generations}, mapBuilds={mapPreparations}");
    }
}
```

## MapSceneProfileEvents

<!-- lumyte:declarations -->

```csharp
using System.Diagnostics.Tracing;

namespace Lumyte.Maps.Sample;

[EventSource(Name = "Lumyte-Maps-Scene-Profiling")]
internal sealed class MapSceneProfileEvents : EventSource
{
    internal static readonly MapSceneProfileEvents Log = new();

    [Event(1, Level = EventLevel.Informational)]
    public void Phase(string phase) => WriteEvent(1, phase);

    [Event(2, Level = EventLevel.Informational)]
    public void FrameBegin(string phase, int index) => WriteEvent(2, phase, index);

    [Event(3, Level = EventLevel.Informational)]
    public void FrameEnd(string phase, int index) => WriteEvent(3, phase, index);

    [Event(4, Level = EventLevel.Informational)]
    public void RenderBegin(string phase, int index) => WriteEvent(4, phase, index);

    [Event(5, Level = EventLevel.Informational)]
    public void RenderEnd(string phase, int index) => WriteEvent(5, phase, index);
}
```

## MapSceneViewportProfile

<!-- lumyte:declarations -->

```csharp
using System.Diagnostics;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Wgpu;
using Lumyte.UI.Automation;
using Lumyte.UI.SampleSupport;

namespace Lumyte.Maps.Sample;

/// <summary>Runs the real map through scene-owned viewports and the standard shared pipeline session.</summary>
internal static class MapSceneViewportProfile
{
    internal static async Task RunAsync(IUiAutomationHost host, MapSession map, string directory, CancellationToken token)
    {
        string? mode = Environment.GetEnvironmentVariable("LUMYTE_MAP_TEXT_RENDERER");
        string? quadMode = Environment.GetEnvironmentVariable("LUMYTE_GLYPH_QUAD_MODE");
        string? fallbackMode = Environment.GetEnvironmentVariable("LUMYTE_GLYPH_FALLBACK_MODE");
        string? coverageMode = Environment.GetEnvironmentVariable("LUMYTE_SCANLINE_COVERAGE_CACHE_BYTES");
        bool compareCoverage = coverageMode == "Compare";
        bool compareQuads = quadMode == "Compare";
        bool compareFallback = fallbackMode == "Compare";
        if (mode != "Compare" && !compareQuads && !compareFallback && !compareCoverage)
        {
            await RunSingleAsync(host, map, directory, token);
            return;
        }

        string? gpuPath = Environment.GetEnvironmentVariable("LUMYTE_DIRECT3D12_GPU_TIMINGS");
        string? glyphPath = Environment.GetEnvironmentVariable("LUMYTE_GLYPH_DIAGNOSTICS");
        string? scanlinePath = Environment.GetEnvironmentVariable("LUMYTE_SCANLINE_PREP_DIAGNOSTICS");
        string? coveragePath = Environment.GetEnvironmentVariable("LUMYTE_SCANLINE_CACHE_DIAGNOSTICS");
        string? rasterization = Environment.GetEnvironmentVariable("LUMYTE_SCENE_RASTERIZATION");
        try
        {
            foreach (string selected in compareCoverage ? new[] { "CoverageOff", "CoverageOn" } : compareFallback ? new[] { "Standard", "Builder" } : compareQuads ? new[] { "Reference", "Lightweight" } : new[] { "Vector", "Mtsdf" })
            {
                string output = Path.Combine(directory, selected);
                Directory.CreateDirectory(output);
                Environment.SetEnvironmentVariable("LUMYTE_MAP_TEXT_RENDERER", compareCoverage ? "Mtsdf" : compareQuads || compareFallback ? mode == "Coverage" ? "Coverage" : "Mtsdf" : selected);
                Environment.SetEnvironmentVariable("LUMYTE_GLYPH_QUAD_MODE", compareCoverage ? "Lightweight" : compareQuads && !compareFallback ? selected : quadMode);
                Environment.SetEnvironmentVariable("LUMYTE_GLYPH_FALLBACK_MODE", compareCoverage ? "Builder" : compareFallback ? selected : fallbackMode);
                Environment.SetEnvironmentVariable("LUMYTE_DIRECT3D12_GPU_TIMINGS", Path.Combine(output, "gpu.jsonl"));
                Environment.SetEnvironmentVariable("LUMYTE_GLYPH_DIAGNOSTICS", compareCoverage ? null : Path.Combine(output, "glyph.jsonl"));
                Environment.SetEnvironmentVariable("LUMYTE_SCANLINE_PREP_DIAGNOSTICS", compareCoverage ? null : compareFallback ? Path.Combine(output, "initial-scanline.jsonl") : scanlinePath);
                if (compareCoverage)
                {
                    Environment.SetEnvironmentVariable("LUMYTE_SCENE_RASTERIZATION", "GpuScanline");
                    Environment.SetEnvironmentVariable("LUMYTE_SCANLINE_COVERAGE_CACHE_BYTES", selected == "CoverageOff" ? "0" : "67108864");
                    Environment.SetEnvironmentVariable("LUMYTE_SCANLINE_CACHE_DIAGNOSTICS", Path.Combine(output, "coverage-cache.jsonl"));
                }

                Console.WriteLine(compareCoverage ? $"scene-viewport: coverage cache {selected}" : $"scene-viewport: text renderer {selected}");
                await RunSingleAsync(host, map, compareCoverage ? Path.Combine(output, "frames") : output, token, compareFallback && !compareCoverage);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("LUMYTE_MAP_TEXT_RENDERER", mode);
            Environment.SetEnvironmentVariable("LUMYTE_GLYPH_QUAD_MODE", quadMode);
            Environment.SetEnvironmentVariable("LUMYTE_GLYPH_FALLBACK_MODE", fallbackMode);
            Environment.SetEnvironmentVariable("LUMYTE_DIRECT3D12_GPU_TIMINGS", gpuPath);
            Environment.SetEnvironmentVariable("LUMYTE_GLYPH_DIAGNOSTICS", glyphPath);
            Environment.SetEnvironmentVariable("LUMYTE_SCANLINE_PREP_DIAGNOSTICS", scanlinePath);
            Environment.SetEnvironmentVariable("LUMYTE_SCANLINE_COVERAGE_CACHE_BYTES", coverageMode);
            Environment.SetEnvironmentVariable("LUMYTE_SCANLINE_CACHE_DIAGNOSTICS", coveragePath);
            Environment.SetEnvironmentVariable("LUMYTE_SCENE_RASTERIZATION", rasterization);
        }
    }

    internal static async Task SaveImageAsync(IGraphicDevice device, IGraphicsTexture texture, string directory)
    {
        uint width = texture.Width;
        uint height = texture.Height;
        uint alignment = device.GetTextureCopyLayout(texture.Format).BytesPerRowAlignment;
        uint pitch = (((width * 4) + alignment - 1) / alignment) * alignment;
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = pitch * height, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource, Before = new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
        commands.CopyTextureToBuffer(new() { Texture = texture, Width = width, Height = height }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = pitch, RowsPerImage = height });
        commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.Host, ResourceAccess.HostRead) });
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
        await readback.MapAsync();
        byte[] padded = new byte[readback.Count];
        readback.CopyTo(padded);
        readback.Unmap();
        byte[] pixels = new byte[width * height * 4];
        for (int row = 0; row < height; row++)
        {
            padded.AsSpan((int)(row * pitch), (int)(width * 4)).CopyTo(pixels.AsSpan((int)(row * width * 4)));
        }

        await File.WriteAllBytesAsync(Path.Combine(directory, "final.png"), UiSampleScreenshot.Encode(width, height, pixels));
    }

    private static async Task RunSingleAsync(IUiAutomationHost host, MapSession map, string directory, CancellationToken token, bool initialScanlineDiagnostics = false)
    {
        Directory.CreateDirectory(directory);
        string backend = Environment.GetEnvironmentVariable("LUMYTE_FILL_BACKEND") ?? "Direct3D12";
        using IDisposable deviceOwner = backend == "Direct3D12" ? Direct3D12Device.Create(new()) : WgpuDevice.Create();
        var device = (IGraphicDevice)deviceOwner;
        await using var text = new TextDrawingContext2D(device, new() { UseDistanceFields = Environment.GetEnvironmentVariable("LUMYTE_MAP_TEXT_RENDERER") != "Vector" });
        using var drawing = new MapDrawingScene2D(map, 512L * 1024 * 1024) { TextContext = Environment.GetEnvironmentVariable("LUMYTE_MAP_TEXT_RENDERER") == "Vector" ? null : text, TextPhysicalScale = 1.5f };
        await host.RunOnUiThreadAsync(
            _ =>
        {
            drawing.Update();
            return true;
        },
            token);
        MapCamera original = await host.RunOnUiThreadAsync(_ => map.Camera, token);
        TextureDesc description = new() { Width = (uint)(drawing.ViewportSize.X * 1.5f), Height = (uint)(drawing.ViewportSize.Y * 1.5f), Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        using IGraphicsTexture texture = device.CreateTexture(description);
        using var resources = new DrawingPipelineResources2D(device);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new() { MaxResidentBytes = 2L * 1024 * 1024 * 1024 });
        bool scanline = Environment.GetEnvironmentVariable("LUMYTE_SCENE_RASTERIZATION") != "Standard";
        bool glyphOnly = Environment.GetEnvironmentVariable("LUMYTE_GLYPH_PROFILE_ONLY") == "1";
        using DrawingRenderer2D renderer = MapTextRendering.Builder(scanline).Build(session);
        var definition = new SceneDefinition(renderer, resources);
        var frames = new List<object>();
        bool initialized = false;
        foreach (string phase in new[] { "initial", "warmup", "static", "pan", "away", "return", "pan-repeat", "zoom", "zoom-settled", "restored" })
        {
            MapSceneProfileEvents.Log.Phase(phase);
            if (initialScanlineDiagnostics && phase != "initial")
            {
                Environment.SetEnvironmentVariable("LUMYTE_SCANLINE_PREP_DIAGNOSTICS", null);
            }

            if (phase == "zoom-settled")
            {
                long deadline = Stopwatch.GetTimestamp();
                while (true)
                {
                    await text.AdvanceAsync(token);
                    bool ready = await host.RunOnUiThreadAsync(
                        _ =>
                    {
                        map.Advance();
                        drawing.Update();
                        return map.ReadyVisibleTiles == map.VisibleTiles.Count && map.ReadyVisibleTiles > 0 && drawing.PendingMapPreparations == 0 && drawing.IsMapPresentationReady && drawing.PendingTextLabels == 0;
                    },
                        token);
                    if (ready)
                    {
                        break;
                    }

                    if (Stopwatch.GetElapsedTime(deadline) > TimeSpan.FromSeconds(30))
                    {
                        throw new TimeoutException("Zoomed map tiles, presentation and text assets did not become ready.");
                    }

                    await Task.Delay(20, token);
                }
            }

            int count = phase == "warmup" ? 4096 : phase == "initial" ? 1 : phase == "zoom" ? 12 : 60;
            if (phase == "static" && int.TryParse(Environment.GetEnvironmentVariable("LUMYTE_SCENE_PROFILE_STATIC_FRAMES"), out int staticFrames) && staticFrames is > 0 and <= 6000)
            {
                count = staticFrames;
            }

            if (phase == "zoom" && int.TryParse(Environment.GetEnvironmentVariable("LUMYTE_SCENE_PROFILE_ZOOM_FRAMES"), out int zoomFrames) && zoomFrames is > 0 and <= 6000)
            {
                count = zoomFrames;
            }

            long previousGenerations = -1;
            long previousMapPreparations = -1;
            int quiet = 0;
            for (int index = 0; index < count; index++)
            {
                MapSceneProfileEvents.Log.FrameBegin(phase, index);
                long started = Stopwatch.GetTimestamp();
                await text.AdvanceAsync(token);
                double textAdvanceMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                (DrawingSceneReadLease2D Read, double Cpu, int Ready, int Desired, int Labels) input = await host.RunOnUiThreadAsync(
                    _ =>
                {
                    if (phase is "pan" or "pan-repeat")
                    {
                        map.SetCamera(original);
                        map.Pan(new(index * 2, index));
                    }
                    else if (phase == "away")
                    {
                        map.SetCamera(original);
                        map.Pan(new(960, 0));
                    }
                    else if (phase == "zoom")
                    {
                        map.SetCamera(original with { Zoom = original.Zoom - ((index + 1) / (double)count) });
                    }
                    else if (phase is "return" or "restored")
                    {
                        map.SetCamera(original);
                    }

                    long cpu = Stopwatch.GetTimestamp();
                    map.Advance();
                    drawing.Update();
                    if (glyphOnly)
                    {
                        DrawingNodeId2D[] excluded;
                        using (DrawingSceneReadLease2D read = drawing.Scene.Borrow())
                        {
                            excluded = ((IDrawingSceneSource2D)read).Entries.Where(entry => entry.Visible && !drawing.LabelNodes.Contains(entry.Node)).Select(entry => entry.Node).ToArray();
                        }

                        foreach (DrawingNodeId2D node in excluded)
                        {
                            drawing.Scene.SetVisible(node, false);
                        }
                    }

                    return (drawing.Scene.Borrow(), Stopwatch.GetElapsedTime(cpu).TotalMilliseconds, map.ReadyVisibleTiles, map.VisibleTiles.Count, map.LastRecordedLabels);
                },
                    token);
                double draw;
                int visible;
                int registered;
                using (input.Read)
                {
                    IReadOnlyList<DrawingSceneEntry2D> entries = ((IDrawingSceneSource2D)input.Read).Entries;
                    visible = entries.Count(entry => entry.Visible);
                    registered = entries.Count;
                    var target = new DrawingTarget2D { Description = description, Image = new(texture, initialized ? TextureState.ColorAttachment : TextureState.Undefined, initialized ? new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite) : default), PixelScale = 1.5f, LoadOp = AttachmentLoadOp.Clear };
                    MapSceneProfileEvents.Log.RenderBegin(phase, index);
                    long gpu = Stopwatch.GetTimestamp();
                    await session.ExecuteAsync(definition, (input.Read, target), token);
                    draw = Stopwatch.GetElapsedTime(gpu).TotalMilliseconds;
                    MapSceneProfileEvents.Log.RenderEnd(phase, index);
                }

                initialized = true;
                frames.Add(new { phase, index, textAdvanceMilliseconds, cpuMilliseconds = input.Cpu, renderMilliseconds = draw, wallMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds, completedTimestamp = Stopwatch.GetTimestamp(), input.Ready, input.Desired, input.Labels, visible, registered, drawing.ContentBuilds, drawing.LabelContentBuilds, drawing.LabelPlacementReuses, drawing.RetainedLabels, drawing.PendingTextLabels, drawing.IsMapPresentationReady, drawing.MapPreparationBuilds, drawing.MapPreparationMilliseconds, drawing.PendingMapPreparations, MapPreparationError = drawing.MapPreparationError?.Message, glyphs = text.Statistics, drawing.RetainedTiles, drawing.RetainedCpuBytes, drawing.Evictions, drawing.Scene.ViewportQueryVisits });
                MapSceneProfileEvents.Log.FrameEnd(phase, index);
                if (phase == "warmup")
                {
                    TextDrawingStatistics2D glyphs = text.Statistics;
                    quiet = glyphs.PendingBlocks == 0 && drawing.PendingMapPreparations == 0 && drawing.IsMapPresentationReady && drawing.PendingTextLabels == 0 && glyphs.Generations == previousGenerations && drawing.MapPreparationBuilds == previousMapPreparations ? quiet + 1 : 0;
                    previousGenerations = glyphs.Generations;
                    previousMapPreparations = drawing.MapPreparationBuilds;
                    if (glyphs.PendingBlocks > 0 || drawing.PendingMapPreparations > 0 || !drawing.IsMapPresentationReady || drawing.PendingTextLabels > 0)
                    {
                        await Task.Delay(10, token);
                    }

                    if (quiet >= 12)
                    {
                        break;
                    }
                }
            }

            Console.WriteLine($"scene-viewport: {phase}; tiles={drawing.RetainedTiles}, builds={drawing.ContentBuilds}, cpu={drawing.RetainedCpuBytes}, mapPending={drawing.PendingMapPreparations}, mapBuilds={drawing.MapPreparationBuilds}");
            await SaveAsync();
        }

        MapSceneProfileEvents.Log.Phase("complete");
        await SaveImageAsync(device, texture, directory);
        await SaveAsync();

        Task SaveAsync() => File.WriteAllTextAsync(Path.Combine(directory, "results.json"), JsonSerializer.Serialize(new { backend, scanlineTileSize = Environment.GetEnvironmentVariable("LUMYTE_SCANLINE_TILE_SIZE"), textRenderer = Environment.GetEnvironmentVariable("LUMYTE_MAP_TEXT_RENDERER") ?? "Mtsdf", glyphQuadMode = Environment.GetEnvironmentVariable("LUMYTE_GLYPH_QUAD_MODE") ?? "Lightweight", glyphFallbackMode = Environment.GetEnvironmentVariable("LUMYTE_GLYPH_FALLBACK_MODE") ?? "Builder", glyphOnly, rasterization = scanline ? "GpuScanline" : "Standard", renderer = "DrawingPipelineBuilder2D components + Scene viewport + GraphicsPipelineSession", scope = "map CPU synchronization and offscreen GPU completion; excludes presentation", width = description.Width, height = description.Height, frames }, new JsonSerializerOptions { WriteIndented = true }), token);
    }

    private sealed class SceneDefinition(DrawingRenderer2D renderer, DrawingPipelineResources2D resources) : IGraphicsPipelineDefinition<(DrawingSceneReadLease2D Scene, DrawingTarget2D Target)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingSceneReadLease2D Scene, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
            => renderer.AppendTo(builder, input.Scene, input.Target, resources, cancellationToken);
    }
}
```

## MapTextRendering

<!-- lumyte:declarations -->

```csharp
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;

namespace Lumyte.Maps.Sample;

internal static class MapTextRendering
{
    internal static DrawingPipelineBuilder2D Builder(bool scanline = true)
        => new DrawingPipelineBuilder2D()
            .CacheComponentSelection()
            .Use(scanline ? ScanlineComponent() : DrawingPipelineComponents2D.Standard)
            .UsePreparedContent();

    private static DrawingPipelineComponent2D ScanlineComponent()
    {
        const long CoverageLimit = 64L * 1024 * 1024;
        long coverage = long.TryParse(Environment.GetEnvironmentVariable("LUMYTE_SCANLINE_COVERAGE_CACHE_BYTES"), out long requested) ? Math.Clamp(requested, 0, CoverageLimit) : CoverageLimit;
        DrawingTilingOptions2D? tiling = int.TryParse(Environment.GetEnvironmentVariable("LUMYTE_SCANLINE_TILE_SIZE"), out int edge) && edge > 0 ? new() { TileSizePixels = edge } : null;
        return DrawingPipelineComponents2D.CreateGpuScanline(coverage, tiling);
    }
}
```

## MapVirtualScrollProfile

<!-- lumyte:declarations -->

```csharp
using System.Diagnostics;
using System.Text.Json;
using Lumyte.Graphics.Drawing2D;
using Lumyte.UI.Automation;

namespace Lumyte.Maps.Sample;

/// <summary>Profiles identical logical camera paths with independent Map CPU and real-GPU measurements.</summary>
internal static class MapVirtualScrollProfile
{
    internal static async Task RunAsync(IUiAutomationHost host, MapSession map, string output, CancellationToken cancellationToken)
    {
        string directory = Path.GetDirectoryName(Path.GetFullPath(output))!;
        Directory.CreateDirectory(directory);
        MapCamera original = await host.RunOnUiThreadAsync(_ => map.Camera, cancellationToken);
        string? previousGpu = Environment.GetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS");
        var samples = new List<object>();
        var transitions = new List<object>();
        try
        {
            await SettleAsync("initial");
            foreach (string phase in new[] { "static", "near-pan", "tile-pan", "zoom", "return-static" })
            {
                string gpuPath = Path.Combine(directory, Path.GetFileNameWithoutExtension(output) + "-" + phase + ".gpu.jsonl");
                File.WriteAllText(gpuPath, string.Empty);
                Environment.SetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS", gpuPath);
                long lastFrame = -1;
                Console.WriteLine($"virtual-scroll-profile: {phase}");
                for (int step = 0; step < 60; step++)
                {
                    object sample = await host.RunOnUiThreadAsync(
                        _ =>
                    {
                        if (phase is "near-pan" or "tile-pan")
                        {
                            map.SetCamera(original);
                            float distance = phase == "near-pan" ? 64 : 768;
                            float delta = distance * MathF.Sin(MathF.PI * step / 59);
                            map.Pan(new(delta, delta / 4));
                        }
                        else if (phase == "zoom")
                        {
                            map.SetCamera(original with { Zoom = original.Zoom - Math.Sin(Math.PI * step / 59) });
                        }

                        long allocated = GC.GetAllocatedBytesForCurrentThread();
                        long started = Stopwatch.GetTimestamp();
                        map.Advance();
                        double advanceMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                        started = Stopwatch.GetTimestamp();
                        var canvas = new Canvas2D();
                        canvas.Begin();
                        map.Record(canvas);
                        DrawList2D drawing = canvas.End();
                        double recordMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                        long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
                        long frame = FillMethodDesktopPreview.CompletedFrames;
                        ProgressiveFillFrame2D? gpuFrame = frame != lastFrame ? FillMethodDesktopPreview.LastFrame : null;
                        lastFrame = frame;
                        return (object)new
                        {
                            phase,
                            step,
                            advanceMilliseconds,
                            recordMilliseconds,
                            allocatedBytes,
                            commands = drawing.Count,
                            map.VirtualContentBuilds,
                            map.VirtualContentHits,
                            map.VirtualContentEvictions,
                            map.VirtualPendingContents,
                            map.VirtualFailedContents,
                            map.VirtualBudgetLimitedContents,
                            map.VirtualPrefetchTiles,
                            map.PublishedTiles,
                            map.ReadyDrawingContents,
                            map.PendingDrawingBuilds,
                            map.RetainedDrawingCpuBytes,
                            map.DrawingBuildReservedBytes,
                            map.LastRecordedLabels,
                            gpuFrame = gpuFrame is null ? null : new
                            {
                                frame,
                                gpuFrame.PlanningMilliseconds,
                                gpuFrame.PreparationMilliseconds,
                                gpuFrame.RecordMilliseconds,
                                gpuFrame.SubmitWaitMilliseconds,
                                gpuFrame.FrameMilliseconds,
                                gpuFrame.PendingGroups,
                                gpuFrame.Complete,
                                gpuFrame.UploadBytes,
                            },
                        };
                    },
                        cancellationToken);
                    samples.Add(sample);
                    await Task.Delay(16, cancellationToken);
                }

                await host.RunOnUiThreadAsync(
                    _ =>
                    {
                        map.SetCamera(original);
                        return true;
                    },
                    cancellationToken);
                await SettleAsync(phase);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS", previousGpu);
            await host.RunOnUiThreadAsync(
                    _ =>
                    {
                        map.SetCamera(original);
                        return true;
                    },
                    cancellationToken);
        }

        string json = JsonSerializer.Serialize(
            new
            {
                scenario = "virtual-scroll-camera-v1",
                virtualScroll = Environment.GetEnvironmentVariable("LUMYTE_VIRTUAL_SCROLL") != "0",
                scope = "Map.Advance and Record CPU; preview CPU+submit-wait; separate Wgpu GPU pass timestamps, not presentation FPS",
                original,
                transitions,
                samples,
            },
            new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(output, json, cancellationToken);
        Console.WriteLine($"virtual-scroll-profile: saved {output}");

        async Task SettleAsync(string phase)
        {
            long started = Stopwatch.GetTimestamp();
            int stable = 0;
            while (stable < 3)
            {
                cancellationToken.ThrowIfCancellationRequested();
                bool ready = await host.RunOnUiThreadAsync(
                    _ =>
                {
                    map.Advance();
                    return map.PendingDrawingBuilds == 0 && map.VirtualPendingContents == 0 && map.InFlightTiles == 0;
                },
                    cancellationToken);
                stable = ready ? stable + 1 : 0;
                if (Stopwatch.GetElapsedTime(started).TotalSeconds > 30)
                {
                    throw new TimeoutException($"Virtual content did not settle after {phase}.");
                }

                await Task.Delay(16, cancellationToken);
            }

            await FillMethodDesktopPreview.WaitForSettledAsync(cancellationToken);
            object state = await host.RunOnUiThreadAsync(
                _ => (object)new
                {
                    phase,
                    milliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                    map.VirtualContentBuilds,
                    map.VirtualContentHits,
                    map.VirtualPendingContents,
                    map.VirtualFailedContents,
                    map.VirtualBudgetLimitedContents,
                    map.ReadyDrawingContents,
                    map.RetainedDrawingCpuBytes,
                    map.LastRecordedLabels,
                    complete = FillMethodDesktopPreview.IsSettled,
                },
                cancellationToken);
            transitions.Add(state);
        }
    }
}
```

## MovingTextSample

<!-- lumyte:declarations -->

```csharp
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Text.Parley;

namespace Lumyte.Maps.Sample;

/// <summary>Exercises retained text with deterministic motion and no map data.</summary>
internal static class MovingTextSample
{
    private const int Columns = 16;
    private const int Rows = 48;
    private const int Width = 1536;
    private const int Height = 1020;

    internal static async Task RunAsync(string fontPath, string outputDirectory, int labelCount, int movingFrames, bool variableSize, TextRenderingQuality2D quality)
    {
        if (labelCount is < 1 or > Columns * Rows || movingFrames is < 1 or > 3600)
        {
            throw new ArgumentOutOfRangeException(nameof(labelCount), "Use 1–768 labels and 1–3600 moving frames.");
        }

        string directory = Path.GetFullPath(outputDirectory);
        Directory.CreateDirectory(directory);
        string gpuPath = Path.Combine(directory, "gpu.jsonl");
        using (File.Create(gpuPath))
        {
        }

        Environment.SetEnvironmentVariable("LUMYTE_DIRECT3D12_GPU_TIMINGS", gpuPath);
        using var device = Direct3D12Device.Create(new());
        using var engine = new ParleyTextEngine2D();
        using FileStream font = File.OpenRead(fontPath);
        string family = engine.AddFont(font);
        var options = new ParleyTextOptions2D { FontFamily = family, FontSize = 12, Locale = "ja-JP", NormalizeForMtsdf = true };
        var ink = PaintGraph2D.Solid(new(0.08f, 0.17f, 0.28f, 1));
        var halo = new GlyphRunStyle2D { HaloWidth = 1.25f, Quality = quality };
        await using var text = new TextDrawingContext2D(device, new() { UseDistanceFields = true });
        using var scene = new DrawingScene2D();
        DrawingNodeId2D group = scene.AddGroup(scene.Root, 0);
        DrawingViewport2D viewport = scene.AddViewport(group, 0, new(0, 0, Width, Height));
        FixedSizeTextStyle2D? fixedStyle = variableSize ? null : engine.CreateFixedSizeStyle(text, options, ink, halo);
        VariableSizeTextStyle2D? variableStyle = variableSize ? engine.CreateVariableSizeStyle(text, options, ink, halo) : null;
        string[] labels = new string[labelCount];
        long preparation = Stopwatch.GetTimestamp();
        for (int index = 0; index < labelCount; index++)
        {
            string label = $"東京駅{index.ToString("D6", CultureInfo.InvariantCulture)}";
            labels[index] = label;
            if (variableStyle is null)
            {
                fixedStyle!.Prepare(label);
            }
            else
            {
                variableStyle.Prepare(label, options.FontSize);
            }
        }

        int distanceFieldCommands = 0;
        int glyphCount = 0;
        for (int index = 0; index < labelCount; index++)
        {
            string label = labels[index];
            PreparedText2D prepared = variableStyle is null
                ? await fixedStyle!.GetDrawingAsync(label)
                : await variableStyle.GetDrawingAsync(label, options.FontSize);
            DrawList2D drawing = prepared.Commands;
            glyphCount += drawing.Count / 2;
            if (drawing.Count == 0 || drawing.Commands.Any(command => command is not FillRectCommand2D { Paint.Root: DistanceFieldPaintNode2D })
                || DrawingBounds2D.ContentBounds(drawing) is not { Width: > 0, Height: > 0 } bounds)
            {
                throw new InvalidOperationException("Use a font that provides all sample glyphs as retained distance-field rectangles.");
            }

            distanceFieldCommands += drawing.Count;
            DrawingNodeId2D node = viewport.Insert(index, drawing, bounds);
            int slot = index * Columns * Rows / labelCount;
            viewport.SetWorldOffset(node, new(30 + (92 * (slot % Columns)), 36 + (20 * (slot / Columns))));
        }

        double preparationMilliseconds = Stopwatch.GetElapsedTime(preparation).TotalMilliseconds;
        var description = new TextureDesc { Width = Width, Height = Height, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        using IGraphicsTexture texture = device.CreateTexture(description);
        using var resources = new DrawingPipelineResources2D(device);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new() { MaxResidentBytes = 512L * 1024 * 1024 });
        using DrawingRenderer2D renderer = MapTextRendering.Builder().Build(session);
        var definition = new SceneDefinition(renderer, resources);
        var frames = new List<Frame>();
        bool initialized = false;
        using var process = Process.GetCurrentProcess();

        await RenderAsync("cold", 0);
        for (int index = 0; index < 24; index++)
        {
            SetMotion(index);
            await RenderAsync("warmup", index);
        }

        scene.SetTransform(group, Matrix3x2.Identity);
        for (int index = 0; index < 48; index++)
        {
            await RenderAsync("static", index);
        }

        process.Refresh();
        TimeSpan cpuStart = process.TotalProcessorTime;
        for (int index = 0; index < movingFrames; index++)
        {
            await RenderAsync("moving", index);
        }

        process.Refresh();
        double processCpuMilliseconds = (process.TotalProcessorTime - cpuStart).TotalMilliseconds;
        await MapSceneViewportProfile.SaveImageAsync(device, texture, directory);

        // Measure retrieval separately so it cannot alter frame or GPU timings.
        const int LookupPasses = 120;
        long lookupBytesBefore = GC.GetAllocatedBytesForCurrentThread();
        long lookupStart = Stopwatch.GetTimestamp();
        int lookupCommands = 0;
        for (int pass = 0; pass < LookupPasses; pass++)
        {
            foreach (string label in labels)
            {
                bool ready = variableStyle is null
                    ? fixedStyle!.TryGetDrawing(label, 1, out PreparedText2D drawing)
                    : variableStyle.TryGetDrawing(label, options.FontSize, 1, out drawing);
                if (!ready)
                {
                    throw new InvalidOperationException("A prepared label was not retained.");
                }

                lookupCommands += drawing.Commands.Count;
            }
        }

        double lookupMilliseconds = Stopwatch.GetElapsedTime(lookupStart).TotalMilliseconds;
        long lookupAllocatedBytes = GC.GetAllocatedBytesForCurrentThread() - lookupBytesBefore;
        int lookupCount = labelCount * LookupPasses;
        var result = new { Width, Height, labelCount, glyphCount, distanceFieldCommands, movingFrames, preparationMilliseconds, processCpuMilliseconds, variableSize, quality = quality.ToString(), lookupMilliseconds, lookupAllocatedBytes, lookupCount, lookupCommands, Stopwatch.Frequency, text.Statistics, frames };
        await File.WriteAllTextAsync(Path.Combine(directory, "results.json"), JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine(FormattableString.Invariant($"Moving text ({quality}, {text.Statistics.CoverageBlocks} coverage blocks): {labelCount} labels, {glyphCount} glyphs, {distanceFieldCommands} distance-field commands, CPU {processCpuMilliseconds / movingFrames:F2} ms/frame. {directory}"));

        void SetMotion(int index)
        {
            float phase = index * 0.083f;
            Vector2 center = new(Width / 2f, Height / 2f);
            Matrix3x2 transform = Matrix3x2.CreateRotation(0.014f * MathF.Sin(phase * 0.7f), center)
                * Matrix3x2.CreateTranslation(22 * MathF.Sin(phase), 12 * MathF.Cos(phase));
            scene.SetTransform(group, transform);
        }

        async Task RenderAsync(string phase, int index)
        {
            long started = Stopwatch.GetTimestamp();
            if (phase == "moving")
            {
                SetMotion(index);
            }

            using DrawingSceneReadLease2D read = scene.Borrow();
            double placementMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            var target = new DrawingTarget2D
            {
                Description = description,
                Image = new(texture, initialized ? TextureState.ColorAttachment : TextureState.Undefined, initialized ? new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite) : default),
                PixelScale = 1,
                LoadOp = AttachmentLoadOp.Clear,
                ClearColor = new(0.92f, 0.95f, 0.98f, 1),
            };
            await session.ExecuteAsync(definition, (read, target));
            initialized = true;
            frames.Add(new(phase, index, started, Stopwatch.GetTimestamp(), placementMilliseconds, definition.AppendMilliseconds));
        }
    }

    private sealed record Frame(string Phase, int Index, long Started, long Completed, double PlacementMilliseconds, double AppendMilliseconds);

    private sealed class SceneDefinition(DrawingRenderer2D renderer, DrawingPipelineResources2D resources) : IGraphicsPipelineDefinition<(DrawingSceneReadLease2D Scene, DrawingTarget2D Target)>
    {
        internal double AppendMilliseconds { get; private set; }

        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingSceneReadLease2D Scene, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
        {
            long started = Stopwatch.GetTimestamp();
            renderer.AppendTo(builder, input.Scene, input.Target, resources, cancellationToken);
            AppendMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        }
    }
}
```

## TokyoStyle

<!-- lumyte:declarations -->

```csharp
namespace Lumyte.Maps.Sample;

internal static class TokyoStyle
{
    // The sample supplies the vector source and Japanese label layouts locally.
    internal const string Json = """
        {
          "version": 8,
          "sources": {"openmaptiles": {"type": "vector"}},
          "layers": [
            {"id":"paper","type":"background","paint":{"background-color":"#f7f5ef"}},
            {"id":"landuse","type":"fill","source":"openmaptiles","source-layer":"landuse","paint":{"fill-color":"#eeeae4"}},
            {"id":"shops","type":"fill","source":"openmaptiles","source-layer":"landuse","filter":["in","class","commercial","retail"],"paint":{"fill-color":"#f4e5df"}},
            {"id":"landcover","type":"fill","source":"openmaptiles","source-layer":"landcover","paint":{"fill-color":"#c8e3c1"}},
            {"id":"parks","type":"fill","source":"openmaptiles","source-layer":"park","paint":{"fill-color":"#b7dfb5"}},
            {"id":"ridges","type":"line","source":"openmaptiles","source-layer":"mountain_peak","paint":{"line-color":"#9d917c","line-width":1}},
            {"id":"water","type":"fill","source":"openmaptiles","source-layer":"water","paint":{"fill-color":"#9dcfe7"}},
            {"id":"rivers","type":"line","source":"openmaptiles","source-layer":"waterway","paint":{"line-color":"#83c3e1","line-width":2}},
            {"id":"buildings","type":"fill","source":"openmaptiles","source-layer":"building","paint":{"fill-color":"#d8d3cc"}},
            {"id":"airport","type":"fill","source":"openmaptiles","source-layer":"aeroway","paint":{"fill-color":"#d6dce5"}},
            {"id":"runways","type":"line","source":"openmaptiles","source-layer":"aeroway","paint":{"line-color":"#a3aec1","line-width":4}},
            {"id":"plazas","type":"fill","source":"openmaptiles","source-layer":"transportation","paint":{"fill-color":"#fffaf0"}},
            {"id":"streets","type":"line","source":"openmaptiles","source-layer":"transportation","filter":["==","$type","LineString"],"paint":{"line-color":"#ffffff","line-width":2}},
            {"id":"main-casing","type":"line","source":"openmaptiles","source-layer":"transportation","filter":["in","class","motorway","trunk","primary","secondary"],"paint":{"line-color":"#d9ac77","line-width":6}},
            {"id":"main","type":"line","source":"openmaptiles","source-layer":"transportation","filter":["in","class","motorway","trunk","primary","secondary"],"paint":{"line-color":"#ffe2a1","line-width":4}},
            {"id":"rail","type":"line","source":"openmaptiles","source-layer":"transportation","filter":["in","class","rail","transit"],"paint":{"line-color":"#77758c","line-width":1.5}},
            {"id":"boundary","type":"line","source":"openmaptiles","source-layer":"boundary","paint":{"line-color":"#a478ab","line-width":1,"line-opacity":0.7,"line-dasharray":[5,4]}},
            {"id":"stations","type":"circle","source":"openmaptiles","source-layer":"poi","filter":["in","class","railway","bus","subway"],"paint":{"circle-color":"#3267a4","circle-radius":3}},
            {"id":"sights","type":"circle","source":"openmaptiles","source-layer":"poi","filter":["in","class","museum","attraction","park","monument"],"paint":{"circle-color":"#af5670","circle-radius":2.5}}
          ]
        }
        """;
}
```

## OnlineLabelCatalog

<!-- lumyte:declarations -->

```csharp
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Maps.Sample;

// Tile styles supply only font policy. The legacy profile mode can also freeze a global catalog.
internal sealed class OnlineLabelCatalog(ParleyTextEngine2D engine, string family, string schema)
{
    private readonly object _gate = new();
    private readonly SortedSet<string> _observedLayers = new(StringComparer.Ordinal);
    private readonly HashSet<(string Layer, string Name)> _seen = [];
    private readonly ConcurrentQueue<(string Layer, string Name)> _pending = new();
    private readonly Dictionary<(string Layer, bool Dense), Dictionary<string, TextLayout2D>> _layouts = [];
    private readonly Dictionary<MapDetail, MapStyle> _styles = [];
    private MapStyle? _mapLibre;
    private Task<ShapedBatch>? _shaping;
    private int _revision;
    private bool _frozen;

    internal bool UseTileLabels { get; init; }

    internal int PreparedNames { get; private set; }

    internal double ShapingMilliseconds { get; private set; }

    internal int PendingNames => _pending.Count + (_shaping is null ? 0 : 1);

    internal string ObservedLayers
    {
        get
        {
            lock (_gate)
            {
                return string.Join(", ", _observedLayers);
            }
        }
    }

    internal void Freeze()
    {
        lock (_gate)
        {
            _frozen = true;
        }
    }

    internal void LoadFrozen(string path)
    {
        CatalogName[] names = JsonSerializer.Deserialize<CatalogName[]>(File.ReadAllBytes(path))
            ?? throw new InvalidDataException("The profile catalog must contain a name array.");
        if (names.Length > 4096 || names.Any(entry => !IsLabelLayer(entry.Layer)
            || string.IsNullOrWhiteSpace(entry.Name) || entry.Name.Length > 64 || entry.Name.Contains('\n')))
        {
            throw new InvalidDataException("The profile catalog contains unsupported names.");
        }

        lock (_gate)
        {
            if (_seen.Count != 0 || _frozen)
            {
                throw new InvalidOperationException("Load a profile catalog before observing tiles.");
            }

            foreach (CatalogName entry in names)
            {
                if (!_seen.Add((entry.Layer, entry.Name)))
                {
                    throw new InvalidDataException("The profile catalog contains duplicate names.");
                }

                _pending.Enqueue((entry.Layer, entry.Name));
            }

            _frozen = true;
        }
    }

    internal void SaveFrozen(string path)
    {
        lock (_gate)
        {
            if (!_frozen)
            {
                throw new InvalidOperationException("Freeze the profile catalog before saving it.");
            }

            CatalogName[] names = _seen.OrderBy(entry => entry.Layer, StringComparer.Ordinal).ThenBy(entry => entry.Name, StringComparer.Ordinal)
                .Select(entry => new CatalogName(entry.Layer, entry.Name)).ToArray();
            File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(names));
        }
    }

    internal string FrozenFingerprint()
    {
        lock (_gate)
        {
            if (!_frozen)
            {
                throw new InvalidOperationException("Freeze the label catalog before fingerprinting it.");
            }

            byte[] names = JsonSerializer.SerializeToUtf8Bytes(_seen.OrderBy(entry => entry.Layer, StringComparer.Ordinal).ThenBy(entry => entry.Name, StringComparer.Ordinal).Select(entry => new { entry.Layer, entry.Name }));
            return Convert.ToHexString(SHA256.HashData(names));
        }
    }

    internal void Observe(MapTileContent content)
    {
        lock (_gate)
        {
            foreach (MapTileLayer layer in content.Layers)
            {
                if (layer.Features.Length > 0)
                {
                    _observedLayers.Add(layer.Name);
                }

                if (_frozen || UseTileLabels || !IsLabelLayer(layer.Name))
                {
                    continue;
                }

                foreach (MapTileFeature feature in layer.Features)
                {
                    string attributeName = layer.Name == "housenumber" ? "housenumber" : "name";
                    string? name = feature.Attributes.FirstOrDefault(attribute => attribute.Name == attributeName).Value as string;
                    if (string.IsNullOrWhiteSpace(name) || name.Length > 64 || name.Contains('\n') || _seen.Count >= 4096 || !_seen.Add((layer.Name, name)))
                    {
                        continue;
                    }

                    _pending.Enqueue((layer.Name, name));
                }
            }
        }
    }

    internal bool Advance()
    {
        if (_shaping is { IsCompleted: false })
        {
            return false;
        }

        ShapedBatch? batch = _shaping?.GetAwaiter().GetResult();
        _shaping = _pending.IsEmpty ? null : Task.Run(ShapeBatch);
        if (batch is null || batch.Layouts.Count == 0)
        {
            return false;
        }

        foreach (ShapedName entry in batch.Layouts)
        {
            if (!_layouts.TryGetValue((entry.Layer, entry.Dense), out Dictionary<string, TextLayout2D>? layouts))
            {
                _layouts.Add((entry.Layer, entry.Dense), layouts = new(StringComparer.Ordinal));
            }

            layouts.Add(entry.Name, entry.Layout);
        }

        PreparedNames += batch.Layouts.Count / 2;
        ShapingMilliseconds += batch.Milliseconds;
        _revision++;
        _styles.Clear();
        return true;
    }

    internal async ValueTask RetireAsync()
    {
        if (_shaping is not null)
        {
            await _shaping.ConfigureAwait(false);
        }
    }

    internal MapStyle Style(MapDetail detail)
    {
        if (_styles.TryGetValue(detail, out MapStyle? existing))
        {
            return existing;
        }

        MapStyle style = CreateStyle(detail);
        _styles.Add(detail, style);
        return style;
    }

    private static bool IsLabelLayer(string layer) =>
        layer is "place" or "poi" or "transportation_name" or "water_name" or "park" or "aerodrome_label" or "mountain_peak" or "housenumber";

    private static List<MapStyleLayer> GeometryLayers(MapDetail detail)
    {
        var layers = new List<MapStyleLayer>();
        if (detail != MapDetail.Base)
        {
            layers.Add(new("landcover", new(0.83f, 0.89f, 0.78f, 1)));
            layers.Add(new("landuse", new(0.91f, 0.91f, 0.85f, 1)));
            layers.Add(new("park", new(0.77f, 0.87f, 0.70f, 1)));
            layers.Add(new("building", new(0.84f, 0.82f, 0.78f, 1)));
        }

        layers.Add(new("water", new(0.60f, 0.77f, 0.88f, 1)));
        if (detail != MapDetail.Base)
        {
            layers.Add(new("waterway", new(0.54f, 0.72f, 0.84f, 1), new() { Width = 1.3f }));
        }

        layers.Add(new("transportation", new(0.72f, 0.68f, 0.62f, 1), new() { Width = 5 }));
        layers.Add(new("transportation", new(1, 0.99f, 0.94f, 1), new() { Width = 3 }));
        return layers;
    }

    private MapStyle CreateStyle(MapDetail detail)
    {
        MapStyle? imported = detail == MapDetail.MapLibre ? _mapLibre ??= MapLibreStyle.Parse(TokyoStyle.Json, schema, "tokyo-v8", "openmaptiles") : null;
        List<MapStyleLayer> layers = imported?.Layers.ToList() ?? GeometryLayers(detail);
        if (detail is MapDetail.Labels or MapDetail.Dense or MapDetail.MapLibre)
        {
            AddLabelLayers(layers, detail);
        }

        return new(schema, $"openfreemap-{detail}-{(UseTileLabels ? 0 : _revision)}", imported?.Background ?? new(0.95f, 0.94f, 0.90f, 1), layers);
    }

    private void AddLabelLayers(List<MapStyleLayer> layers, MapDetail detail)
    {
        bool dense = detail is MapDetail.Dense or MapDetail.MapLibre;
        MapTileLabelSource? tileLabels = UseTileLabels ? new((layer, name) => ShapeName(layer, name, dense)) : null;
        AddLabels("place", MapLabelPlacement.Point);
        AddLabels("water_name", MapLabelPlacement.Point);
        AddLabels("water_name", MapLabelPlacement.LineCenter);
        AddLabels("park", MapLabelPlacement.Point);
        if (detail == MapDetail.MapLibre)
        {
            AddLabels("park", MapLabelPlacement.PolygonInterior);
            AddLabels("aerodrome_label", MapLabelPlacement.Point);
            AddLabels("mountain_peak", MapLabelPlacement.Point);
            AddLabels("mountain_peak", MapLabelPlacement.LineCenter);
        }

        AddLabels("transportation_name", MapLabelPlacement.Point);
        AddLabels("transportation_name", MapLabelPlacement.AlongLine);
        AddLabels("poi", MapLabelPlacement.Point);
        if (detail == MapDetail.MapLibre)
        {
            AddLabels("housenumber", MapLabelPlacement.Point);
        }

        void AddLabels(string layer, MapLabelPlacement placement)
        {
            Vector2 offset = placement == MapLabelPlacement.Point ? new(4, -7) : default;
            float padding = dense ? 0.5f : 4;
            float repeat = placement == MapLabelPlacement.AlongLine ? (dense ? 150 : 300) : 0;
            string attribute = layer == "housenumber" ? "housenumber" : "name";
            if (tileLabels is not null)
            {
                MapTileLabelSource source = attribute == "name" ? tileLabels : new((key, value) => ShapeName(key, value, dense), attribute);
                layers.Add(MapStyleLayer.Labels(layer, MapLabelStyle.ForTile(source, offset, placement, avoidCollisions: true, collisionPadding: padding, repeatDistance: repeat)));
            }
            else if (_layouts.TryGetValue((layer, dense), out Dictionary<string, TextLayout2D>? layouts))
            {
                layers.Add(MapStyleLayer.Labels(layer, new(layouts, attributeName: attribute, offset: offset, placement: placement, avoidCollisions: true, collisionPadding: padding, repeatDistance: repeat)));
            }
        }
    }

    private ShapedBatch ShapeBatch()
    {
        long started = Stopwatch.GetTimestamp();
        var layouts = new List<ShapedName>();
        int prepared = 0;
        while (prepared < 16 && (prepared == 0 || Stopwatch.GetElapsedTime(started).TotalMilliseconds < 5) && _pending.TryDequeue(out (string Layer, string Name) entry))
        {
            foreach (bool dense in new[] { false, true })
            {
                layouts.Add(new(entry.Layer, entry.Name, dense, ShapeName(entry.Layer, entry.Name, dense)));
            }

            prepared++;
        }

        return new(layouts, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    }

    private TextLayout2D ShapeName(string layer, string name, bool dense)
    {
        float size = layer == "place" ? (dense ? 13 : 16) : layer == "water_name" ? (dense ? 11 : 13) : dense ? 10 : 12;
        SRgba<float> color = layer == "water_name" ? new(0.16f, 0.36f, 0.54f, 1) : new(0.22f, 0.24f, 0.27f, 1);
        string singleLine = name.Replace('\r', ' ').Replace('\n', ' ').Replace('\u0085', ' ').Replace('\u2028', ' ').Replace('\u2029', ' ');
        TextLayout2D layout = engine.CreateLayout(singleLine, new() { FontFamily = family, FontSize = size, Locale = "ja-JP", NormalizeForMtsdf = true }, PaintGraph2D.Solid(color));
        return layout.Text == name ? layout : TextLayout2D.FromDrawings(name, layout.Bounds, layout.AdvanceBounds, layout.LineCount, layout.Drawings);
    }

    private sealed record ShapedName(string Layer, string Name, bool Dense, TextLayout2D Layout);

    private sealed record ShapedBatch(List<ShapedName> Layouts, double Milliseconds);

    private sealed record CatalogName(string Layer, string Name);
}
```

## OnlineMapResourceStage

<!-- lumyte:declarations -->

```csharp
using Lumyte.Maps.Mvt;
using Lumyte.Resources;

namespace Lumyte.Maps.Sample;

internal sealed class OnlineMapResourceStage(BoundedMvtRegistration registration, OnlineLabelCatalog labels) : IResourceSourceStage<MapTileContent>
{
    private readonly MvtResourceStage _decoder = new(registration);

    public async ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
    {
        MapTileContent content = await _decoder.BuildAsync(context, cancellationToken);
        labels.Observe(content);
        return content;
    }

    public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
}
```

## OpenFreeMapSample

<!-- lumyte:declarations -->

```csharp
using System.Globalization;
using System.Net;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Graphics.Wgpu;
using Lumyte.Maps.Http;
using Lumyte.Maps.Mvt;
using Lumyte.Maps.UI;
using Lumyte.Mathematics.Colors;
using Lumyte.Memory.DependencyInjection;
using Lumyte.Resources;
using Lumyte.Resources.DependencyInjection;
using Lumyte.UI;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Desktop;
using Lumyte.UI.Application.Headless;
using Lumyte.UI.Automation;
using Lumyte.UI.Media.Parley;
using Lumyte.UI.SampleSupport;
using Microsoft.Extensions.DependencyInjection;
using static Lumyte.UI.Compose;

namespace Lumyte.Maps.Sample;

/// <summary>Opt-in live OpenFreeMap sample; a finite Tokyo region, not an unlimited world provider.</summary>
internal static class OpenFreeMapSample
{
    internal static async Task RunAsync(string[] args)
    {
        bool offscreen = args.Contains("--offscreen", StringComparer.Ordinal);
        bool keepOpen = args.Contains("--keep-open", StringComparer.Ordinal);
        bool compact = args.Contains("--compact", StringComparer.Ordinal);
        bool desktop = args.Contains("desktop", StringComparer.Ordinal);
        bool verify = args.Contains("--verify", StringComparer.Ordinal) || !desktop;
        bool sceneViewport = args.Contains("--scene-viewport", StringComparer.Ordinal);
        string? font = null;
        string? screenshot = null;
        string? benchmark = null;
        string? profileInput = null;
        string? drawingComparison = null;
        string? navigationCheck = null;
        string? fillComparison = null;
        string? detailComparison = null;
        string? contentProfile = null;
        string? virtualProfile = null;
        string? sceneProfile = null;
        long drawingCpuBytes = 64 * 1024 * 1024;
        MapDetail detail = MapDetail.Base;
        StrokeRenderingMethod2D? strokeMethod = null;
        FillMethod2D? fillMethod = null;
        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "desktop" or "headless" or "--openfreemap" or "--verify" or "--compact" or "--offscreen" or "--keep-open" or "--scene-viewport":
                    break;
                case "--font" when index + 1 < args.Length:
                    font = args[++index];
                    break;
                case "--screenshot" when index + 1 < args.Length:
                    screenshot = args[++index];
                    break;
                case "--gpu-benchmark" when index + 1 < args.Length:
                    benchmark = args[++index];
                    break;
                case "--profile-input" when index + 1 < args.Length:
                    profileInput = args[++index];
                    break;
                case "--navigation-check" when index + 1 < args.Length:
                    navigationCheck = args[++index];
                    break;
                case "--fill-map-comparison" when index + 1 < args.Length:
                    fillComparison = args[++index];
                    break;
                case "--detail-comparison" when index + 1 < args.Length:
                    detailComparison = args[++index];
                    break;
                case "--virtual-scroll-profile" when index + 1 < args.Length:
                    virtualProfile = args[++index];
                    break;
                case "--scene-viewport-profile" when index + 1 < args.Length:
                    sceneProfile = args[++index];
                    break;
                case "--drawing-content-profile" when index + 1 < args.Length:
                    contentProfile = args[++index];
                    break;
                case "--drawing-cpu-bytes" when index + 1 < args.Length:
                    drawingCpuBytes = long.Parse(args[++index], CultureInfo.InvariantCulture);
                    break;
                case "--map-detail" when index + 1 < args.Length:
                    detail = Enum.Parse<MapDetail>(args[++index], ignoreCase: true);
                    if (!Enum.IsDefined(detail))
                    {
                        throw new ArgumentException("Unknown map detail.");
                    }

                    break;
                case "--stroke-method" when index + 1 < args.Length:
                    strokeMethod = Enum.Parse<StrokeRenderingMethod2D>(args[++index], ignoreCase: true);
                    if (!Enum.IsDefined(strokeMethod.Value))
                    {
                        throw new ArgumentException("Unknown stroke rendering method.");
                    }

                    break;
                case "--fill-method" when index + 1 < args.Length:
                    fillMethod = Enum.Parse<FillMethod2D>(args[++index], ignoreCase: true);
                    if (!Enum.IsDefined(fillMethod.Value))
                    {
                        throw new ArgumentException("Unknown fill rendering method.");
                    }

                    break;
                case "--drawing-comparison" when index + 1 < args.Length:
                    drawingComparison = args[++index];
                    break;
                default:
                    throw new ArgumentException("Use desktop|headless --openfreemap --font <font.ttf> [--map-detail Base|Geometry|Labels|Dense|MapLibre] [--detail-comparison <directory>] [--verify] [--screenshot <output.png>] [--keep-open] [--stroke-method <method> | --fill-method <method>] [--navigation-check <directory>] [--profile-input <output.json>] [--gpu-benchmark <directory>] [--drawing-comparison <directory>] [--fill-map-comparison <directory>].");
            }
        }

        if ((strokeMethod is not null || fillMethod is not null || keepOpen) && !desktop)
        {
            throw new ArgumentException("--stroke-method, --fill-method and --keep-open require desktop.");
        }

        if (strokeMethod is not null && fillMethod is not null)
        {
            throw new ArgumentException("Choose --fill-method or --stroke-method; fill previews use GpuPatches for strokes.");
        }

        if (virtualProfile is not null)
        {
            if (!desktop || fillMethod != FillMethod2D.GpuScanline)
            {
                throw new ArgumentException("--virtual-scroll-profile requires desktop --fill-method GpuScanline.");
            }

            // Wgpu must request timestamp features at device creation, before a phase starts capture.
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(virtualProfile))!);
            Environment.SetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS", Path.GetFullPath(virtualProfile) + ".startup.gpu.jsonl");
        }

        verify |= screenshot is not null || benchmark is not null || profileInput is not null || drawingComparison is not null || navigationCheck is not null || fillComparison is not null || detailComparison is not null || contentProfile is not null || virtualProfile is not null || sceneProfile is not null;
        offscreen |= benchmark is not null || drawingComparison is not null || fillComparison is not null || detailComparison is not null;
        if (offscreen && screenshot is null && benchmark is null && drawingComparison is null && fillComparison is null && detailComparison is null)
        {
            throw new ArgumentException("--offscreen requires --screenshot <output.png>.");
        }

        if (font is null || (!desktop && !offscreen && screenshot is not null) || (desktop && offscreen))
        {
            throw new ArgumentException("An explicit font file is required; pixel capture requires desktop or headless --offscreen.");
        }

        using var engine = new ParleyTextEngine2D();
        using FileStream fontStream = File.OpenRead(font);
        string family = engine.AddFont(fontStream);
        var text = new ParleyTextLayoutProvider(engine, new() { FontFamily = family, FontSize = compact ? 10 : 14 });
        (Uri scope, string template) = await DiscoverAsync();
        var endpoints = new Dictionary<MapTileId, Uri>();
        for (int zoom = 12; zoom <= 14; zoom++)
        {
            int width = 1 << zoom;
            int centerX = (int)Math.Floor((139.7671 + 180) / 360 * width);
            double latitude = 35.6812 * Math.PI / 180;
            int centerY = (int)Math.Floor((1 - (Math.Asinh(Math.Tan(latitude)) / Math.PI)) / 2 * width);
            for (int x = centerX - 2; x <= centerX + 2; x++)
            {
                for (int y = centerY - 2; y <= centerY + 2; y++)
                {
                    string url = template.Replace("{z}", zoom.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
                        .Replace("{x}", x.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
                        .Replace("{y}", y.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
                    endpoints.Add(new(zoom, x, y), new(url));
                }
            }
        }

        bool rich = detail != MapDetail.Base || detailComparison is not null;
        string schema = rich ? MapTileSchemaIds.OpenMapTilesCartography : MvtDecoder.OpenMapTilesSchemaId;
        var labels = new OnlineLabelCatalog(engine, family, schema) { UseTileLabels = sceneViewport };
        string? profileCatalog = sceneProfile is not null ? Environment.GetEnvironmentVariable("LUMYTE_MAP_PROFILE_CATALOG") : null;
        if (profileCatalog is not null && File.Exists(profileCatalog))
        {
            labels.LoadFrozen(profileCatalog);
        }

        var profile = new MapTileLoadProfile(rich ? "openfreemap-cartography-v1" : "openfreemap-tokyo-v1", maxDecodedBytes: (rich ? 256 : 32) * 1024 * 1024, maxReservationBytesPerTile: (rich ? 272 : 40) * 1024 * 1024);
        var policy = new HttpMvtPolicy(scope, "public", maxEntries: 75, maxResidentBytes: 128 * 1024 * 1024, maxInFlight: 4, freshness: TimeSpan.FromHours(1));
        var registration = new HttpMvtRegistration("openfreemap-tokyo", scope.AbsolutePath, profile, policy, endpoints, rich ? MvtSchema.OpenMapTilesCartography : MvtSchema.OpenMapTilesBaseGeometry);
        await using var source = new HttpMvtSource(registration);
        UiApplicationBuilder builder = UiApplication.CreateBuilder();
        if (desktop)
        {
            if (fillMethod is { } fill)
            {
                Lumyte.UI.Application.UiHostPresenter.PreviewFactory = device => new FillMethodDesktopPreview(device, fill);
            }
            else if (strokeMethod is { } method)
            {
                Lumyte.UI.Application.UiHostPresenter.PreviewFactory = device => new StrokeMethodDesktopPreview(device, method);
            }

            builder.UseDesktop(new() { Title = $"Lumyte — OpenFreeMap / Tokyo — {(fillMethod is { } selectedFill ? $"Fill: {selectedFill} / Stroke: GpuPatches" : strokeMethod?.ToString() ?? "Default")} — drag to pan, wheel to zoom", ClientSize = compact ? new(640, 480) : new(1024, 768) });
        }
        else
        {
            builder.UseHeadless(new() { ClientSize = compact ? new(640, 480) : new(1024, 768) });
        }

        builder.Services.AddMemoryManagement();
        builder.Services.AddSingleton(registration.Mvt);
        builder.Services.AddSingleton(source);
        builder.Services.AddSingleton(labels);
        builder.Services.AddResources(resources => resources.UseSource<HttpMvtSource>().AddSourcePipeline<MapTileContent, OnlineMapResourceStage>());
        var initialized = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        OnlineContent? content = null;
        if (sceneViewport)
        {
            if (!desktop || fillMethod is not null || strokeMethod is not null)
            {
                throw new ArgumentException("--scene-viewport requires desktop and the standard renderer, without --fill-method or --stroke-method.");
            }
        }

        builder.UseContent(services => content = new OnlineContent(services.GetRequiredService<ResourceManager>(), registration, endpoints.Keys.ToArray(), text, initialized, labels, detail, rich, drawingCpuBytes, fillMethod == FillMethod2D.GpuScanline && Environment.GetEnvironmentVariable("LUMYTE_PROGRESSIVE_DRAWING") != "0", sceneProfile is not null || sceneViewport));
        await using UiApplication app = builder.Build();
        Task run = app.RunAsync();
        try
        {
            Task startup = await Task.WhenAny(run, initialized.Task).WaitAsync(TimeSpan.FromMinutes(2));
            await startup;
            if (!initialized.Task.IsCompletedSuccessfully)
            {
                throw new InvalidOperationException("The application ended before the live map initialized.");
            }

            if (verify)
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(detailComparison is not null ? 20 : sceneProfile is not null ? 5 : benchmark is null && profileInput is null && drawingComparison is null && fillComparison is null ? 2 : 10));
                await WaitForTilesAsync();
                OnlineContent ready = content!;
                var page = new UiAutomationPage(ready.Context!.Automation);
                MapCamera before = await app.Dispatcher.InvokeAsync(() => ready.Map.Camera, deadline.Token);
                await using (IUiAutomationInputLease lease = await ready.Context.Automation.AcquireInputAsync(deadline.Token))
                {
                    await ready.Context.Automation.RunOnUiThreadAsync(
                        surface =>
                    {
                        lease.Dispatch(surface, new UiWheelInput(new(500, 350), new(0, 40)));
                        if (Math.Abs(ready.Map.Camera.Zoom - before.Zoom + 0.25) > 0.000001)
                        {
                            throw new InvalidOperationException("Ordinary UI wheel input did not zoom the live map.");
                        }

                        lease.Dispatch(surface, new UiWheelInput(new(500, 350), new(0, -40)));
                        if (Math.Abs(ready.Map.Camera.Zoom - before.Zoom) > 0.000001)
                        {
                            throw new InvalidOperationException("Ordinary UI wheel input did not restore the live zoom.");
                        }

                        lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Down, new(500, 350)));
                        lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Move, new(540, 370)));
                        lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Up, new(540, 370)));
                        if (ready.Map.Camera.Longitude == before.Longitude)
                        {
                            throw new InvalidOperationException("Ordinary pointer drag did not pan the map.");
                        }

                        return true;
                    },
                        deadline.Token);
                }

                await WaitForTilesAsync();
                if (sceneProfile is not null)
                {
                    bool compareCoverage = Environment.GetEnvironmentVariable("LUMYTE_SCANLINE_COVERAGE_CACHE_BYTES") == "Compare";
                    bool compareQuads = Environment.GetEnvironmentVariable("LUMYTE_GLYPH_QUAD_MODE") == "Compare";
                    bool compareFallback = Environment.GetEnvironmentVariable("LUMYTE_GLYPH_FALLBACK_MODE") == "Compare";
                    if (Environment.GetEnvironmentVariable("LUMYTE_MAP_TEXT_RENDERER") == "Compare" || compareQuads || compareFallback || compareCoverage || profileCatalog is not null)
                    {
                        labels.Freeze();
                        await WaitForTilesAsync();
                        if (profileCatalog is not null && !File.Exists(profileCatalog))
                        {
                            labels.SaveFrozen(profileCatalog);
                        }

                        Directory.CreateDirectory(sceneProfile);
                        string fingerprint = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(await File.ReadAllBytesAsync(font, deadline.Token)));
                        string fixture = JsonSerializer.Serialize(
                            new
                            {
                                dataset = scope.AbsoluteUri,
                                font = Path.GetFileName(font),
                                fontSha256 = fingerprint,
                                family,
                                detail,
                                labels.PreparedNames,
                                frozenCatalog = true,
                                catalogNamesSha256 = labels.FrozenFingerprint(),
                                catalogFingerprintFormat = "SHA256 of UTF-8 JSON [{Layer,Name}], sorted ordinal by Layer then Name",
                                modeOrder = compareCoverage ? new[] { "CoverageOff", "CoverageOn" } : compareFallback ? new[] { "Standard", "Builder" } : compareQuads ? new[] { "Reference", "Lightweight" } : Environment.GetEnvironmentVariable("LUMYTE_MAP_TEXT_RENDERER") == "Compare" ? new[] { "Vector", "Mtsdf" } : new[] { Environment.GetEnvironmentVariable("LUMYTE_MAP_TEXT_RENDERER") ?? "Mtsdf" },
                                coverageBytesByMode = compareCoverage ? new Dictionary<string, long> { ["CoverageOff"] = 0, ["CoverageOn"] = 64L * 1024 * 1024 } : null,
                                sessionResidentBytes = 2L * 1024 * 1024 * 1024,
                                textRenderer = compareCoverage ? "Mtsdf" : null,
                                glyphQuadMode = compareCoverage ? "Lightweight" : null,
                                glyphFallbackMode = compareCoverage ? "Builder" : null,
                            },
                            new JsonSerializerOptions { WriteIndented = true });
                        await File.WriteAllTextAsync(Path.Combine(sceneProfile, "fixture.json"), fixture, deadline.Token);
                    }

                    await MapSceneViewportProfile.RunAsync(ready.Context.Automation, ready.Map, sceneProfile, deadline.Token);
                }

                if (virtualProfile is not null)
                {
                    await MapVirtualScrollProfile.RunAsync(ready.Context.Automation, ready.Map, virtualProfile, deadline.Token);
                }

                if (contentProfile is not null)
                {
                    await MapDrawingContentProfile.RunAsync(ready.Context.Automation, ready.Map, contentProfile, deadline.Token);
                }

                if (navigationCheck is not null)
                {
                    Func<Task>? waitForDrawing = sceneViewport
                        ? () => ready.Diagnostics.WaitForGlyphsSettledAsync(deadline.Token)
                        : fillMethod == FillMethod2D.GpuScanline ? () => FillMethodDesktopPreview.WaitForSettledAsync(deadline.Token) : null;
                    await MapNavigationCheck.RunAsync(ready.Context.Automation, ready.Map, page, WaitForTilesAsync, navigationCheck, deadline.Token, waitForDrawing, ready.Diagnostics);
                }

                if (profileInput is not null)
                {
                    if (sceneViewport)
                    {
                        await ready.Diagnostics.WaitForGlyphsSettledAsync(deadline.Token);
                    }

                    await MapInputProfile.RunAsync(ready.Context.Automation, () => ready.Map.Camera, profileInput, deadline.Token);
                }

                if (benchmark is not null)
                {
                    await MapGpuBenchmark.RunAsync(ready.Context.Automation, benchmark, deadline.Token);
                }

                if (drawingComparison is not null)
                {
                    await StrokeMethodBenchmark.RunAsync(ready.Context.Automation, () => ready.Map.Camera, drawingComparison, deadline.Token);
                }

                if (fillComparison is not null)
                {
                    await FillMethodBenchmark.RunMapAsync(ready.Context.Automation, WaitForTilesAsync, fillComparison);
                }

                if (detailComparison is not null)
                {
                    await MapDetailBenchmark.RunAsync(ready.Context.Automation, ready.Map, ready.SetDetail, WaitForTilesAsync, labels, detailComparison, deadline.Token);
                }

                if (screenshot is not null)
                {
                    if (desktop && fillMethod == FillMethod2D.GpuScanline)
                    {
                        await FillMethodDesktopPreview.WaitForSettledAsync(deadline.Token);
                        Console.WriteLine($"fill-preview settled: {FillMethodDesktopPreview.IsSettled}");
                    }
                    else if (desktop && sceneViewport)
                    {
                        await ready.Diagnostics.WaitForGlyphsSettledAsync(deadline.Token);
                    }

                    byte[] png;
                    if (offscreen)
                    {
                        using var device = WgpuDevice.Create();
                        Task<byte[]> capture = await ready.Context.Automation.RunOnUiThreadAsync(surface => CaptureOffscreenAsync(device, surface, deadline.Token), deadline.Token);
                        png = await capture;
                    }
                    else
                    {
                        png = await page.ScreenshotAsync(deadline.Token);
                    }

                    await File.WriteAllBytesAsync(screenshot, png, deadline.Token);
                }

                Console.WriteLine($"Decoded OpenFreeMap layers: {labels.ObservedLayers}");
                await app.Dispatcher.InvokeAsync(
                    () =>
                    {
                        string drawing = sceneViewport ? ready.Diagnostics.TileDiagnostics()
                            : $"labels={ready.Map.LastRecordedLabels}; names={labels.PreparedNames}; drawingContents={ready.Map.ReadyDrawingContents}; drawingCpuBytes={ready.Map.RetainedDrawingCpuBytes}; drawingBuilds={ready.Map.PendingDrawingBuilds}; drawingError={ready.Map.DrawingBuildError?.Message}";
                        Console.WriteLine($"OpenFreeMap live tiles ready: {ready.Map.ReadyVisibleTiles}/{ready.Map.VisibleTiles.Count}; pan and wheel verified; camera={ready.Map.Camera}; {drawing}; {(desktop ? "desktop GPU" : offscreen ? "wgpu offscreen GPU, no presentation" : "headless record-only")}.");
                    },
                    deadline.Token);
                if (!keepOpen)
                {
                    await app.StopAsync();
                }

                async Task WaitForTilesAsync()
                {
                    while (!await app.Dispatcher.InvokeAsync(() => content?.IsReady() == true, deadline.Token))
                    {
                        if (run.IsCompleted)
                        {
                            await run;
                            throw new InvalidOperationException("Application stopped before live tiles were ready.");
                        }

                        await Task.Delay(20, deadline.Token);
                    }
                }
            }

            await run;
        }
        finally
        {
            await app.StopAsync();
            if (desktop && (fillMethod is not null || strokeMethod is not null))
            {
                Lumyte.UI.Application.UiHostPresenter.PreviewFactory = null;
            }
        }
    }

    private static async Task<byte[]> CaptureOffscreenAsync(IGraphicDevice device, UiSurface surface, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        surface.UpdateLayout();
        uint width = checked((uint)surface.RootElement.Size.X);
        uint height = checked((uint)surface.RootElement.Size.Y);
        var canvas = new Canvas2D();
        canvas.Begin();
        surface.Record(canvas);
        DrawList2D direct = canvas.End();
        using IGraphicsTexture target = device.CreateTexture(new() { Width = width, Height = height, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource });
        using IGraphicsTextureView view = target.CreateView();
        using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault());
        var output = new RenderTarget2D { View = view, PixelScale = 1, LoadOp = AttachmentLoadOp.Clear, ClearColor = new(1, 1, 1, 1) };
        using PreparedDraw2D immediate = await renderer.PrepareAsync(direct, output);
        uint alignment = device.GetTextureCopyLayout(TextureFormat.Rgba8Srgb).BytesPerRowAlignment;
        uint pitch = (((width * 4) + alignment - 1) / alignment) * alignment;
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = pitch * height, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        var color = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorRead | ResourceAccess.ColorWrite);
        var copyRead = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead);
        var copyWrite = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyWrite);
        commands.Barrier(new TextureBarrierDesc { Texture = target, Range = new(0, 1, 0, 1), Before = default, After = color, BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment });
        immediate.Record(commands);
        commands.Barrier(new TextureBarrierDesc { Texture = target, Range = new(0, 1, 0, 1), Before = color, After = copyRead, BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource });
        commands.CopyTextureToBuffer(new() { Texture = target, Width = width, Height = height }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = pitch, RowsPerImage = height });
        commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = copyWrite, After = new(PipelineStage.Host, ResourceAccess.HostRead) });
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
        await readback.MapAsync();
        byte[] padded = new byte[readback.Count];
        readback.CopyTo(padded);
        readback.Unmap();
        commands.Dispose();
        byte[] pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            padded.AsSpan((int)(y * pitch), (int)(width * 4)).CopyTo(pixels.AsSpan((int)(y * width * 4)));
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!pixels.Any(value => value != 0))
        {
            throw new InvalidOperationException("GPU readback is fully transparent; map display is not verified.");
        }

        return UiSampleScreenshot.Encode(width, height, pixels);
    }

    private static async Task<(Uri Scope, string Template)> DiscoverAsync()
    {
        using var handler = new SocketsHttpHandler { AllowAutoRedirect = false, AutomaticDecompression = DecompressionMethods.None, UseCookies = false, UseProxy = false, MaxResponseHeadersLength = 16, MaxResponseDrainSize = 0 };
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://tiles.openfreemap.org/planet");
        request.Headers.UserAgent.ParseAdd("Lumyte.Maps.Sample/1.0");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        response.EnsureSuccessStatusCode();
        await using Stream stream = await response.Content.ReadAsStreamAsync(deadline.Token);
        byte[] bytes = new byte[65537];
        int length = 0;
        while (length < bytes.Length)
        {
            int read = await stream.ReadAsync(bytes.AsMemory(length), deadline.Token);
            if (read == 0)
            {
                break;
            }

            length += read;
        }

        if (length == bytes.Length)
        {
            throw new InvalidDataException("TileJSON exceeds 64 KiB.");
        }

        using var document = JsonDocument.Parse(bytes.AsMemory(0, length), new() { MaxDepth = 16 });
        string template = document.RootElement.GetProperty("tiles")[0].GetString() ?? throw new InvalidDataException("Missing tile URL.");
        const string Suffix = "{z}/{x}/{y}.pbf";
        if (!template.StartsWith("https://tiles.openfreemap.org/planet/", StringComparison.Ordinal) || !template.EndsWith(Suffix, StringComparison.Ordinal) || template.Length > 512)
        {
            throw new InvalidDataException("Unexpected OpenFreeMap tile endpoint.");
        }

        var scope = new Uri(template[..^Suffix.Length]);
        if (!scope.AbsolutePath.StartsWith("/planet/", StringComparison.Ordinal) || scope.AbsolutePath.Contains('{'))
        {
            throw new InvalidDataException("Tile scope must remain in the planet directory.");
        }

        _ = new HttpMvtPolicy(scope, "metadata-validation");
        Console.WriteLine($"OpenFreeMap dataset: {scope}; bounded Tokyo region, zooms 12–14, 75 registered endpoints; on-demand, no offline save.");
        return (scope, template);
    }

    private sealed class OnlineContent : IUiApplicationContent, IUiApplicationGraphicsContent
    {
        private readonly ParleyTextLayoutProvider _text;
        private readonly TaskCompletionSource _initialized;
        private readonly OnlineLabelCatalog _labels;
        private readonly bool _rich;
        private readonly bool _sceneRendering;
        private bool _stopping;

        internal OnlineContent(ResourceManager resources, HttpMvtRegistration registration, MapTileId[] tiles, ParleyTextLayoutProvider text, TaskCompletionSource initialized, OnlineLabelCatalog labels, MapDetail detail, bool rich, long drawingCpuBytes, bool deferTileDrawing = false, bool sceneRendering = false)
        {
            _text = text;
            _initialized = initialized;
            _sceneRendering = sceneRendering;

            (_labels, Detail, _rich) = (labels, detail, rich);
            var options = new MapSessionOptions
            {
                VirtualizeDrawingContent = (!sceneRendering || labels.UseTileLabels) && Environment.GetEnvironmentVariable("LUMYTE_VIRTUAL_SCROLL") != "0",
                DeferUnpreparedTileDrawing = !sceneRendering && deferTileDrawing,
                SelectVisibleTiles = true,
                MaxResidentTiles = 75,
                MaxPendingTiles = 75,
                MaxPrefetchTiles = labels.UseTileLabels ? 16 : 8,
                MaxRetainedDrawingCpuBytes = sceneRendering ? 0 : drawingCpuBytes,
                MaxResidentCpuBytes = rich ? 2L * 1024 * 1024 * 1024 : 512 * 1024 * 1024,
                MaxRecordingCpuBytes = rich ? 2L * 1024 * 1024 * 1024 : 512 * 1024 * 1024,
                MaxLabelCandidates = 65536,
                MaxLabels = 512,
            };
            Map = new(resources, new OnlineTileSet(registration), labels.Style(detail), options, tiles);
            Map.SetCamera(new(139.7671, 35.6812, 14));
        }

        public MapSession Map { get; }

        public UiApplicationWindowContext? Context { get; private set; }

        public MapDetail Detail { get; private set; }

        public bool IsStopped => Map.IsStopped;

        internal MapSceneDiagnostics Diagnostics { get; } = new();

        public bool IsReady()
        {
            if (Map.Failures.Count > 0 || Map.MaintenanceFailure is not null)
            {
                throw new InvalidOperationException($"Live tile load failed: {string.Join("; ", Map.Failures)}", Map.MaintenanceFailure);
            }

            return Context is not null && Map.VisibleTiles.Count > 0 && Map.ReadyVisibleTiles == Map.VisibleTiles.Count && Map.InFlightTiles == 0 && _labels.PendingNames == 0;
        }

        public async ValueTask InitializeAsync(UiApplicationWindowContext context, CancellationToken cancellationToken)
        {
            Context = context;
            string[] captions = ["基本", "建物・緑地", "地名・道路名・POI", "高密度ラベル", "MapLibre"];
            Lumyte.UI.CoreCompose.Definitions.Grid controls = Grid(columns: Enumerable.Repeat(new UiGridTrack(1, true), captions.Length).ToArray(), with: [Grid.Cell(row: 1)]);
            var buttons = new List<Lumyte.UI.Widget>();
            foreach (MapDetail mode in Enum.GetValues<MapDetail>())
            {
                buttons.Add(Button(onClick: () => SetDetail(mode), testId: $"detail-{mode}", with: [Grid.Cell(column: (int)mode)])[Panel()[Rectangle(fill: new SRgba<float>(0.90f, 0.92f, 0.93f, 1)), Lumyte.UI.Media.UiTextContext.Provide(_text, Text(value: captions[(int)mode]))]]);
            }

            controls.Children.Initialize(buttons.ToArray());

            bool tiled = _labels.UseTileLabels && Diagnostics.Variant != "ChromeOnly";
            var view = new MapView
            {
                Session = Map,
                Rendering = tiled ? MapRenderingMode.Tiled : _sceneRendering ? MapRenderingMode.External : MapRenderingMode.Canvas,
                TileLayer = tiled ? new() { FrameCompleted = Diagnostics.Record } : null,
                ClipToBounds = true,
                TestId = "map",
            };
            if (tiled && Diagnostics.Variant == "MapOnly")
            {
                await context.View.SetInitialRootAsync(
                    Grid(rows: new UiGridTrack[] { new(28), new(_rich ? 32 : 0), new(1, true), new(28) })[SizedBox(with: [Grid.Cell(row: 2)])[view]],
                    cancellationToken);
                _initialized.TrySetResult();
                return;
            }

            Lumyte.UI.CoreCompose.Definitions.Grid root = Grid(rows: new UiGridTrack[] { new(28), new(_rich ? 32 : 0), new(1, true), new(28) })[
                Lumyte.UI.Media.UiTextContext.Provide(_text, Text(value: _rich ? "TOKYO | Drag to pan • Wheel to zoom | 表示密度をボタンで切り替え" : "TOKYO  |  Drag to pan • Wheel to zoom  |  Bounded demo, zoom 12–14; no place labels", with: [Grid.Cell()])),
                controls,
                SizedBox(with: [Grid.Cell(row: 2)])[view],
                Lumyte.UI.Media.UiTextContext.Provide(_text, Text(value: "OpenFreeMap | © OpenMapTiles | © OpenStreetMap contributors — openstreetmap.org/copyright", with: [Grid.Cell(row: 3)]))];
            Lumyte.UI.CoreCompose.Definitions.Panel screen = Panel()[Rectangle(fill: new SRgba<float>(0.98f, 0.98f, 0.97f, 1)), root];
            await context.View.SetInitialRootAsync(screen, cancellationToken);
            _initialized.TrySetResult();
        }

        public void Advance()
        {
            Map.Advance();
            if (!_stopping && _labels.Advance() && Detail is MapDetail.Labels or MapDetail.Dense or MapDetail.MapLibre)
            {
                Map.SetStyle(_labels.Style(Detail));
            }
        }

        public void SetDetail(MapDetail detail)
        {
            Detail = detail;
            Map.SetStyle(_labels.Style(detail));
            Console.WriteLine(_labels.UseTileLabels ? $"map-detail: {detail}, tile-local labels" : $"map-detail: {detail}, prepared names={_labels.PreparedNames}, pending={_labels.PendingNames}");
        }

        public void BeginStop()
        {
            _stopping = true;
            Map.BeginStop();
        }

        public async ValueTask RetireAsync()
        {
            await _labels.RetireAsync();
            await Map.DisposeAsync();
        }

        public ValueTask ReleaseAsync() => ValueTask.CompletedTask;

        public ValueTask RebuildGraphicsAsync(UiApplicationWindowContext context) => ValueTask.CompletedTask;
    }

    private sealed class OnlineTileSet(HttpMvtRegistration registration) : MapTileSet("openfreemap-tokyo", registration.Policy.Scope.AbsolutePath, registration.Mvt.Schema == MvtSchema.OpenMapTilesCartography ? MapTileSchemaIds.OpenMapTilesCartography : MvtDecoder.OpenMapTilesSchemaId, 12, 14, "© OpenMapTiles; © OpenStreetMap contributors", registration.Mvt.Profile)
    {
        public override ResourceKey<MapTileContent> GetKey(MapTileId id) => registration.GetKey(id);
    }
}
```

## ProgressiveFillBenchmark

<!-- lumyte:declarations -->

```csharp
using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Wgpu;
using Lumyte.UI.SampleSupport;

namespace Lumyte.Maps.Sample;

internal static class ProgressiveFillBenchmark
{
    internal static async Task RunAsync(string directory, IReadOnlyList<(string Phase, DrawList2D Source)> sources, Vector2 size, string backend)
    {
        Directory.CreateDirectory(directory);
        if (Environment.GetEnvironmentVariable("LUMYTE_FILL_PROGRESSIVE_PROFILE") == "1")
        {
            await ProfileAsync(directory, sources, size, backend);
            return;
        }

        var target = new DrawingTargetInfo2D { PixelScale = 1.5f, Description = new() { Width = (uint)(size.X * 1.5f), Height = (uint)(size.Y * 1.5f), Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };
        using IDisposable owner = backend == "Direct3D12" ? Direct3D12Device.Create(new() { AdapterIndex = uint.Parse(Environment.GetEnvironmentVariable("LUMYTE_D3D12_ADAPTER_INDEX") ?? "0", System.Globalization.CultureInfo.InvariantCulture) }) : WgpuDevice.Create();
        var device = (IGraphicDevice)owner;
        var baselineFrames = new List<object>();
        byte[] expected;
        using (var baseline = new FillMethodRenderer2D(device, target, FillMethod2D.GpuScanline))
        {
            foreach ((string _, DrawList2D source) in sources)
            {
                await baseline.RenderAsync(source, capturePixels: false);
            }

            await baseline.RenderAsync(sources[0].Source, capturePixels: false);

            foreach ((string phase, DrawList2D source) in sources)
            {
                FillMethodFrame2D frame = await baseline.RenderAsync(source, capturePixels: false);
                baselineFrames.Add(new { phase, frame.PrepareMilliseconds, frame.RecordMilliseconds, frame.SubmitWaitMilliseconds, frame.FrameMilliseconds });
            }

            expected = (await baseline.RenderAsync(sources[^1].Source)).Pixels;
            for (int index = 0; index < 12; index++)
            {
                FillMethodFrame2D frame = await baseline.RenderAsync(sources[^1].Source, capturePixels: false);
                baselineFrames.Add(new { phase = "final-ready", frame.PrepareMilliseconds, frame.RecordMilliseconds, frame.SubmitWaitMilliseconds, frame.FrameMilliseconds });
            }
        }

        var frames = new List<object>();
        var checks = new List<object>();
        using var progressive = new ProgressiveFillRenderer2D(device, target);
        long started = Stopwatch.GetTimestamp();
        int firstVisible = -1;
        int sequence = 0;
        await SettleAsync(sources[0].Source, "initial");
        double initialMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        foreach ((string phase, DrawList2D source) in sources)
        {
            await FrameAsync(source, phase);
        }

        long settling = Stopwatch.GetTimestamp();
        await SettleAsync(sources[^1].Source, "settle");
        double settleMilliseconds = Stopwatch.GetElapsedTime(settling).TotalMilliseconds;
        ProgressiveFillFrame2D final = await progressive.RenderAsync(sources[^1].Source, true);
        int differentBytes = expected.Zip(final.Pixels).Count(pair => pair.First != pair.Second);
        int maximumByteError = expected.Zip(final.Pixels).Max(pair => Math.Abs(pair.First - pair.Second));
        double maximumLinearError = expected.Zip(final.Pixels).Select((pair, index) => Math.Abs(Linear(pair.First, index % 4 == 3) - Linear(pair.Second, index % 4 == 3))).Max();
        checks.Add(new { phase = "final", differentBytes, maximumByteError, maximumLinearError, expectedBytes = expected.Length, actualBytes = final.Pixels.Length });
        using (var reference = new FillMethodRenderer2D(device, target, FillMethod2D.CpuScanline))
        {
            byte[] oracle = (await reference.RenderAsync(sources[^1].Source)).Pixels;
            double oracleError = oracle.Zip(final.Pixels).Select((pair, index) => Math.Abs(Linear(pair.First, index % 4 == 3) - Linear(pair.Second, index % 4 == 3))).Max();
            checks.Add(new { phase = "cpu-reference", maximumLinearError = oracleError });
            if (oracleError > (1.0 / 16) + .009)
            {
                throw new InvalidOperationException($"Progressive result exceeds the existing linear coverage tolerance: {oracleError}.");
            }
        }

        await File.WriteAllBytesAsync(Path.Combine(directory, "baseline-final.png"), UiSampleScreenshot.Encode(target.Description.Width, target.Description.Height, expected));
        await File.WriteAllBytesAsync(Path.Combine(directory, "progressive-final.png"), UiSampleScreenshot.Encode(target.Description.Width, target.Description.Height, final.Pixels));
        for (int index = 0; index < 12; index++)
        {
            await FrameAsync(sources[^1].Source, "ready");
        }

        await File.WriteAllTextAsync(Path.Combine(directory, "results.json"), JsonSerializer.Serialize(new { backend, preparationBudgetMilliseconds = 2, firstVisible, initialMilliseconds, settleMilliseconds, baselineFrames, frames, checks }, new JsonSerializerOptions { WriteIndented = true }));
        if (maximumLinearError > (1.0 / 16) + .009)
        {
            throw new InvalidOperationException($"Progressive result differs in {differentBytes} bytes.");
        }

        async Task<ProgressiveFillFrame2D> FrameAsync(DrawList2D source, string phase)
        {
            ProgressiveFillFrame2D frame = await progressive.RenderAsync(source);
            if (firstVisible < 0 && frame.VisibleGroups > 0)
            {
                firstVisible = sequence;
            }

            frames.Add(new { sequence = sequence++, phase, elapsedMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds, frame = frame with { Pixels = [] } });
            if (frame.Error is not null)
            {
                throw new InvalidOperationException(frame.Error);
            }

            if (frame.PublishedGroups > 0 || phase == "ready")
            {
                Console.WriteLine($"progressive {phase}: {frame.VisibleGroups}/{frame.DesiredGroups}, pending={frame.PendingGroups}, prepare={frame.PreparationMilliseconds:F2}, record={frame.RecordMilliseconds:F2}, frame={frame.FrameMilliseconds:F2} ms");
            }

            return frame;
        }

        async Task SettleAsync(DrawList2D source, string phase)
        {
            long began = Stopwatch.GetTimestamp();
            for (int index = 0; index < 3000 && Stopwatch.GetElapsedTime(began).TotalSeconds < 120; index++)
            {
                if ((await FrameAsync(source, phase)).Complete)
                {
                    return;
                }
            }

            throw new TimeoutException("Progressive preparation did not converge.");
        }
    }

    private static async Task ProfileAsync(string directory, IReadOnlyList<(string Phase, DrawList2D Source)> sources, Vector2 size, string backend)
    {
        string timingVariable = backend == "Direct3D12" ? "LUMYTE_DIRECT3D12_GPU_TIMINGS" : "LUMYTE_WGPU_GPU_TIMINGS";
        string? previousTiming = Environment.GetEnvironmentVariable(timingVariable);
        bool gpuTimings = Environment.GetEnvironmentVariable("LUMYTE_FILL_GPU_TIMINGS") == "1";
        string timingPath = Path.Combine(Path.GetFullPath(directory), "startup.gpu.jsonl");
        Environment.SetEnvironmentVariable(timingVariable, gpuTimings ? timingPath : null);
        try
        {
            var target = new DrawingTargetInfo2D { PixelScale = 1.5f, Description = new() { Width = (uint)(size.X * 1.5f), Height = (uint)(size.Y * 1.5f), Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };
            using IDisposable owner = backend == "Direct3D12" ? Direct3D12Device.Create(new() { AdapterIndex = uint.Parse(Environment.GetEnvironmentVariable("LUMYTE_D3D12_ADAPTER_INDEX") ?? "0", System.Globalization.CultureInfo.InvariantCulture) }) : WgpuDevice.Create();
            using var renderer = new ProgressiveFillRenderer2D((IGraphicDevice)owner, target);
            var frames = new List<object>();
            var transitions = new List<object>();
            DrawList2D initial = sources[0].Source;
            await SettleAsync(initial, "initial");
            for (int round = 0; round < 3; round++)
            {
                foreach (string phase in new[] { "static", "pan", "zoom", "return-static" })
                {
                    timingPath = Path.Combine(Path.GetFullPath(directory), $"round-{round}-{phase}.gpu.jsonl");
                    File.WriteAllText(timingPath, string.Empty);
                    Environment.SetEnvironmentVariable(timingVariable, gpuTimings ? timingPath : null);
                    if (phase is "static" or "return-static")
                    {
                        await SettleAsync(initial, $"{round}-{phase}");

                        // Exclude the settle commands from the GPU sample file.
                        File.WriteAllText(timingPath, string.Empty);
                    }

                    IEnumerable<DrawList2D> inputs = phase is "static" or "return-static" ? Enumerable.Repeat(initial, 120) : sources.Where(source => source.Phase == phase).Select(source => source.Source);
                    int index = 0;
                    foreach (DrawList2D source in inputs)
                    {
                        ProgressiveFillFrame2D frame = await renderer.RenderAsync(source);
                        frames.Add(new { round, phase, index = index++, frame = frame with { Pixels = [] } });
                    }

                    Console.WriteLine($"progressive-profile: round={round}, phase={phase}, frames={index}");
                    await SaveAsync();
                }
            }

            ProgressiveFillFrame2D screenshot = await renderer.RenderAsync(initial, true);
            await File.WriteAllBytesAsync(Path.Combine(directory, "final.png"), UiSampleScreenshot.Encode(target.Description.Width, target.Description.Height, screenshot.Pixels));
            await SaveAsync();

            async Task SettleAsync(DrawList2D source, string phase)
            {
                long started = Stopwatch.GetTimestamp();
                for (int count = 1; count <= 3000 && Stopwatch.GetElapsedTime(started).TotalSeconds < 120; count++)
                {
                    ProgressiveFillFrame2D frame = await renderer.RenderAsync(source);
                    if (frame.FailedGroups > 0)
                    {
                        throw new InvalidOperationException(frame.Error ?? "Visible preparation failed.");
                    }

                    if (frame.Complete)
                    {
                        transitions.Add(new { phase, count, milliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds });
                        return;
                    }
                }

                throw new TimeoutException($"Preparation did not converge: {phase}.");
            }

            Task SaveAsync() => File.WriteAllTextAsync(Path.Combine(directory, "results.json"), JsonSerializer.Serialize(new { backend, gpuTimings, scope = "offscreen renderer; captured UI commands; excludes Map recording, presentation and capture", width = target.Description.Width, height = target.Description.Height, transitions, frames }, new JsonSerializerOptions { WriteIndented = true }));
        }
        finally
        {
            Environment.SetEnvironmentVariable(timingVariable, previousTiming);
        }
    }

    private static double Linear(byte value, bool alpha)
    {
        double channel = value / 255.0;
        return alpha ? channel : channel <= .04045 ? channel / 12.92 : Math.Pow((channel + .055) / 1.055, 2.4);
    }
}
```

## StrokeMethodBenchmark

<!-- lumyte:declarations -->

```csharp
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Wgpu;
using Lumyte.UI;
using Lumyte.UI.Automation;
using Lumyte.UI.SampleSupport;

namespace Lumyte.Maps.Sample;

internal static class StrokeMethodBenchmark
{
    internal static async Task RunAsync(IUiAutomationHost host, Func<MapCamera> camera, string directory, CancellationToken cancellationToken)
    {
        float panStep = float.Parse(Environment.GetEnvironmentVariable("LUMYTE_STROKE_PAN_STEP") ?? "2", CultureInfo.InvariantCulture);
        if (!float.IsFinite(panStep) || panStep <= 0 || panStep > 64)
        {
            throw new InvalidOperationException("The comparison pan step must be in (0,64] logical pixels.");
        }

        Directory.CreateDirectory(directory);
        var inputs = new List<object>();
        var snapshots = new List<DrawList2D>();
        Vector2 logicalSize = await host.RunOnUiThreadAsync(surface => surface.RootElement.Size, cancellationToken);
        MapCamera before = await host.RunOnUiThreadAsync(_ => camera(), cancellationToken);
        bool moved = false, allConsumed = true;
        await using (IUiAutomationInputLease lease = await host.AcquireInputAsync(cancellationToken))
        {
            snapshots.Add(await CaptureAsync());
            await DispatchAsync(UiPointerPhase.Down, Vector2.Zero);
            for (int step = 1; step <= 12; step++)
            {
                float offset = step <= 6 ? step * panStep : (12 - step) * panStep;
                await DispatchAsync(UiPointerPhase.Move, new(offset, offset * 0.5f));
                snapshots.Add(await CaptureAsync());
                await Task.Delay(TimeSpan.FromMilliseconds(1000.0 / 60), cancellationToken);
            }

            await DispatchAsync(UiPointerPhase.Up, Vector2.Zero);

            async Task DispatchAsync(UiPointerPhase phase, Vector2 offset)
            {
                object sample = await host.RunOnUiThreadAsync(
                    surface =>
                {
                    Vector2 point = new Vector2(320, 240) + offset;
                    bool consumed = lease.Dispatch(surface, new UiPointerInput(lease.PointerId, phase, point));
                    MapCamera current = camera();
                    moved |= Math.Abs(before.Longitude - current.Longitude) > 0.000001 || Math.Abs(before.Latitude - current.Latitude) > 0.000001;
                    allConsumed &= consumed;
                    return new { phase = phase.ToString(), x = point.X, y = point.Y, consumed, camera = current };
                },
                    cancellationToken);
                inputs.Add(sample);
            }

            async Task<DrawList2D> CaptureAsync() => await host.RunOnUiThreadAsync(
                surface =>
            {
                surface.UpdateLayout();
                var canvas = new Canvas2D();
                canvas.Begin();
                surface.Record(canvas);
                return canvas.End();
            },
                cancellationToken);
        }

        MapCamera after = await host.RunOnUiThreadAsync(_ => camera(), cancellationToken);
        if (!moved || !allConsumed || Math.Abs(before.Longitude - after.Longitude) > 0.000001 || Math.Abs(before.Latitude - after.Latitude) > 0.000001)
        {
            throw new InvalidOperationException("The comparison input sequence did not restore the camera.");
        }

        await File.WriteAllTextAsync(Path.Combine(directory, "inputs.json"), JsonSerializer.Serialize(new { before, after, moved, allConsumed, panStep, inputs }, new JsonSerializerOptions { WriteIndented = true }), cancellationToken);
        var frames = new List<(string Phase, DrawList2D Source)>();
        frames.AddRange(Enumerable.Repeat(("warmup", snapshots[0]), 15));
        frames.AddRange(Enumerable.Repeat(("static", snapshots[0]), 8));
        frames.AddRange(snapshots.Skip(1).Select(source => ("pan", source)));
        frames.AddRange(Enumerable.Repeat(("settle", snapshots[^1]), 8));
        const float Scale = 1.5f;
        uint width = (uint)(logicalSize.X * Scale), height = (uint)(logicalSize.Y * Scale);
        var target = new DrawingTargetInfo2D { PixelScale = Scale, Description = new() { Width = width, Height = height, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource } };
        var references = new Dictionary<DrawList2D, byte[]>(ReferenceEqualityComparer.Instance);
        string? previous = Environment.GetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS");
        var results = new List<object>();
        bool pixelsValid = true;
        try
        {
            Environment.SetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS", Path.Combine(directory, "startup.jsonl"));
            using var device = WgpuDevice.Create();
            StrokeRenderingMethod2D[] methods = Enum.GetValues<StrokeRenderingMethod2D>();
            string? selected = Environment.GetEnvironmentVariable("LUMYTE_STROKE_METHOD");
            if (selected is not null)
            {
                methods = [Enum.Parse<StrokeRenderingMethod2D>(selected)];
            }

            string? allRegionsOption = Environment.GetEnvironmentVariable("LUMYTE_STROKE_ALL_REGIONS");
            int run = 0;
            foreach (StrokeRenderingMethod2D method in methods.Concat(methods.Reverse()))
            {
                int round = run++ / methods.Length;
                string timingPath = Path.Combine(directory, method + "-" + round + ".jsonl");
                File.WriteAllText(timingPath, string.Empty);
                Environment.SetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS", timingPath);
                using var renderer = new StrokeMethodRenderer2D(device, target, method, partition: Environment.GetEnvironmentVariable("LUMYTE_STROKE_REGIONS") != "0", retainPlacements: Environment.GetEnvironmentVariable("LUMYTE_STROKE_PLACEMENTS") != "0", allRegions: allRegionsOption is null ? null : allRegionsOption != "0", tuning: Environment.GetEnvironmentVariable("LUMYTE_STROKE_TUNING") != "0");
                Environment.SetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS", Path.Combine(directory, method + "-" + round + "-prewarm.jsonl"));
                long prewarmStarted = Stopwatch.GetTimestamp();
                int prewarmFrames = 0;
                do
                {
                    await renderer.RenderFrameAsync(snapshots[prewarmFrames % snapshots.Count], cancellationToken, capturePixels: false);
                    prewarmFrames++;
                }
                while (prewarmFrames < snapshots.Count * 2 || Stopwatch.GetElapsedTime(prewarmStarted).TotalSeconds < 5);

                double prewarmMilliseconds = Stopwatch.GetElapsedTime(prewarmStarted).TotalMilliseconds;
                Environment.SetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS", timingPath);
                var measured = new List<(string Phase, StrokeMethodFrameResult2D Frame, DrawList2D Source)>();
                foreach ((string phase, DrawList2D source) in frames)
                {
                    StrokeMethodFrameResult2D frame = await renderer.RenderFrameAsync(source, cancellationToken, capturePixels: false);
                    measured.Add((phase, frame, source));
                    Console.WriteLine($"stroke-method {method}/{phase}: prepare={frame.PrepareMilliseconds:F2} ms, frame={frame.FrameMilliseconds:F2} ms, upload={frame.UploadBytes}, allocated={frame.AllocatedBytes}, strips={frame.Strips}, atlases={frame.AtlasPages}");
                }

                var timings = File.ReadLines(timingPath).Select(line =>
                {
                    using var row = JsonDocument.Parse(line);
                    return new
                    {
                        Total = row.RootElement.GetProperty("totalMilliseconds").GetDouble(),
                        Compute = row.RootElement.GetProperty("computeMilliseconds").GetDouble(),
                        Render = row.RootElement.GetProperty("renderMilliseconds").GetDouble(),
                        ComputePasses = row.RootElement.GetProperty("targets").EnumerateArray().Count(target => target.GetProperty("kind").GetString() == "compute"),
                    };
                }).ToArray();
                double[] gpu = timings.Select(timing => timing.Total).ToArray();
                if (gpu.Length != measured.Count)
                {
                    throw new InvalidOperationException($"GPU timing count mismatch: {method}: {gpu.Length}/{measured.Count}");
                }

                if (method == StrokeRenderingMethod2D.ComputeTiles && timings.Any(timing => timing.Compute <= 0 || timing.ComputePasses == 0))
                {
                    throw new InvalidOperationException("Compute work is missing from GPU timestamp capture.");
                }

                Environment.SetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS", Path.Combine(directory, method + "-" + round + "-validation.jsonl"));
                if (references.Count == 0)
                {
                    using var baseline = new StrokeMethodRenderer2D(device, target, StrokeRenderingMethod2D.CpuTriangles, partition: false, tuning: false);
                    foreach (DrawList2D source in snapshots)
                    {
                        references.Add(source, (await baseline.RenderFrameAsync(source, cancellationToken)).Pixels);
                    }
                }

                var validation = new Dictionary<DrawList2D, (object Quality, string Hash)>(ReferenceEqualityComparer.Instance);
                for (int index = 0; index < snapshots.Count; index++)
                {
                    DrawList2D source = snapshots[index];
                    StrokeMethodFrameResult2D frame = await renderer.RenderFrameAsync(source, cancellationToken);
                    byte[] reference = references[source];

                    object quality = Quality(reference, frame.Pixels, out bool valid);
                    pixelsValid &= valid;
                    validation.Add(source, (quality, Convert.ToHexString(SHA256.HashData(frame.Pixels))));
                    if (round == 0 && (index == 0 || index == 6))
                    {
                        string image = method + (index == 0 ? "-static.png" : "-pan.png");
                        await File.WriteAllBytesAsync(Path.Combine(directory, image), UiSampleScreenshot.Encode(width, height, frame.Pixels), cancellationToken);
                    }
                }

                object[] data = measured.Select((sample, index) => (object)new
                {
                    phase = sample.Phase,
                    sample.Frame.PrepareMilliseconds,
                    sample.Frame.RecordSubmitWaitMilliseconds,
                    sample.Frame.FrameMilliseconds,
                    sample.Frame.ReadbackMilliseconds,
                    sample.Frame.UploadBytes,
                    sample.Frame.AllocatedBytes,
                    sample.Frame.Shapes,
                    sample.Frame.Primitives,
                    sample.Frame.Strips,
                    sample.Frame.AtlasPages,
                    sample.Frame.Preparation,
                    sample.Frame.CommonPrepareMilliseconds,
                    sample.Frame.RecordMilliseconds,
                    sample.Frame.SubmitWaitMilliseconds,
                    gpuMilliseconds = gpu[index],
                    computeMilliseconds = timings[index].Compute,
                    renderMilliseconds = timings[index].Render,
                    computePasses = timings[index].ComputePasses,
                    quality = validation[sample.Source].Quality,
                    hash = validation[sample.Source].Hash,
                }).ToArray();
                results.Add(new
                {
                    method = method.ToString(),
                    round,
                    allRegions = renderer.RetainsAllRegions,
                    prewarmFrames,
                    prewarmMilliseconds,
                    frames = data,
                    phases = new[] { "static", "pan", "settle" }.Select(phase => new
                    {
                        phase,
                        prepare = Summary(measured.Where(sample => sample.Phase == phase).Select(sample => sample.Frame.PrepareMilliseconds)),
                        frame = Summary(measured.Where(sample => sample.Phase == phase).Select(sample => sample.Frame.FrameMilliseconds)),
                        gpu = Summary(measured.Select((sample, index) => (sample.Phase, Time: gpu[index])).Where(sample => sample.Phase == phase).Select(sample => sample.Time)),
                        compute = Summary(measured.Select((sample, index) => (sample.Phase, Time: timings[index].Compute)).Where(sample => sample.Phase == phase).Select(sample => sample.Time)),
                    }).ToArray(),
                });
                bool regionPartition = Environment.GetEnvironmentVariable("LUMYTE_STROKE_REGIONS") != "0";
                await File.WriteAllTextAsync(Path.Combine(directory, "results.json"), JsonSerializer.Serialize(new { width, height, scale = Scale, panStep, validationOutsideTiming = true, regionPartition, retainedPlacements = Environment.GetEnvironmentVariable("LUMYTE_STROKE_PLACEMENTS") != "0", allRegions = allRegionsOption, tuning = Environment.GetEnvironmentVariable("LUMYTE_STROKE_TUNING") != "0", results }, new JsonSerializerOptions { WriteIndented = true }), cancellationToken);
            }

            if (!pixelsValid)
            {
                throw new InvalidOperationException("Stroke-method pixel comparison exceeded the declared tolerance; see results.json.");
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS", previous);
        }
    }

    private static object Quality(byte[] reference, byte[] actual, out bool valid)
    {
        int differingPixels = 0;
        double maxLinearError = 0;
        for (int offset = 0; offset < reference.Length; offset += 4)
        {
            bool different = false;
            for (int channel = 0; channel < 4; channel++)
            {
                different |= reference[offset + channel] != actual[offset + channel];
                double error = channel == 3 ? Math.Abs(reference[offset + channel] - actual[offset + channel]) / 255.0
                    : Math.Abs(Decode(reference[offset + channel]) - Decode(actual[offset + channel]));
                maxLinearError = Math.Max(maxLinearError, error);
            }

            differingPixels += different ? 1 : 0;
        }

        valid = maxLinearError <= (1.0 / 16) + 0.008;
        return new { differingPixels, maxLinearError, withinOneSample = valid };

        static double Decode(byte value)
        {
            double v = value / 255.0;
            return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }
    }

    private static object Summary(IEnumerable<double> source)
    {
        double[] values = source.Order().ToArray();
        return new { count = values.Length, mean = values.Average(), p50 = values[(values.Length - 1) / 2], p95 = values[(int)((values.Length - 1) * 0.95)], p99 = values[(int)((values.Length - 1) * 0.99)], max = values[^1], overBudget = values.Count(value => value > 1000.0 / 60) };
    }
}
```

## StrokeMethodDesktopPreview

<!-- lumyte:declarations -->

```csharp
using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.UI.Application;

namespace Lumyte.Maps.Sample;

// A real window preview. Rendering completes before the host acquires/presents
// the window frame; unlike the benchmark, it includes live scene recording.
internal sealed class StrokeMethodDesktopPreview(IGraphicDevice device, StrokeRenderingMethod2D method) : IUiDrawingPreview
{
    private StrokeMethodRenderer2D? _renderer;
    private TextureDesc? _description;
    private DrawList2D? _drawing;
    private DrawingSceneEntry2D[] _entries = [];

    public void Dispose() => _renderer?.Dispose();

    public async ValueTask<UiPreviewSubmit?> PrepareAsync(DrawingSnapshot2D scene, RenderTarget2D target, TextureBarrierDesc attachmentBarrier)
    {
        IGraphicsTexture texture = target.View.Texture;
        var description = new TextureDesc { Width = texture.Width, Height = texture.Height, Format = texture.Format, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        if (_description != description)
        {
            _renderer?.Dispose();
            _renderer = null;
            _description = null;
            _renderer = new(device, new() { Description = description, PixelScale = target.PixelScale }, method);
            _description = description;
            Console.WriteLine($"stroke-preview: {method}, {texture.Width}x{texture.Height}, optimized, live window");
        }

        IReadOnlyList<DrawingSceneEntry2D> entries = ((IDrawingSceneSource2D)scene).Entries;
        if (_drawing is null || !Matches(entries))
        {
            _drawing = Flatten(entries);
            _entries = entries.ToArray();
        }

        await _renderer!.PrepareAsync(_drawing);
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        commands.Barrier(attachmentBarrier);
        LRgba<double> clear = target.ClearColor.ToLinear<double>().PremultiplyLinear<double>();
        IRenderEncoder pass = commands.BeginRenderPass(new() { ColorAttachments = [new() { View = target.View, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store, ClearValue = new(clear.R, clear.G, clear.B, clear.A) }] });
        pass.End();
        await _renderer.RecordAsync(commands, target.View);
        commands.Finish();
        using (IGraphicsSubmission submission = device.Queue.Submit([commands]))
        {
            await submission.WaitAsync();
            commands.Dispose();
            _renderer.CompleteFrame(submission);
        }

        return null;
    }

    private static DrawList2D Flatten(IReadOnlyList<DrawingSceneEntry2D> entries)
    {
        var commands = new List<DrawingCommand2D>();
        foreach (DrawingSceneEntry2D entry in entries)
        {
            var clips = new Dictionary<ClipStack2D, ClipStack2D>(ReferenceEqualityComparer.Instance);
            foreach (DrawingCommand2D command in entry.Content.Commands)
            {
                if (entry.Transform == Matrix3x2.Identity && entry.Clips.Count == 0)
                {
                    commands.Add(command);
                    continue;
                }

                if (!clips.TryGetValue(command.State.Clip, out ClipStack2D? clip))
                {
                    var elements = entry.Clips.Select(parent => new ClipElement2D(parent.Path, parent.Transform, parent.Rule)).ToList();
                    elements.AddRange(command.State.Clip.Elements.Select(element => element with { Transform = element.Transform * entry.Transform }));
                    clip = new(elements);
                    clips.Add(command.State.Clip, clip);
                }

                commands.Add(command with { State = new(command.State.Transform * entry.Transform, clip) });
            }
        }

        return new(commands);
    }

    private bool Matches(IReadOnlyList<DrawingSceneEntry2D> entries)
    {
        if (_entries.Length != entries.Count)
        {
            return false;
        }

        for (int index = 0; index < entries.Count; index++)
        {
            DrawingSceneEntry2D previous = _entries[index], current = entries[index];
            if (previous.Node != current.Node || !ReferenceEquals(previous.Content, current.Content) || previous.Transform != current.Transform || !previous.Clips.SequenceEqual(current.Clips))
            {
                return false;
            }
        }

        return true;
    }
}
```
