# 仮想スクロールによる描画内容の準備とキャッシュ

判断は[GRAPHICS-0079](../adr/graphics/GRAPHICS-0079-viewport-driven-virtual-content.md)に記録する。汎用管理層、Drawing2Dの画像cacheと非同期調停、UI画像adapter、Map接続を実装する。可変長の測定収束と画面外のGPU先行uploadは別の拡張とする。

## 基本構造

スクロールはカメラ位置を更新し、可視集合を変更する。要素の内容はローカル座標で保持し、配置とカメラ変換を適用して描く。地図タイルは要素の一例であり、一覧の行、図面の部品、ノードエディタのノードも同じ需要管理に載せる。

```mermaid
flowchart TD
    A[ScrollController / 2Dカメラ] --> B[content座標の可視範囲]
    B --> C[VirtualViewport: 可視・先行準備・保持の需要]
    L[固定長 / 可変長 / 空間索引] --> C
    C --> D[優先度と予算を持つ準備queue]
    D --> E[不変のデータ・描画命令・事前解析cache]
    E --> C
    C --> F[可視snapshotと内容lease]
    F --> G[UI adapter: 要素の生成と接続]
    F --> H[Drawing2D adapter: scene配置と準備要求]
    H --> I[Renderer2D: GPU資産と画面タイル実行]
```

汎用の需要管理は`Lumyte.Virtualization`へ置く。`ScrollController`の入力処理と受理位置、UIの所有ツリー、Drawing2DのGPU寿命はそれぞれの既存層に残す。

実装は`src/Core/Lumyte.Virtualization`に置く。Mapは`VirtualizeDrawingContent = true`で有効にし、既存呼び出しの取得範囲を保つためライブラリ側の既定値はfalseとする。Mapサンプルでは有効にし、比較時は環境変数`LUMYTE_VIRTUAL_SCROLL=0`で従来経路を選べる。

## 三つの範囲

可視範囲に入った要素は表示対象になる。先行準備範囲では内容を準備し、保持範囲では以前の内容を再利用のために残す。先行準備した要素のUIをmountしたり、画面外の図形を毎フレーム描いたりする必要はない。

| 範囲 | 初期設定案 | 役割 |
| --- | --- | --- |
| 可視 | カメラの表示範囲 | 内容要求と描画、UIの実体化 |
| 先行準備 | 可視範囲の各辺に表示長の0.5倍を加える | 次に見える内容の取得と解析 |
| 保持 | 可視範囲の各辺に表示長の1倍を加える | 最近見た内容の再利用 |

数値は調整可能な初期案であり、性能保証ではない。bytesと件数の上限が優先する。保持範囲の外へ出た要素も、余裕がある間は最近使った順のcacheに残せる。

移動速度に応じて先行準備範囲を進行方向へ広げる。遠距離ジャンプでは旧方向の待機作業を取り消し、新しい可視集合を優先する。すでに進行している同一キーの準備は、カメラ更新のたびにやり直さない。

## 保存するもの

| 層 | 保存対象 | 無効化条件 | 所有者 |
| --- | --- | --- | --- |
| データ | 取得・decode済みモデル | データrevision | sourceまたはresource管理 |
| 内容 | ローカル座標のDrawList、文字の配置、style適用結果 | 内容・style・font依存の変更 | 仮想コンテンツcache |
| CPU事前解析 | 曲線、bounds、局所索引、strokeの派生データ | 内容・解析精度の変更 | Drawing2D準備cache |
| GPU準備 | upload済み形状・数値・glyph等 | 内容・device世代・必要品質の変更 | rendererと文字描画系 |
| 配置 | 要素とscene nodeの対応、transform、順序 | layoutと可視集合の変更 | adapter |

既存の`PrecomputedDrawingContent2D`を内容とともに保持できる。CPU解析のためだけにUI要素を生成する必要はない。描画内容が同じ間は移動で命令列を作り直さず、配置とviewを変更する。

Mapではsolidの面とstrokeの内容を汎用cacheへ移し、labelの内容cacheと画面全体の衝突判定を既存経路に残す。既存のCPU予算の3/4を仮想描画内容、1/4をlabel等の既存cacheへ割り当てる。`IVirtualContentAccounting`へDrawing2Dのowner追跡を接続し、複数styleの共通形状と解析を一度だけ計上する。

CPU準備の完了とGPU準備の完了を別々に報告する。現在の`RequestPreparation`と`AdvancePreparationAsync`はCPU準備の入口として接続できる。画面外のGPU先行uploadには、可視sceneへ追加せずuploadするadapter側の入口と転送予算が別途必要になる。

最初の実装ではCPUの先行準備までを確実に行い、GPU資産は可視化時にuploadしてrendererのcacheへ残す。GPU先行uploadを追加する場合も同じ需要優先度を使う。coreのReadyをGPU描画可能と読み替えない。

2Dの実行資産は、元命令・CPU解析・GPUバッファを一つのcache項目として保持する。表示リストから外しても同じ項目を残し、CPU・GPU・件数のいずれかの予算で項目全体を退避する。GPU走査線の実装と検証は[CPU・GPU寿命の統一](../performance/drawing2d-paired-preparation-cache.md)に記録する。

## 1フレームの処理

1. 入力を処理してカメラと表示長を確定する。
2. content座標の可視範囲と周辺範囲を更新する。
3. layout索引を分割検索し、最新世代の需要との差分を求める。
4. 準備済み内容を採用し、可視要求、周辺要求の順に作業を進める。
5. 使用する内容のleaseを取り、可視snapshotを公開する。
6. adapterがsceneの追加・削除・配置変更を行い、可視内容を描く。
7. GPU完了後にframe参照を返し、参照のないcacheから退避する。

取得待ちやworkerの終了をUIスレッドで待たない。CPU準備は協調的な区切りで止め、完了通知はownerの次の更新にまとめる。静止時の可視集合が同じなら、検索とscene差分の更新を省けるが、要求されたフレームの描画は行う。

## 画面が欠けたままになることを防ぐ

内容の状態は「待機」「利用可能」「失敗」「予算不足」とし、可視snapshotに検索未完了領域も含める。GPU側の準備状態は別に集計する。CPUとGPUの必要項目がすべて利用可能で、未検索領域もない場合だけ描画完了とする。

Mapでは新しい詳細が未準備の間、同じ場所の利用可能な親LODを代替にできる。親と子を無条件に重ねると道路や文字のalphaが変わるため、layerごとに置換領域と描画順を決める。利用可能な代替がなければ明示した読み込み表示にする。

予算不足で通常描画に戻す方針もadapterで選べる。ただし、そのCPU費用を表示し、時間予算を超えた通常描画を無制限に実行しない。キャッシュできない項目を空の保留命令へ変えて残し続ける扱いは避ける。

内容を分割する場合は、要素ごとに完全な意味を持つ描画命令を保持する。穴や自己交差、clip、半透明の順序は元の描画規則に従う。巨大な面を人工的に切断して、別々の境界AAを掛けることはしない。

## UIとの接続

現在の`UiItemVirtualization`は固定長と前後の項目数を指定する。`ScrollController`は一つのviewportに借用され、仮想項目の準備が成功した境界で位置を受理する。初期導入ではこの公開契約を維持し、範囲計算と準備済みモデルの保持を内部adapterから共有する。

background sourceが扱うのは不変モデルと描画可能な内容である。Widgetの生成、layout、mount、focus、capture、IMEの接続はUI ownerで行う。画面外に残す内容cacheと、操作中のeditor等を接続したまま保持する枠は分ける。

通常の項目は画面外へ出たらUI実体を切断し、再登場時にcacheのモデルから作る。フォーム状態や選択は安定キーを持つモデルへ置く。実体の再利用を追加する場合は、購読と入力状態を解除する契約を別途定める。

可変長では推定長と累積長索引で範囲を検索し、実測後は「先頭の安定キーと要素内offset」をanchorとして位置を補正する。初期段階は固定長と既知boundsの2次元要素を対象とし、可変長の測定収束は次の段階で加える。

## Mapとの接続

Map adapterはtile座標、source、style、内容revisionを安定キーへ対応させる。世界の繰り返し配置はinstanceを分け、同じ元tileの内容を共有する。地理座標はdoubleで検索し、描画時に近傍原点を引いてfloatへ変換する。

zoomは可視tile集合と要求する品質を変更する。連続zoomだけで元データのdecodeや命令記録をやり直さず、LOD境界やstyle依存の変更で必要な内容だけ準備する。styleが画面上の長さやzoom値に依存する場合は、その依存をrevisionまたは品質variantへ含める。

文字候補の取得と字形の準備はtile単位でcacheできる。画面全体の文字衝突判定は可視候補を集めて行い、その結果をtileの固定内容に焼き込まない。位置変化で更新する部分を、再利用できる文字内容から分ける。

## 導入順と評価

まず既知boundsの2次元要素で、需要管理、CPU内容cache、snapshot lease、状態診断を実装する。Mapの既存取得とDrawList生成をsourceとして接続し、進行中作業の引き継ぎと予算拒否を確認する。次に固定長一覧の内部adapterへ共有し、可変長測定とGPU先行uploadを追加する。

評価は次の条件で行う。

| 条件 | 確認する指標 |
| --- | --- |
| 静止・準備済み | 内容生成回数、CPU検索時間、2D準備時間、GPU時間 |
| 一定速度の往復 | cache命中率、再生成数、可視化後の待機frame数 |
| 高速移動と遠距離ジャンプ | 初回表示と完全表示までの時間、破棄作業量 |
| zoomとresize | 内容再利用率、品質別準備数、文字の更新時間 |
| 小予算と失敗注入 | 状態別件数、未完了の理由、回復可能性 |
| 長時間移動 | CPU/GPU常駐量、予約量、pendingの最長待機時間 |

60fpsに向けてframeのCPUとGPUを個別に測り、p95とp99も比較する。先読みを増やして平均待機を減らした場合も、可視描画を圧迫していないか確認する。計測前の改善率や、未知の内容への移動でも完全表示を維持する保証は置かない。

## Drawing2DとUIの画像仮想化契約

データの取得、UI要素の実体化、描画の画像化は独立した処理とする。
通常の入力可能な一覧を一律にbitmapへ変換しない。既存の
`UiItemVirtualization`と`ScrollController`は引き続きUI要素と受理位置を管理する。
画像化可能な安定した描画部分だけを`IUiImageLayer`として接続する。

### 依存と責務

```mermaid
flowchart TD
    UI[UI.Core: layout / input / owner dispatcher] --> D[Drawing2D: virtual viewport / image cache / rasterizer]
    MapUI[Maps.UI: cameraと画像配置] --> UI
    MapUI --> D
    Maps[Maps: source / geography / style / LOD / labels] --> D
    D --> Core[Core.Virtualization: bounded CPU demandとlease]
    D --> Device[Graphics.Abstractions: deviceとsubmission]
```

新しいproduction経路に`Drawing2D.RenderGraph`、`Graphics.RenderGraph`、
`Graphics.Pipelines`、`Graphics.Hosting`または特定backendへの参照を追加しない。
Draw2Dの実行は`Renderer2D`を直接使う。古いgraph用tile rasterizerは既存の
明示的なgraph利用者のために残すが、共通画像cacheやMaps.UIの隠れた代替にはしない。

- `DrawingVirtualViewport2D<TKey,TMetadata>`はCPU内容準備、画像化、
  exact-revisionの採用、失敗・予算不足の状態を調停する。
- `IVirtualContentSource<TKey,DrawingVirtualContent2D<TMetadata>>`は不変scene、
  出力サイズ・formatとmetadataを返す。返した`VirtualContent`のownerがsceneを所有する。
  sourceは予算内で作り、live UI要素を参照しない。
- `IDrawingImageRasterizer2D`は借用sceneを完了まで保持する。
  `DirectDrawingTileRasterizer2D`はDraw2Dだけで画像を生成し、実submission完了後に公開する。
- `DrawingVirtualSurface2D<TKey>`は完成画像のLRUと可視frameのpinを管理する。
- `UiVirtualImageLayer<TKey,TMetadata>`はviewportを借用し、ownerで需要を更新し、
  `Acquire`で待たずに完成画像だけを取り出す。
  dispatcher付きconstructorはworker完了・予算返却をUIのframe要求へまとめる。
- Mapは地理座標、world wrap、style、LOD、label選択と画面配置を保持する。
  独自の画像所有者と非同期画像workerを共通viewportへ置き換える。

`Update`、`Advance`、cache参照とframe取得は同一ownerで直列化する。
`WorkAvailable`は任意threadの通知であり、その場でUIを変更しない。
UI adapterのdispatcherはownerへqueueする必要がある。

### 安定キー・品質revision・配置

`DrawingVirtualRequest2D`のkeyは内容の識別子、revisionは内容と画像品質の識別子とする。
content/style/font、device世代、実ピクセル密度やformat等の画像依存が変わればrevisionを変える。
平行移動はrevisionに含めず、`Destination`と`Clip`だけを更新する。
`ContentBounds`と`VirtualView`はdoubleのモデル空間、画像配置は近傍原点からのfloatとする。

同じkeyは一つのbounded需要集合で一度だけ指定する。描画順は入力順とし、
古いrevisionの非同期結果を新しい内容として採用しない。
Mapのworld wrapによる複数表示はMapの配置層で展開し、元画像の内容を共有する。
`MissingCount`は未完成の可視項目を明示する。予算拒否を完成扱いにせず、
通常描画や古い世代への切替は利用者が明示的に選ぶ。

### 画像予算と所有権

`DrawingImageBudget2D`を全世代で共有する。課金には次のすべてを含める。

1. 割当前に確保した制作中の`DrawingImageReservation2D`。
2. cacheが所有する完成画像。
3. cacheから退避した後も表示frameがpinしている画像。
4. 提出結果や完了が不明で隔離されている画像。

これは単一mip・単一layerのlogical texel bytesであり、driverの物理VRAM総量ではない。
rendererの保持資産、文字atlas、backend固有のallocation overheadは別予算とする。
`MaxCachedImageBytes`は一世代の完成cache、共有ledgerは総量を制限する。
Mapでは`MaxImageBytes`を世代別cache上限、`MaxTotalImageBytes`を
active/fallback/制作中/退避frameの共通上限とする。
可視cacheを保護したまま予算が尽きれば`BudgetLimited`で待ち、pin返却後に再試行する。

rasterizer実装は呼出時にreservationを`Move()`して排他的に所有する。
元のholderを呼出側がDisposeしても進行中の課金は消えない。
公開時はreservationの`Publish`で所有画像へ移し、採用されなければproducerが画像を破棄する。
同じ画像を複数cache項目のownerとして登録しない。

### frame寿命と提出制御

`AcquireFrame`は配置をコピーし、各画像へ独立pinを取得する。
UI adapterは平行移動と正の軸scaleを適用する。
cacheを更新・退避・破棄しても、取得済みframeの画像と配置を変更しない。

`DrawingFrameAdmission2D`はforegroundの`OnSubmitted`から最大一つの制作creditを渡す。
これは制作負荷のpacingであり、画像を読んだGPU処理の完了証明ではない。
headlessでpacingしない場合は完了済みcallbackを指定する。
`UiImageLayerFrame.Complete`とframeのDisposeは、GPUと古いbindingの読み取り終了、
または提出されなかったことの確定後にだけ行う。

`CancellationToken`は不要作業や待機を止めるだけで、native資源の早期解放を許可しない。
既知のreceiptの待機失敗ではreceiptと資源を保持し、次のdrainで完了確認を再試行する。
Submitがthrowしてreceiptが得られなければ、受理の成否を推測せず隔離する。
ownerがdeviceの`WaitForRetirementAsync`等でnative世代の終了を確認した後にだけ、
workerの`ReleaseAfterDeviceRetirement`を呼ぶ。timeout、device-loss通知だけを終了確認にしない。

終了順序は次のとおりとする。

1. UIからlayerを取り外し、更新と新しい提出を止める。
2. viewportの`StopAsync`でproducerを取消・drainする。完成画像はfallback用に保持できる。
3. presenterの未完了frameと古いbindingをdrainしてpinを返す。
4. adapterを切断し、viewportを`DisposeAsync`してcache ownerを返す。
5. 借用rasterizerを`DisposeAsync`し、最後にdeviceやtext等の共有資産を破棄する。

adapterのDisposeは借用viewportを同期的に待たず、通知接続を切るだけとする。
失敗したnative解放はownerが保持し、完了確認またはdevice retirement後に再試行する。

### 画像化の適用範囲

画像化の入力はtile-localな純粋Draw2D sceneとする。
現行direct workerは一画像を一回のsubmissionで描く。
旧graph workerのregion分割数を性能保証として引き継がない。
入力sceneの準備時間と画像制作時間は別々に計測する。

親clipとpainter orderを保ち、境界AA、半透明、group opacity、filterの意味を変える
任意の命令分割はしない。gutterが必要ならsourceが余白込みsceneと画像sizeを用意し、
配置とclipおよびrevisionにその契約を反映する。
Graph専用layer/effect命令、回転・skew・負scaleの画像layerはこのadapterの対象外であり、
通常Draw2Dで描ける構成へ明示的に分離する。Graphへ自動的に切り替えない。

focus、pointer capture、IME、editor等のUI要素の寿命はUI側で管理する。
操作中要素を画像cacheへ移して入力処理の代わりにしない。

### 検証の分離

`Lumyte.Graphics.Virtualization.Tests`はCPU recording deviceでkey/revision、
非同期採用、画像予約・pin・退避、停止、owner通知と提出失敗を検査する。
CPU fakeの成功をshader実行や画素一致の証拠にしない。
`Lumyte.Graphics.Virtualization.Tests.Gpu`はWgpu deviceでdirect描画とcache画像の
画素を比較し、cache退避後もUI frameのpinが有効なことを確認する。
software Vulkanでも同じGPU API経路を通す。
依存境界は`modules/build/tests/Lumyte.Build.ArchitectureTests`のxUnitテストでproduction参照の推移閉包を検査する。
