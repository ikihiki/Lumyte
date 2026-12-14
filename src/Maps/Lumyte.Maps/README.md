# Lumyte.Maps

CPU上で扱うXYZ識別子、倍精度のWebメルカトル座標、不変のMVT形状モデルを提供します。zoom 0での世界幅は512論理pixelです。Xは世界を繰り返し、Yは繰り返しません。各レイヤーは固有のextent、入力順、型付き属性、タイル外の余白を含む座標、ポリゴン輪郭の向きを保持します。

ローカルMVTのsourceとpipelineの使い方は[入力パッケージのREADME](../Lumyte.Maps.Mvt/README.md)を参照してください。OSM XMLや`.osm.pbf`の解釈、任意のオンライン配信元の選択、外部スタイルの完全互換性は提供しません。[MapLibre Style v8の限定読込み](../../../docs/design/maplibre-style-import.md)を利用できます。対応するアプリケーションスキーマを明示して使用します。

## タイル単位の準備と表示

UI でタイルを表示するときは [MapView](../Lumyte.Maps.UI/README.md) に `Rendering = MapRenderingMode.Tiled` を指定し、アプリケーションから毎フレーム `map.Advance()` を呼びます。以降は独自に画面合成する場合の手順です。

`MapSession.CreateTileViewport(text, rasterizer)` で地図に表示用の `MapTileViewport` を接続します。取得と描画は同じカメラ、表示サイズ、登録範囲、先読み候補を使います。アプリケーションは専用の `TextDrawingContext2D` と `IDrawingTileRasterizer2D` を渡します。RenderGraph を使う場合は Builder で描画部品を選んだ `DrawingTileRasterizer2D` を渡せます。

タイル内の文字は `text.BeginPreparationBatch()` で要求をまとめ、`batch.CompleteAsync()` でそのタイルの準備を待ちます。キャンセルの範囲もこのバッチに限られます。同じ描画パスで連続する準備済みの文字列は `DrawContentInstances` で一括記録し、途中にベクター描画や未準備の文字があれば区切ります。次の準備でテキストキャッシュから退避されても、記録済みの描画資源はタイルのシーンが保持します。メモリ予算には各配置を個別に計上します。

複数フレームを並行して扱う場合は、所有スレッドで `map.Advance()` の後に `MapTileFrameLease lease = viewport.AcquireFrame(offset, scale, format)` を呼びます。`lease.Frame.Images` は次の取得後も有効です。画面の送信時に `viewport.OnFrameSubmitted()` を呼び、GPU の読み取りと旧バインディングの置き換えが完了してから `lease.Complete()` で返します。送信前に中止したフレームは `lease.Dispose()` で返します。送信結果が不明なときは GPU 完了またはデバイス退役の確認まで保持してください。借用中は手動の `Advance`、`ReleaseRetired`、表示領域の破棄はできません。画面送信のないホストでは `MapTileViewportOptions.Unpaced = true` で送信通知なしに準備を進められます。

`MapTileViewportOptions.MaxRegionsPerFrame` は、画面の送信通知を受けてから次の通知を待つまでに描画できるタイル内の区画数です。既定値は 1 です。2 にすると、分割されたタイルの 2 区画を順番に描画できます。次のタイルには未使用分を持ち越しません。値を増やすと初期表示の待ち時間が短くなる場合がありますが、画面の描画と GPU を取り合うため、操作中のフレーム間隔も確認してください。`Unpaced` が有効な場合は送信通知を待ちません。

タイルの準備を並列化するには `MaxConcurrentBuilds` を指定します。既定値は 1 です。2 以上ではラベル生成のコールバックが複数のワーカーから同時に呼ばれるため、共有するデータを保護してください。文字アトラスを使う処理と画像の描画は直列です。

`PreviewGeometry` にレイヤーの選択条件を指定すると、初回に限り、不透明な背景を持つラベル付きスタイルで対象の地物を先に表示します。既定では無効です。`MapTileFrame.IsPreview` が有効な間、`ReadyCount` は簡易表示の枚数を示し、`IsComplete` は false です。通常の描画に移ると、ズーム変更時と同様に前の画像を下に敷きます。選択した地物は再描画するため、全体の完了が遅くなる場合があります。

初期表示で地物を再利用する場合は `SeparateInitialLabels` を有効にします。背景が不透明で、地物の後に通常合成のラベルが続く場合に限り、地物画像に透明なラベル画像を重ねます。地物の初期描画中は同じズームで移動しても最大 1 画面分の描画を続けます。地物が揃わない場合や、地物が画像予算の半分を超える場合は通常の描画に戻ります。初期表示で保持した地物は同じ描画世代の間だけ使い、追加のタイルやデータの更新分は通常どおり 1 枚にまとめて描画します。2 枚を重ねると画像メモリの使用量が増え、中間画像の丸めやサンプリングによって色に差が生じます。

地物とラベルを 1 枚にまとめるには `CompositeInitialLabels` を指定します。`SeparateInitialLabels` と同じ条件で地物を先に表示し、`IDrawingTileCompositor2D` が利用できる場合は公開中の地物を新しい画像に GPU で描いてから、同じ画像にラベルを重ねます。合成が成功したタイルから元の地物画像を退役させます。フレームの読み取りが終わるまで元の画像は有効です。合成に対応しない描画実装では 2 枚を重ねる方式になります。`MapTileFrame.CompositedCount` は合成した可視画像の枚数で、`ImageBytes` は保持中の画像の合計です。処理中・退役待ちの画像や作業領域は含みません。

描画を毎フレーム完了させるホストでは、次の手順も使えます。

1. 所有スレッドでカメラと論理表示サイズを更新し、毎フレーム `map.Advance()` を呼びます。UI の `MapView` では `Rendering = MapRenderingMode.External` にして、入力とサイズの管理を任せます。
2. 同じスレッドで `MapTileFrame frame = viewport.Advance(offset, scale, format)` を呼びます。左上の論理座標、物理倍率、描画形式を指定します。可視タイルから準備し、地形と文字を含む画像が GPU 上で完成した順に公開します。
3. `frame.Images` を順に合成します。配置用のバッファは次の `viewport.Advance` で再利用します。過去の配置を比較する場合は更新前に `frame.Images.ToArray()` で値を保存してください。配列をコピーしても画像の寿命は延長されません。RenderGraph では `DrawingImageCompositor2D.AppendImages` にそのまま渡せます。画面の描画を送信した時点で `viewport.OnFrameSubmitted()` を呼び、裏で次の領域の描画を許可します。準備中も毎フレーム通知します。
4. 画像を参照する処理が完了し、前回のバインディングを置き換えた後に `viewport.ReleaseRetired()` で退避画像を解放します。次の更新までに描画を完了させます。

`MapTileLabelSource` にレイヤー名と文字列からレイアウトを返す関数を指定し、`MapLabelStyle.ForTile(source, ...)` でスタイルに登録できます。ワーカーがタイル内の名称を抽出し、同じ供給元を参照する複数の配置パスで共有します。衝突判定と位置の確定はタイル内で完結し、境界を越える文字は除外します。共有するフォント処理は各呼び出し元から安全に利用できる必要があります。

`MapTileId` と取得済みの版をキーに、[汎用仮想スクロール](../../Core/Lumyte.Virtualization/README.md) が命令と画像を保持します。水平方向に世界を繰り返す場合も同じ画像を複数箇所に配置します。パンでは位置と要求範囲を更新します。ズーム、物理倍率、描画形式の変更中は直前の画像を新しいカメラで表示します。地図データやスタイルの切り替え時は古い表示を引き継ぎません。

先読みは `MapSessionOptions.PrefetchRadius` と `MaxPrefetchTiles` に従います。有限集合は `SelectVisibleTiles` と `VirtualizeDrawingContent` を有効にすると周辺も要求します。`MapTileViewportOptions` でリングの余白、画像と命令の予算、所有側の処理時間を指定できます。接続中はレイヤー別の先行準備を止め、タイル単位で命令を作ります。

`MaxCommandBytes` はズーム世代ごとの命令全体の予算です。初期予約は描画対象のレイヤーと要素数から見積もり、ワーカーが形状と配置文字の必要量に応じて増額します。共有予算が足りないときは `MapTileState.BudgetLimited` となり、可視タイルの該当数は `MapTileFrame.BudgetLimitedCount` で確認できます。命令の準備は必要量の予約が可能になると再開します。1枚あたりの上限は `MaxTileCommandBytes`（既定 256 MiB）と `MaxLabelsPerTile`（既定 512 件）です。命令が1枚の上限を超えると準備は失敗し、ラベルは上限に達した時点で配置を打ち切ります。セッション全体を直接記録する場合の `MapSessionOptions.MaxLabels` とは独立しています。

`VisibleCount` は未取得分を含む可視タイル数、`ReadyCount` は表示できる現行画像の数です。`IsComplete` は可視範囲の完成を表し、先読みの完了は待ちません。取得や準備の失敗は `Error` に現れ、他のタイルの表示は継続します。`viewport.GetState(id, out error)` で各タイルの取得中、命令準備中、描画中、表示可能、失敗、予算不足を確認できます。取得・準備・描画の失敗は `viewport.Retry(id)` で再試行できます。

`map.BeginStop()` は取得の新規受付を停止し、命令と画像の準備をキャンセルします。`map.IsStopped` はワーカーの終了も待ちます。表示に使った GPU 処理が完了したら `viewport.DisposeAsync()` を待ってから、借用元のレンダラーと文字コンテキストを解放します。`map.DisposeAsync()` ではタイルの作業用参照が戻るのを待ってリソースを返却します。

## 固定タイル集合を表示するUI session（M2）

`MapSession`は`ResourceManager`を借用し、明示的に指定した正規化済みの固定タイル集合を所有します。既定ではカメラ変更時の新規タイル選択を行いません。HTTP、親タイルへの代替表示、先読みは行いません。親子タイルの半透明描画が重ならないよう、M2では異なるzoomを含む固定集合を明示的に拒否します。構築時に一覧の上限を検査してからコピーします。`SetViewport`は論理的な需要だけを変更し、幅・高さがともに正のとき`Advance`が取得を配送します。配送時は完了枠とprofileの予約量全体を確保し、取消しない`RetainAsync`の終端結果を回収するまで保持します。採用時にはResourcesの正確な内容世代をPinし、revisionとbyte計上を検査してreferenceとleaseを保持します。cache hitでも未cache取得と同じ保持サイズを全額計上します。

常駐予算に収まらない固定集合の残りは待機状態になります。表示中の固定タイルを退避したり、全タイル読込み済みと誤って報告したりしません。失敗は診断情報として保持し、実行器のqueue満杯は通信再試行ではなく待機へ戻します。

`BeginStop`は配送と公開を停止し、`Advance`は終端結果の回収を続けます。`IsStopped`はGPU使用の完了を意味しません。ホストはGPU使用を完了させてから`DisposeAsync`を呼びます。並行する解放呼出しは進行中の試行を共有し、未完了のreference／lease解放状態は再試行用に保持します。借用Managerはsessionとホストframeの退役まで生存させてください。所有者による操作はすべて直列化します。

`Record`は通常のアンチエイリアス付きviewport clipと、内部タイル境界のdevice pixel centerに基づく全pixel所有clipを使い、余白付きパスと輪郭方向を維持します。背景、全タイル共通のスタイルpass、正規化タイルと入力featureの順（同一sort key）で描きます。Canvas状態を復元し、読込みやGPU送信は行いません。座標はdoubleのカメラ原点を引いてからfloatへ変換し、ホストのDPIを二重適用しません。`MaxRecordingCpuBytes`は一回の記録でのパス・命令変換領域を保守的に事前検査します。ホストsnapshotと準備済みGPU資源には別予算が必要であり、process全体のメモリ上限や実測の高速化を示すものではありません。手作り試験だけで、任意の都市データとの互換性や無継ぎ目を保証しません。

`MapView`はsessionを一つ借用してmountし、変更通知の購読・解除と既存UIのローカル記録再利用を行います。unmountしてもsessionを解放しません。同じmount済みElementで借用sessionを交換する操作は公開前に拒否するため、交換時はElementの識別子を変えてください。

### 検証方法

リポジトリの環境とSDKで、`tests/Maps`内のRelease試験を実行します。実GPUでの読戻しは明示的に有効化します。

```sh
LUMYTE_MAPS_GPU_TESTS=1 VK_DRIVER_FILES=/usr/share/vulkan/icd.d/radeon_icd.json dotnet test tests/Maps/Lumyte.Maps.Session.Tests -c Release
```

CPU試験は記録までを対象とします。NativeのGPU実行、trim付きpublish、NativeAOT publish、Browser実行は別々の検証です。一つの成功から他の成功を推測せず、[検証手順](../../../tests/Maps/README.md)と実装の検証記録を確認してください。

### タイルの所有境界と固定集合の繰返し表示

内部の所有境界には`ClipOwnershipRect`を使います。targetのDPIと累積した変換を適用した後、device pixel centerの共有辺判定で所有を分割し、所有pixelでは形状のアンチエイリアス用サンプルを維持します。カメラ座標やパス頂点を丸めず、隣接する半透明の余白付きタイルで独立した部分clip coverageが乗算されることを防ぎます。平行移動、軸方向の拡縮、反転に加え、保持型描画やReplayで加わる回転・せん断に対応します。後者はDrawing2Dの既存edge／mask／work／payload上限を使い、巨大な物理maskは準備時に拒否します。外側のUI境界は通常のアンチエイリアス付きclipを維持します。

採用済みの正規化Xタイルは、日付変更線の両側を含む可視の世界周回位置へ繰り返し表示します。固定の取得需要は変更せず、M3のタイル選択を開始しません。各表示コピーを同じ描画予算へ計上して事前検査します。記録と予算検査は投影・可視性・paintと形状型の適合条件を共有し、画面外や不適合の大量featureだけで小さな可視地図が拒否されないようにします。極端な繰返し表示数は、無制限にviewportを走査せず、パス確保前に拒否します。

## 有限タイル集合のパン・ズーム（M3）

`new MapSessionOptions { SelectVisibleTiles = true }` ではコンストラクターの一覧を有限のローカル入力の全候補として扱います。この一覧は `MaxPendingTiles` 以下で、複数 zoom を登録できます。`SetCamera`／`SetViewport` は需要だけを変更し、次の `Advance` が可視の既知 ID を安定順で配送します。`SourceZoom` は連続 zoom の floor で、`VisibleTiles` は正規化済みの可視候補です。X の world wrap は同一取得 ID を共有し、Y は繰り返しません。未知の ID／未登録 zoom／範囲外は背景になります。

この段では採用済みタイルを停止まで保持します。移動後に不要になった未配送候補は配送しませんが、配送済みの retain は取消さず終端まで回収し、予算内で採用します。可視候補・採用総数は別です。全候補分の常駐容量がなければ後続需要は待機し、古い採用データを退避しません。空間優先 queue、LRU、親 fallback、先読み、HTTP は M4 以降であり、この有限集合を無制限の空間ストリーミングとは呼びません。profile、完了枠、常駐／記録予算と停止契約は固定モードと共通です。

`MapView` は既存 UI の入力に接続します。primary pointer のドラッグは capture を取得し、capture 喪失・非活性化・unmount で終了します。ホイールの上向き 1 step は連続 zoom +0.25、位置は論理 pixel で、限界緯度への clamp を除いてポインター下の地理位置を維持します。`Pan(displacement)` と `ZoomAt(position, zoomDelta)` は同じ camera 更新を独自ホストにも公開します。UI overlay／controls の hit-test と bubbling が優先し、地図専用の OS 入力経路はありません。

## 容量制限付き空間ストリーミング（M4）

4 引数の `new MapSession(resources, tileSet, style, options)` は、tile set の対応 zoom にある正規化 XYZ を viewport から選択します。5 引数の明示一覧 constructor は M2／M3 の動作を保ちます。独自の source は `MapTileSet.GetKey` で dataset・内容版・profile を含む安定した key を返してください。未提供のローカル入力は失敗診断と背景になり、この段では通信や自動の時間ベース再試行を追加しません。

`SetCamera`／`SetViewport` は需要を dirty にするだけで、複数回の更新は次の `Advance` で最新値へまとめます。可視→穴を補う同じ内容版の祖先→先読みの順で、画面中心からの距離、正規化 ID を tie-break に使います。X の世界反復は同じ取得 ID を共有し、Y は繰り返しません。要求前に可視列数×行数を double で検査し、`MaxPendingTiles` を超えた場合は部分集合を配送せず全体を背景にして `IsDemandOverflow` を立てます。サイズを縮めれば回復します。候補と scratch も有界で、spatial の pending／resident count は最大 65,536、先読み半径は 0～2、祖先深さは 0～22 です。

- `MaxResidentTiles` は表示／cache、実行中・未採用完了、退役待ちの slot を含みます。
- `MaxResidentCpuBytes` は取得前の profile 全額予約と、採用後の保持量、未回収の退役量を含みます。完了 slot は配送前に `min(MaxInFlightTiles, MaxCompletedTiles)` の範囲で予約します。
- `MaxPrefetchTiles` と `PrefetchRadius` は先読みの候補数と近傍範囲です。可視・祖先候補の後に残った pending 容量だけを使います。
- `MaxFallbackDepth` は要求／表示できる同じ内容版の祖先の深さです。準備済み子を優先し、親は欠けている子の ownership cell だけへ clip します。親と子を同じ半透明 pixel に重ねません。

未配送で不要になった要求は除去し、配送済み `RetainAsync` は取消 token を渡さず終端まで所有します。戻った時点で内容版・profile・現在の需要を検査し、同じ内容が再び必要なら古い camera からの結果も再利用します。`GetExpectedSourceRevision(id)` は manifest が期待入力 revision を固定する場合だけ override します。既定の null は「未知」で、実際の snapshot 由来 revision の空値は拒否します。`SetTileSet` は schema と単一予約量を検証して immutable な内容版を切り替え、旧内容を新しい表示へ混在させません。

非表示で固定されていない CPU tile は LRU で退役します。単に session の参照を減らして終わりにはせず、session が `ResourceManager.TrimAsync` を配送・回収します。Manager の build view は要求した tile だけでなく published map の snapshot を pin するため、同じ Manager を借りる全 MapSession（fixed／finite を含む）で小さな maintenance barrier を共有します。退役が始まると新しい Maps retain の受付を止め、受け付け済み retain の実終端回収後に trim し、その完了を観測してから退役分を返金します。後から加わった退役は別 batch として計上します。新しい Manager、job pool、thread、`Task.Run` は作りません。

共有した他 session の live reference／pin は trim しても返却しません。その保持量は他 session に全額計上されます。Maps 以外の外部 snapshot／build view、source が所有する入力 cache、host の描画 snapshot／GPU 準備領域は別の予算です。session の上限を process 全体の物理メモリ上限とは呼びません。Manager／memory scope と host の設定も必要です。全 MapSession owner は、非表示や停止中でも既に配送した結果と maintenance を回収するため `Advance` を進め、Cooperative 実行では共有 Resources job pump も継続してください。

容量不足では不要 cache を退役し、必要な可視 tile まで無限に入れ替えません。可視集合が常駐容量を超えれば残りは待機し、`IsCapacityBlocked` を返します。進行中の予約が解消できる間は親 fallback を保ちますが、親だけで新しい可視 tile を受付できない場合は親を退役して背景へ縮退することがあります。

`BeginStop` は未配送要求を取消し、新規公開を止めます。spatial の `Advance` による `IsStopped` は、retain・退役・maintenance を実回収して producer が quiescent になったことを表します。そこから最終 `DisposeAsync`／Retire に入った後は、非同期の最終 sweep があっても quiescence を false に戻しません。最終 cleanup の完了・失敗は `DisposeAsync` の Task と `MaintenanceFailure` で観測し、失敗時は charge と後始末状態を保って再試行します。quiescence 前の早期 `DisposeAsync` は配送済み retain の終端を省略せず、未完了の間に `IsStopped` を true と主張しません。同期 wait を UI owner へ押し込みません。失敗は `MaintenanceFailure`、進行は `PendingTiles`／`RetiringTiles`／`IsMaintenanceInFlight`／`ReadyVisibleTiles` で確認できます。`ReleasedGenerationCount` は自身の trim が実際に解放した Manager generation 数であり、性能値や session 専用の物理 tile 数ではありません。

fixed／finite の通常の停止・描画規則は変えませんが、最終 `DisposeAsync` は spatial と同じ終端回収／Manager maintenance を使います。他の spatial session が先に共有 pin を返していても、最後の fixed／finite owner の解放後に未使用 generation を残し続けません。通常の fixed／finite `BeginStop` の `IsStopped` は従来どおり配送済み処理の回収を表し、最終 cleanup は `DisposeAsync` を await して確認します。すでに確立した producer quiescence は解放中や解放失敗後も保持します。最終解放失敗は `DisposeAsync` を再試行し、その実完了を await してください。

## POIの円シンボル

点と複数点は`MapGeometryType.Point`として保持し、`MapStyleLayer`の`pointRadius`で円を記録します。
半径は画面上の論理pixelで、ズームや入力extentによって拡大せず、DPIはホストが適用します。

```csharp
var points = new MapStyleLayer("poi", new(1f, 0.2f, 0.1f, 1f), pointRadius: 5);
```

半径は正の有限値で直径も有限である必要があり、同じpassでpath strokeとは併用できません。
既存のfill／stroke passは点を対象にせず、円passは線や面を対象にしません。
円は既存のstyle順、world wrap、親fallback、タイル所有clipへ接続します。
記録予算は点ごとの円命令をパス確保前に保守的に計上します。
タイルをまたぐ円を完全表示するには配信元が隣接tileにも余白付きfeatureを供給する必要があります。
水平ラベルは次節を参照してください。アイコンatlas、衝突回避や任意のOSM配信元スキーマの解釈は、この円表示には含みません。

## POI名・地名の水平文字ラベル

`MapStyleLayer.Labels`はfeatureの文字列属性（既定`name`）を、明示的に登録した`TextLayout2D`へ解決します。
フォント取得・文字組み・catalog作成は`Record`の外で行います。例えばParleyで日本語フォントを明示登録します。

```csharp
// ParleyTextEngine2D / ParleyTextOptions2D は Lumyte.Graphics.Text.Parley。
using var engine = new ParleyTextEngine2D();
string family = engine.AddFont(japaneseFontStream);
TextLayout2D tokyo = engine.CreateLayout("東京", new ParleyTextOptions2D
{
    FontFamily = family,
    FontSize = 16,
    Locale = "ja",
});
var labels = new MapLabelStyle(
    new Dictionary<string, TextLayout2D> { ["東京"] = tokyo },
    attributeName: "name",
    offset: new Vector2(8, -8));
MapStyleLayer pass = MapStyleLayer.Labels("poi", labels);
// passをMapStyleのLayersへ、円や道路より後ろの描画順として追加する。
```

catalogはordinal一致の辞書をコピーし、既定上限4096件をコピー前に検査します。
snapshotとpaintは不変参照を保持し、フォントengineの破棄後も利用できます。
文字サイズ・色はsnapshot側で指定し、offsetとともに論理pixelで維持します。
未登録文字列、属性なし、非文字列属性は表示せず、暗黙変換・フォント取得・文字組みは行いません。
新しい地名が入るストリーミングではアプリ側がcatalogを事前準備する必要があり、無制限の動的ラベルcacheではありません。
現在のcatalogは輪郭型`TextGeometry2D`に限定し、COLR paint geometryは登録時に拒否します。

point anchorが表示owner tileの半開領域にある場合だけ描き、余白featureや親fallbackの所有外anchorを除外します。
文字全体はtile境界で切らず、viewportでclipします。同じ名前でも異なるanchorは別のラベルです。
縁取り、衝突回避、線・面への配置、曲線沿い文字、繰返しと記号については[2D地図表現の対応範囲](../../../docs/design/map-cartographic-capabilities.md)を参照してください。
feature IDによるtile横断の重複統合は未対応です。

`MapSessionOptions.DeferUnpreparedTileDrawing`を有効にすると、非同期のタイル命令が未完成の間、準備済みの親タイル命令か保留マーカーを記録します。既定値は`false`です。保留は構築中か予算内で準備を進められる場合に限り、キャッシュ無効・予算不足・構築失敗・非表示の親tileでは通常記録へ戻します。構築失敗時にも表示更新を通知し、以前の保留マーカーを残しません。タイル×style passに安定した準備単位のヒントを付け、フレームをまたぐ2D準備と組み合わせて使います。対応していないレンダラーでは未完成の単位は表示されないため、利用する表示経路に合わせて選択してください。

候補点数・snapshotの描画数とpath segment数から、記録前に保守的な命令領域予算を検査します。
所有外anchorも予算には含めるため、余白が多い入力では実記録より大きく予約します。
文字snapshot・catalogの常駐領域とpaintが参照する外部資源はホストが別に予算・寿命を管理してください。

## 属性・ズーム・交通・土地利用・文字配置

[2D地図表現の対応範囲とAPI例](../../../docs/design/map-cartographic-capabilities.md)に、`MapCartographicStyle`、属性条件、追加MVT layer、破線、面輪郭、共通paint、halo、線／面／曲線沿いの文字、衝突・優先度、繰返し・記号、予算と制限をまとめています。

### 記号の方向別・動的な衝突余白

`MapLabelStyle.WithCollisionPadding(Vector4)` は top/right/bottom/left のscreen軸
logical pixelsを不変snapshotへ設定します。各値は有限の[0,512]です。
`WithCollisionPadding(MapStyleExpression)` はscalarまたはCSS順1〜4要素配列を解決し、
`ResolveCollisionPadding(feature, zoom)` で実際の4方向値を取得できます。
元の`CollisionPadding`プロパティはconstructorのscalar値を保持するため、追加設定後は
resolverを使用してください。文字・iconの拡縮・回転で余白は変わらず、fit用paddingや
実際のink寸法とは別です。単独・組合せ・可変anchor・fitの衝突／source edge判定で共通です。

MapLibre importerでは`icon-padding`にscalar／1〜4要素literal・feature／camera式、
`text-padding`にscalar literal／camera式を使用できます。textのfeature依存や配列は
拒否します。不正なcamera出力は空layerでも、feature出力はlayout欠損やsize0でも
canvas書込み前に検査します。feature依存時の可視域予約は最大512の余白で保守的に行い、
候補数・配置数・CPU容量制限と、GPU resourceの所有・submission完了・stop/drain契約は
変えません。公式rendererの配置履歴やpixel一致の保証ではありません。

### camera式による境界・組合せ表示ポリシー

`MapStyleRule.WithAvoidSymbolEdges(bool / MapStyleExpression)`と
`ResolveAvoidSymbolEdges(zoom)`で、source tile境界を越えるink／halo／衝突余白の
配置拒否をズームごとに切り替えられます。owner anchorやtileの取得範囲は変えません。

`MapStyleLayer.WithOptionalMembers(bool, bool)`またはcamera式2個のoverloadは、
icon欠損／衝突時のtext-only、text欠損／衝突時のicon-only fallbackを指定します。
全ての組合せ候補を先に試し、その後にoptional fallbackを選びます。fit・可変anchorの
上限と候補予約は変えません。`ResolveIconOptional`／`ResolveTextOptional`が現在の値を
返し、既存boolプロパティはliteral値です。literal setterは式を解除します。

MapLibreの`symbol-avoid-edges`／`icon-optional`／`text-optional`はliteralまたは
camera-only boolean式に対応します。optional式にはiconとtextの両方が必要です。
数値や文字列をbooleanへ変換せず、feature依存は準備時、不正なcamera出力は空layerでも
canvas書込み前に拒否します。resource／submission／stop契約は保持します。

### 配置済みSDF glyph runを文字列として描画する

`MapPreparedGlyphRun.Prepare(text, glyphs, bounds, advanceBounds, ...)`は、hostが文字整形・
baseline配置を完了した非空白glyphを`MapPreparedGlyphPlacement(sprite, origin)`として
受け取ります。originはborderを含むbitmap全体の左上で、logical run座標です。advance／
空白／kerning／折返しをtextから推測しません。1runは最大4096quad、キー16384 UTF16 units、
lineCount1〜256、boundsとorigin／endpointsは有限かつ65536以内です。2引数placementではboundsが全quadを含む必要があります。3引数の任意InkBoundsを使う場合は、hostが検証した保守的なink領域をboundsに含め、bitmap padding全体は別のPaddedBoundsとして保持します。これにより元の文字anchor／advanceをpaddingで動かしません。

`MapLibreTextCatalog.FromGlyphRuns(runs, fonts, size, layoutOptions, budget)`は、最大4096キー／
65536quadのtyped catalogをコピーします。これを既存のlayer-id keyed text catalogとして
MapLibre importerへ渡すと、text-fieldのlookup後もSDF maskとsource regionを保持します。
metadataのfonts／size／wrapping／spacing／justifyは実際の準備backendと一致させてください。
従来のoutline catalogへLayoutsだけをコピーし直すとfield bindingは引き継がれません。

pointの拡縮・回転、line／line-centerの各glyph tangent、literal／feature／cameraの色・透明度・
haloに既存の配置制限を使えます。run座標のgeometryとlocal sampling原点を分けるため、glyphの
配置変更でatlas画像のUVがずれません。typed SDF runではtext-halo-blurに外向きlinear fadeを
指定できますが、Gaussian filter／outline blurではありません。halo＋fadeは各glyphの宣言済み
source paddingを超えられず、選択されたglyphの不正設定はcanvas書込み前に拒否します。

pixel／catalog／run／style metadataとGPU ownerは別々にhostが合計予算を管理してください。
準備APIはGPU資源を所有・転送・解放しません。全ての消費submissionが完了するまで既存のatlas
useを保持し、保持描画の再使用にもlive useが必要です。font取得・upload・cache・device recoveryとの一体化、公式文字配置との一致はまだ未完です。

### 整形済みoutlineから距離場文字atlasを準備する

`MapLibreTextDistanceAtlas.Prepare(outlineCatalog, options, token)`は、Lumyteの既存MTSDF生成器のtrue-distance alphaを使い、文字整形済みの位置をコピーしたCPU atlasを作ります。RGBは0、alphaのcontourは0.5で、距離rangeは明示指定します。リモートPBFの距離encodingを推測する機能ではありません。元のfonts／layout／outlineを保持せず、文字anchorとadvanceを生成bitmapのpaddingから分離します。

`MapTextDistanceAtlasOptions`でatlasサイズ、pixelsPerUnit、距離range、field寸法上限、累積準備予算を指定します。最大4096field、各4096segmentで、control hullから全shelf／scratch／pixel予約を検証してから生成します。キャンセルは各同期生成呼出しの前後とコピー行の間です。元outline／fontエンジン／GPUと結果catalogの予算は別途hostが合算してください。

実upload完了後に既存`MapSpriteAtlasOwner.AdoptSdfUploaded`へPixels／Manifest／Encodingを渡し、live useのspritesを`atlas.Bind(sprites)`へ渡すと、位置を手入力せずtyped text catalogにできます。prefix付き資源名も指定可能です。元のregion／pixelRatio／range／contourを検証し、halo paddingは生成器の安全範囲内に制限します。GPU所有権、消費submission完了、stop／drainの契約は変わりません。登録済み実フォントからの整形は任意Parley adapterの`PrepareDistanceAtlas`を利用できます。

### symbol-sort-keyのタイル横断優先度

明示的な`symbol-sort-key`があるpassは、現在描画する全source tile／world copyのfeatureをまとめて安定昇順に配置します。低keyが先に衝突判定を受け、重なり許可時は高keyを後描画します。同値は従来の正規化tile／copy／layer／feature順で、読込完了時刻に依存しません。親fallbackのanchor所有判定や文字・アイコンの組み合わせ配置は既存経路を共有します。

1passあたり最大65536 feature-copy（空pathも含む）で、追加scratchを`MaxRecordingCpuBytes`に予約してからcanvasへ書き込みます。候補数／accepted数／出力予算は従来どおり別途検証します。他geometryのtile内sortは変えません。公式cross-tile履歴・bucket一致は未検証です。

### symbol-z-orderとpainter順序

`WithSymbolZOrder(MapSymbolZOrder)`またはcamera-only式で`Auto`／`ViewportY`／`Source`を指定できます。手書きAPIの既定は従来どおりSource、MapLibre importの既定はAutoです。AutoとSourceは明示sort keyを優先し、ViewportYは明示keyを使いません。Autoにkeyがなく、またはViewportYで、いずれかのcomponentがoverlapを許可するかignore-placementなら、受理したsymbolを元anchorのviewport Y昇順で描画します。camera enum／overlap／ignore-placementはそのzoomで解決します。

衝突判定は元の配置順で完了してからpainterだけを並べ替えます。glyphのoffset・rotation・可変anchorで元anchor Yを変えず、組み合わせたicon/textも同じanchorを共有します。同値は既存配置順で安定させます。追加queueは候補ごとの保守的CPU予約に含め、1passのfinallyで参照を破棄します。資源所有・GPU完了待ち・stop／drainの契約は変わりません。公式の丸め・同値逆feature順・cross-tile履歴との一致は保証しません。

### 線上文字の向きと追加回転

`MapLabelStyle.WithRotationAlignment`は`Auto`／`Map`／`Viewport`／`ViewportGlyph`またはcamera-only式を受け取ります。MapLibreの`text-rotation-alignment`も同じ経路です。単一行の準備済み文字に対し、line／line-centerのAutoはMap（glyphの中心と軸を線へ追従）、Viewportは元の線anchor位置でparagraph全体を水平配置、ViewportGlyphは中心だけ線へ追従しglyphの軸はviewportに保ちます。現在のcameraはbearing／pitchが0なのでpoint配置のMapとViewportは同じ結果です。

既存`PointRotation`／式／`ResolvePointRotation`をline glyphの追加回転にも使えます。`text-rotate`は接線またはviewport軸に加算し、map-aligned glyphの中心位置は動かしません。viewport captionは全体をanchor周りに回します。viewport offsetは回転前のlocal座標、map-aligned offsetは既存のtangent／normal座標です。map-alignedのみkeep-uprightと曲がり角制限を使います。

Viewportはcaption幅より短い有効な線でも配置しますが、空／退化した線からanchorを捏造しません。候補予約、元source anchorの所有権、衝突box、atlasの外部所有・GPU完了待ち、painter Yの元anchorは既存経路を共有します。文字整形／IO／uploadをRecord内へ追加しません。複数行line catalog、縦書き、非zero pitch／bearingや公式の曲線配置との一致は未対応／未検証です。

### 線上のrigid icon

`WithRigidLinePlacement(repeatDistance, keepUpright)`は、準備済みpoint symbolのanchor・offset・scale・paint・vector／color／SDF bindingを共有し、icon全体に一つの変換を適用します。0間隔はline-center、正の間隔は反復配置です。元snapshotは変更しません。MapLibreのicon単独layerで`symbol-placement: line／line-center`、`symbol-spacing`、`icon-rotation-alignment: auto／map／viewport`、`icon-keep-upright`に接続しています。spacing／upright／alignmentはcamera式も利用できます。

lineのAutoはMapで、接線と追加icon-rotateを合成します。Viewportではiconの軸を画面方向に保ちます。icon-offsetは元anchorからのlocal変位としてicon-size／合成回転に追従し、geometryが複数でも別々のglyphのように曲げません。keep-uprightは既定false、Map時のみ元線を正規化してから追加回転します。短い有効線もiconを置けますが、退化した線は省略します。

point pair／fitは従来どおりです。lineのicon＋text pairは下記の共通anchor経路を使います。line fitting／可変anchor、公式の反復anchor・方向履歴・bearing／pitch一致は未実装／未検証です。color bitmapのtintは追加していません。SDFの明示encodingと、全消費submission完了までの外部atlas lease・新規利用拒否／stop-drainは変わりません。読込み・upload・文字整形をRecordへ追加しません。

### 線上のicon＋text pair

`PairedSymbols`とMapLibre importerは、rigid line icon＋AlongLine textの組み合わせを受け取ります。各反復／中心候補は元の線上anchorを一つ共有し、icon／textのmap・viewport向き、upright、追加回転、offset／screen translateを独立に解決します。後ろ向きの線では、文字だけをuprightへ反転してもiconと元anchorが分離しません。

両memberの配置が成立したpairを優先し、欠落・衝突・曲がり制限・source端の不適合時は`icon-optional`／`text-optional`（camera式も可）に従います。component間は自己衝突とせず、先行symbolに対するcollision／ignore-placementを独立に保持します。accepted上限が1枠ならrequired half-pairを出さず、許可されたfallbackのみを採用します。painterのYは元anchorのままです。

両styleの現在のspacingは一致必須で、Record前に検証します。候補／出力／CPU予約は両member分を事前確保し、逆向き配列はpathごとに最大一つ共有します。静的`icon-text-fit: none`は受理しますが、line fitting／動的fit／可変anchorは明示拒否です。既存のsingle line icon／viewport textのscreen translateも一度だけ適用します。IO・整形・upload・GPU所有権や完了待ち／stop-drainは追加・変更しません。

### MVT／CLRの数値表現と型の境界

スタイルの数値評価はDoubleだけに限定せず、MVTのFloat／Double／Int64／UInt64／SInt64と、手書きfeatureのCLR整数・Decimalも有限数として扱います。size／rotation／opacity／halo／padding／offset／gap／blur／sortと配列componentで同じ型判定を使い、既存の非負・範囲・float変換上限は変えません。小整数型を含めても、Bool・Char・String・任意のIConvertibleは数値にしません。

dynamic paint／dashの暗黙Convertは廃止しました。文字列やbooleanを数値へ変える場合は式の`to-number`を明示してください。既存paintのnull時literal fallbackは維持しており、全propertyのMapLibre default／型推論を完成させる変更ではありません。wire MVTに配列型を追加していません。準備・記録の予算、式の実行上限、原子性、GPU資源の外部所有／stop-drainは従来どおりです。

Explicit color/SDF sprite upload
-------------------------------
MapSpriteUpload.StartAsync accepts immutable metadata plus caller-stable RGBA8
memory and an explicit source-retention/preparation budget. Color sprites use
sRGB textures and nearest sampling; explicitly encoded homogeneous SDF sprites
use linear UNORM textures and linear reconstruction. Mixed color/SDF manifests
are rejected before GPU allocation; split them into separate verified atlases.
The source bytes are copied before submission and need not remain live after
StartAsync returns. CompleteAsync transfers destination ownership once only
after confirmed completion; cancelled waits keep the operation alive.
Always await DisposeAsync, including on failure/abandonment, to drain staging.
The returned MapSpriteAtlasOwner retains its separate consuming-submission lease
contract. Logical byte charging does not prove driver RSS/global concurrency
limits; the device and externally retained owners remain host-managed.
MapLibreGlyphUpload now delegates to this same lifetime implementation.

Mixed source atlas partitioning:
MapLibreSpriteManifest.SelectFormat(false/true) produces homogeneous metadata
views preserving original names, coordinates, pixelRatio, content and stretch
regions. Immutable descriptors are shared; copied dictionary residency is
bounded separately and selected fingerprints are deterministic derivations.
Upload the same source pixels with each selected manifest using MapSpriteUpload.
This deliberately creates separate color-sRGB and SDF-linear textures; it does
not repack or reduce pixel residency. Budget both allocations independently.

MapSpriteCatalogUse.AcquireUnqualified([colorOwner, sdfOwner]) pins both physical
owners for one consuming submission while exposing original logical names.
Duplicate names, insufficient metadata/entry capacity and cancellation roll back
all unsubmitted leases. Existing namespaced Acquire behavior remains unchanged.

Compact physical partitions:
MapLibreSpritePixels.CropFormat selects one format and copies only its tight
entry bounding rectangle. CropToEntries rebases atlas coordinates while keeping
sprite dimensions, content/stretch coordinates and logical density unchanged.
The returned pixel owner remains independent after source disposal. Preparation
accounts original pixels/metadata, selection and rebased dictionaries, temporary
and final cropped pixels plus hashing allowance, with row-level cancellation.
An absent format rejects rather than synthesizing content. This removes unused
outer borders, not gaps between widely separated entries; full bin repacking
and added gutters are not implemented. Existing descriptor padding assumptions
and explicit SDF encoding remain caller contracts.

Fitted point labels support independent icon/text screen translations after
layout fitting. Paint translations never change the fitted text bounds or
stretch-border widths. The icon translation is applied once to the resulting
affine/nine-patch placements; text translation follows its normal point path.
Collision/viewport checks consume translated placements and existing conservative
visibility margins. Literal and camera expressions are supported as elsewhere;
rotation, icon-local offset and halo-fit restrictions remain unchanged.

Point icon-text-fit follows the upstream fitting offset order: icon-anchor is
ignored while fit is active, and intrinsic icon offset is multiplied by icon-size
rather than the fitted X/Y scale. The unfitted axis centers on the actual text
bounds, not the raw feature anchor. This applies to affine and sliced sprites,
including feature/zoom icon-offset expressions and independent paint translation.
Stretch-sliced icons also support literal/feature/camera rotation; halo fitting remains unsupported. No text reshaping is implied.

Flat-camera pitch policies:
circle-pitch-alignment / circle-pitch-scale and icon/text-pitch-alignment accept
their specified literal modes or camera-only expressions. WithFlatPitchPolicy
retains immutable policy metadata; ResolveFlatPitchPolicy validates the result.
Current MapCamera is orthographic, zero-pitch and rotation-free, so map/viewport
planes and circle perspective-scaling choices coincide exactly; auto stays
declarative. This does NOT implement a tilted/perspective camera or silently
approximate projected ellipses. Unknown modes, wrong result types and feature
dependencies reject; camera results preflight before any recording writes.

Text in fitted point pairs may rotate independently using the existing literal,
feature or camera text-rotate path. Icon fit still uses prepared unrotated text
layout bounds, so rotating text does not silently rotate/resize its icon frame.
Actual rotated text placements determine collision/viewport acceptance. Icon
rotation is independent of text rotation; line fitting remains unsupported.

Fitted icons (vector, affine sprites or stretch-sliced sprites) may rotate
independently of text using literal/feature/camera icon-rotate. Rotation is
applied around the source anchor after fitting and intrinsic local offset,
but before independent paint translation. Finite rotated matrices are checked
during fitting preflight. Stretch dimensions and shared ownership endpoints
remain in one unrotated fit frame; each slice applies the SAME final rotation
to its ownership clip and source mapping. Rotated ownership corners determine
collision/viewport bounds, not an unrotated box or full stretched source image.
Parent Replay/retained rotation and shear compose with that frame using
Drawing2D affine ownership masks. Existing1024 patches/candidate and preparation
edge/mask/work/payload limits remain. Placement recording metadata conservatively reserves
an additional32 bytes per prepared glyph and fitted patch for its frame; this
is not total CLR/GPU allocation accounting. No new resource IO, shaping, upload,
ownership transfer or submission-lifetime path is introduced.

Upload completion and cleanup are separate retry phases. Once a submission has
confirmed Completed, that proof is retained even if disposing the submission
throws after actually releasing it. A later DisposeAsync retry does not wait on
an already-disposed submission; it resumes remaining staging/texture cleanup.
A wait failure before confirmation never permits early resource release.
Sampler creation failures after completion remain retryable without losing the
already created view. Recoverable failure injection is tested against actual
Vulkan submissions; this is not automatic device-loss recovery.

Typography preparation now accepts signed letter spacing within[-64,64]em;
native Parley pixel-spacing and existing preparation/output budgets still apply.
Negative tracking is shaped before wrapping, not simulated by moving recorded
glyphs. text-justify:auto resolves left/right/center from a fixed point
text-anchor and must match the concrete alignment of the prepared catalog.
Variable-anchor and line auto justification still reject until independently
prepared alternatives are available. No reshaping is performed by Record.

### Ground-meter rounded polygon corners

`fill-rounded-corner-distance` accepts a literal or feature-independent camera
expression, in ground meters (bounded to 40,075,017). Zero preserves straight
paths. Each source vertex uses its own Web Mercator latitude and the current
logical world size; fallback source-tile coordinates, not the ownership tile or
camera latitude, determine scale. Buffered Y coordinates clamp to the supported
Mercator latitude interval. DPI is applied by the drawing backend, not twice in
meter conversion.

Corners use a quadratic through the original vertex with the two adjacent
edge trims capped at half the shorter edge. The same closed path feeds solid
fills, prepared image fills and explicit outlines, preserving hole winding.
This is not an exact circular fillet, polygon repair, or an upstream render
golden. Tile-cut contours are rounded as received; reconstruction of original
cross-tile polygon corners remains unfinished. Input is bounded to 65,536
vertices per rounded contour, with conservative generated-path CPU reservations
validated before any canvas writes. No resource upload or background work is
started by this property.

### Approximate line edge blur

`line-blur` accepts literal, feature/camera expressions and supported legacy
functions in logical pixels, bounded to [0,64]. It uses native soft stroke
coverage for solids, dash fragments and the two strokes of a center gap.
Dynamic color/opacity/width remain independent; explicit null, string and
boolean results are not numeric coercions. Map recording reserves sixteen
times the existing line geometry charge plus bounded descriptor overhead
before any canvas writes; gap envelopes include the expanded width.

This is a smoothstep width-mask approximation, not MapLibre shader/gamma
identity or Gaussian scene filtering. Butt endpoints do not blur tangentially;
separate overlapping dash/gap fragments still composite independently.
Transitions, global/feature-state expression parity and official/Browser
comparisons remain unfinished. No uploads or background work start in Record.

### Explicit source-progress color preparation

`MapStyleExpression.ParseLineGradient` enables `line-progress` only under a
dedicated pure source-progress/constants context. Ordinary Parse rejects active
progress syntax (literal arrays and match labels remain literal data). The
gradient compiler conservatively rejects camera/feature getters and identifiers;
normal Evaluate cannot invent a progress value. EvaluateLineProgress accepts
only a finite fraction in[0,1].

`MapLineGradient` prepares65 immutable uniform color samples outside recording.
The batch shares65,536 total expression-work units, retains the8,192 per-sample
limit and limits cumulative string-result characters to262,144. Cancellation is
checked around every bounded sample and before returning the snapshot. Ordinary
feature expression budgets are unchanged.

CreatePaint validates matching geometry/source-metric vertex counts, transfers
original source fractions to native paint and applies independent finite opacity.
It performs no frame writes, loading, uploads or asynchronous work. Future style
integration must charge/validate its bounded geometry and color copies before
Record writes. The65-sample color line approximates nonlinear/discontinuous
expressions; it is not exact step reconstruction or official shader parity.
This preparation API alone does not enable the MapLibre line-gradient importer.

### Bounded prepared-source line-gradient import and recording

`ParsePreparedGeoJsonLineMetrics` is an explicit schema-bound native layer
entry point for validated GeoJSON source preparation; generic MVT Parse still
rejects line-gradient. GeoJsonLineStylePreparation uses this entry after
validating the original inline type:geojson,lineMetrics:true source.

`MapStyleLayer.WithLineGradient` attaches immutable cached65-sample color
preparation, propagates it through dynamic paint resolution and evaluates
independent literal/feature/camera line-opacity. Original line-color alpha does
not multiply gradient colors. Literal/feature/camera gap and offset displace
geometry without renormalizing original source progress. Legacy opacity functions
use the same typed identity/stops converter as ordinary paint. Dash combinations
still reject explicitly; translated/blurred side strokes are supported. Expert layer import caps prepared gradient passes at16.

Whole-record preflight reserves an extra16KiB per path plus256 bytes per gradient vertex,
with existing path/copy/outline/softness charges, before preparing any gradient
paths. It then performs the same source-placement preparation used by recording:
line-only geometry,2..1025 vertices, matching original metrics, float-distinct
source fractions, finite native geometry and opacity. Every entry/copy is
validated before any background/clip/draw command is written. No MVT tile-local
progress is inferred, no color expression is sampled per feature/frame and no
resource loading or uploads occur in Record.

Support remains limited:65 uniform samples approximate nonlinear/step color
expressions, nearest-edge colors at joins/crossings differ from official mesh
interpolation, and source tiling/clipping/general geometry/official parity are
unfinished. World-source high-zoom precision can reject collapsed float geometry
rather than silently discard source fractions.

Explicit inline source tile clipping is available through
`GeoJsonLineTilePreparation.Parse` in the MVT preparation assembly. It preserves
original fractional gradient ranges across adjacent tile pieces; it does not
create new tile-local0..1 ranges. It is a host-driven CPU preparer, not automatic
Session/source registration or buffered seam reconstruction. See that assembly's
README for cumulative capacities, zoom/precision and inclusive-edge restrictions.

The pinned MapLibre reference explicitly requires line-gradient to be absent
when line-dasharray or line-pattern is present. Rejecting those combinations is
a specification boundary, not a request to implement a nonstandard combination.


For explicit finite source adoption, the preparation assembly now accepts a
`GeoJsonLineTilePolicy` in registration or atomic inline style preparation.
The same finite normalized single-zoom IDs and admitted buffer reach exact source
keys, clipped ResourceStage content, TileSet coverage and existing Session owner
clips. Null policy retains world-only behavior. Host-owned address/input charges,
full source reparsing per tile and finite/zoom/HTTP limitations are documented in
that assembly; this is not an automatic unbounded GeoJSON tile service.

### Genuine whole-layer fill/line opacity

`fill-layer-opacity` and `line-layer-opacity` accept supported feature-constant
literal/camera scalar expressions in [0,1]. They do **not** multiply opacity into
each feature. Every visible style pass groups its entire tile/feature sequence,
then composites that completed surface once. Ordinary feature paint opacity
still accumulates inside that group; background and subsequent passes stay
outside it. Feature-dependent group opacity rejects at import.

A non-unit result requires the optional `IOpacityLayerCanvas2D` capability.
`RenderGraphCanvas2D` implements it using existing isolated offscreen layers;
record its `RenderGraphDrawList2D` with the host's supported layered
`DrawingRenderer2D` pipeline. Maps retains no RenderGraph/ImageEffects dependency
and creates no native owner during Record. Plain `Canvas2D`, the pure renderer
and current plain/retained UI recording do not support these groups: Record
rejects before **any** canvas write instead of silently applying per-feature
alpha. Unit opacity remains the ordinary non-layered path.

`MaxOpacityLayers` defaults to16 (maximum64); the total logical viewport area
across admitted groups is capped by `MaxOpacityLayerLogicalPixels` (default and
maximum16,777,216). Each group reserves an extra4KiB of CPU command storage before
writes. These are logical recording limits, not DPI-adjusted GPU bytes; physical
offscreen sizes/device/preparation capacity remain the layered host pipeline's
responsibility. Scope restoration is guaranteed by finally blocks. Global state,
transitions, whole-layer blend modes, retained UI routing and official/Browser
parity remain unfinished.

### Literal whole-layer blend modes

`fill-layer-blend` / `line-layer-blend` accept the17 pinned literal names, including
normal, multiply, screen, overlay, difference, plus-lighter and HSL-based modes.
The pinned property has no expression schema: even a literal-wrapper expression
rejects. `MapStyleLayer.WithLayerBlend(name)` copies the policy independently of
feature colors and group opacity. A nonnormal mode always isolates the ENTIRE
pass, accumulates feature opacity, applies group opacity, then blends against a
stable captured parent image. It never blends each feature directly with the
parent or samples its active render attachment.

Use `IBlendLayerCanvas2D` (`RenderGraphCanvas2D`) and the supported public builtin
`DrawingRenderer2D` pipeline. The parent target must include `TextureUsage.Sampled`;
unsupported target usage rejects during typed analysis. The legacy callback
`RenderGraphRenderer2D` adapter explicitly rejects nonnormal blends before GPU
preparation. Pure/retained UI canvases still reject before any Map Record write.

The existing group count/logical-area limits also cover blends, with20KiB CPU
command/preparation reservation per blend group rather than4KiB for opacity-only.
The host pipeline captures a **full finite parent-target** backdrop in addition
to the isolated source: physical snapshot area can exceed the Map viewport and
must be included in host GPU/DPI budgeting. Map logical-area limits do NOT claim
that native allocation budget. Graph/plan ownership and GPU-completion disposal
remain the host pipeline's responsibility.

Blend algebra reuses existing premultiplied-linear COLRv1 operations and shader
ABI fields. This is explicit linear-color behavior, not a claim of MapLibre's
sRGB/gamma/HSL rendering parity. Independent primary-color/alpha oracles cover
all17 modes for fill and line at DPI1/1.5/2; broader color-space, transparent
backdrop, official golden and Browser comparisons remain unfinished.

### Native path-image foundation

The pure Drawing2D API now offers `PaintGraph2D.PolylineImagePattern(points,
pattern)`. Image texels map to cumulative logical path distance (X) and signed
lateral distance (Y) through `ImagePattern2D.PatternToLocal`. Repeat/phase,
source-atlas subregions, both filters and opacity use existing image semantics;
turns keep accumulated distance rather than restarting each segment. One
continuous stroke is painted, not separately blended textured segment quads.

The immutable factory normalizes adjacent duplicates and copies vertices/image
descriptors. It bounds input to2..1025 vertices, coordinate magnitude and total
length to2^20 logical pixels. Nearest-edge ties choose the earliest edge; cap
coordinates clamp longitudinal distance. Sharp bends/self-crossings and long-path
float phase accuracy are not exact stroke-mesh UV guarantees. Texture views are
ordinary borrowed resources: keep owners alive through retained use and GPU
completion; the paint never adopts/disposes them.

The factory alone is a native capability foundation, not a style importer.
The bounded prepared-image connector below supplies explicit style/recording
integration; general resource acquisition, crossfade, arbitrary tile seams and
official/Browser parity remain unfinished.

### Prepared color line-pattern connector

`ParseWithRasterIcons` (and the composite equivalent) now imports `line-pattern`
from a bounded prepared color-image catalog. `WithLinePattern` is the matching
immutable native style API; dynamic geometry clones retain the same borrowed
catalog rather than recopying it each frame. String literals and supported
feature/camera expressions select images at **integer camera zoom**. Missing
names omit the stroke; nonstring results reject before writes. Ordinary line-color
(including alpha and expression) is ignored, while line-opacity remains a
separate current-zoom typed policy, including supported legacy numeric functions.

The source image height stretches across current stroke width (or the full
`gap + 2 * width` outer envelope for center gaps); repeat distance
is source width/height times line-width evaluated at integer zoom. Literal/feature
width policies are supported; fractional-zoom camera widths therefore affect
stroke thickness independently of the repeat-size policy. This matches the
basic aspect/floorwidth structure inspected in GL JS v5.0.0 shaders, not a claim
of current official rendering or transition parity. Selected sprites must be
non-SDF with power-of-two texel width2..512. Texel scale must be at least1/512
logical pixel on both axes; native2^20 coordinate/path-length and logical viewport
bounds remain explicit and may reject huge coarse-world geometry.

LineStrings and polygon exterior/hole outline rings are supported; rings close
their geometry. Translate/blur use existing line/owner behavior. Dash and gradient
combinations reject. Literal/feature/camera offset and center-gap policies use
the existing signed lateral miter geometry and envelope limits. A single offset
centerline image is shared by both gap bands: the gap masks the center of the
image instead of stretching a separate copy onto each band. Both bands retain
one source phase; at bends, the nearest-centerline mapping remains an
approximation rather than an official join/texture reconstruction guarantee.
Band coordinates are preflighted at the same2^20 logical bound. Existing gap
recording charges double the pattern preparation reserve before any path writes.
Image acquisition, decoding, upload and catalog copying remain
outside Record; borrowed owners must stay live through every consuming submission.

Original MapLineMetrics, when present, must match open geometry. The initial
original-source distance is converted to logical pixels, reduced modulo repeat
period in double precision, then passed to native float paint; clipped pieces do
not restart at zero. Subsequent distance follows the prepared offset centerline geometry, so
quantization/offset-length drift remains a limitation. Ordinary MVT without explicit metrics
starts at path-local zero and does NOT guarantee inter-tile pattern continuity.

Whole-record preflight reserves16KiB/path plus256bytes/source vertex, existing
copy/softness/geometry charges, then dry-prepares the exact source placements
before any background/clip/draw writes. Invalid later features cannot leave an
earlier partial pattern. No per-frame resampling or new native owner is introduced.
The atomic inline `GeoJsonLineStylePreparation.CreateWithRasterIcons` bundle
binds a copied prepared image catalog with the validated source, finite tiles
and metric-enabled style. Separate gradient and pattern passes can coexist;
same-pass gradient/pattern remains forbidden. Catalog snapshot/per-pass CPU
charges share the cumulative preparation cap. Atlas ownership and consuming
submission leases remain external; include catalog policy identity in the host
content version. No fetching/upload/adoption occurs in preparation or Record.
Font catalogs and automatic all-resource construction remain unfinished.
Crossfade, resolved-image fallback expressions beyond current string operators,
complex bend/cap/seam parity and official/Browser comparisons remain unfinished.

### Discrete image-name functions and independent pattern opacity

Background, fill and line patterns now normalize supported legacy image-name
functions as discrete policies. Identity uses a typed string assertion and an
explicit image-name default (empty name when absent); numeric/string/boolean
attributes are not implicitly coerced. Categorical and numeric interval stops,
including composite source/zoom groups, select names without string or color
interpolation. Legacy exponential/default functions with string outputs lower
to discrete intervals; composite zoom groups also step rather than interpolate.
All outputs/defaults must be strings of at most513 characters; stop count is
bounded at4096 and feature property names at1024 characters. Composite lowering
copies only function settings and each local stop group, never the entire
original stop table once per group. Missing or
wrong-typed numeric interval attributes select the declared default, otherwise
an empty name. A name absent from the prepared catalog omits that paint.

All three image selectors evaluate at integer camera zoom, including modern
camera expressions (fill/background previously used fractional zoom). Geometry,
world-aligned pattern transform and numeric opacity still evaluate at current
continuous zoom. Fill/background pattern opacity now accepts the same supported
legacy typed numeric policies as other paint. Background image and opacity
policies must remain feature independent. Source-property functions on background
reject rather than read a fabricated empty feature.

This does not implement transition/crossfade. Explicit prepared-pattern
availability operators are described below; icon-image uses the same bounded availability context described below. Prepared owners, submission leases, recording preflight budgets and
zero-acquisition Record contracts are unchanged. The pinned fill-outline-color
requires no fill-pattern; explicit outline/pattern combination remains rejected,
not a planned missing composition feature.


### Explicit prepared-pattern image availability

`MapStyleExpression.ParseImageSelector` explicitly enables `image` in a bounded
selector; ordinary Parse and pure line-gradient Parse continue rejecting it. The icon
importer explicitly enables the same context.
`WithAvailableImages` copies up to4096 enumerated names of1..513 characters into
an immutable private membership snapshot outside recording. Background/fill/line
pattern factories bind it to their own copied catalog, replacing any caller
context. Catalog mutation after preparation cannot affect availability.

`image` requires a string, returns null for an empty name, otherwise an immutable
`MapStyleResolvedImage` containing Name and Available. It never loads or owns an
image. `typeof` reports `resolvedImage`, and `to-string` returns the name.
`coalesce` skips unavailable resolved images lazily; if its final argument is
also unavailable it returns the first requested missing name, matching the pinned
reference behavior. Bare strings do NOT perform membership checks: use explicit
`image` branches for availability fallback. Known catalog entries are available
regardless of format; selecting a format unsupported by a pattern still rejects,
rather than silently treating that entry as missing.

Each evaluation permits at most64 image operations in addition to existing8192
execution-node and string limits. Availability-enabled patterns reserve an extra
8192 CPU bytes per feature-copy before evaluation; backgrounds reserve9216 total
before resolving. Plain string selectors keep their earlier reservation. This
bounds new resolved-image metadata, not arbitrary CLR allocations or external
GPU bytes. No name snapshot rebuilding, upload, network activity or adoption
occurs in Record. All source-placement preflight/stop/submission leases remain.

Six valid image/coalesce/typeof/to-string results were checked against installed
`@maplibre/maplibre-gl-style-spec`27.1.0. Known image-input/branch typing and
conditional name coercion are now validated as described below. This is still
not a full property typechecker: unknown feature values remain runtime checked,
and complete static property/default validation, transitions, crossfade and
full official/Browser parity remain.


### Prepared icon image availability

`icon-image` now imports explicit `image`/`coalesce` selectors and supported legacy
image-name identity/interval/categorical/composite policies. Vector Icons and
RasterIcons bind selection to their own copied prepared names. The vector path
still uses prepared CPU geometry; mixed color/explicit-SDF catalogs still select
their existing borrowed views and tint/halo behavior. No placeholder raster is
created for vector icons, and an unavailable icon neither draws nor reserves a
collision box. Paired point/line optional-member behavior is unchanged.

Icon selection preserves the existing CURRENT symbol camera context, unlike the
pattern integer-zoom rule; official layout bucket/zoom parity is not claimed.
Literal icon-image still requires a prepared name and rejects token syntax.
Availability expressions can intentionally fall back or select missing images.
All named icon snapshots are now bounded at513 name characters, matching raster
catalogs, and preparation never performs IO, shaping, image upload or adoption.

Recording reserves image-selector metadata BEFORE eligibility or sorting can
select a feature, even if its image is missing. Per enabled primary/companion
member and feature-copy the conservative charge is
`16384 + 8192 * (1 + sum(path.Points.Length + 1))`, covering bounded repeated
selection at eligibility/sort/placement and paired point/path anchors. Ordinary
string selectors keep their prior frame accounting. This supplements existing
layout/candidate/draw reservations, not host native image bytes or total CLR RSS.
The64-image-operation and8192-execution limits remain per evaluation. Bound name
sets are immutable and shared by configuration clones; all consuming image/atlas
leases and Session completed-stop contracts remain application-owned.


### Image-selector static types and conditional coercion

Explicit image selectors now propagate known string/number/boolean/null/color/
array/object/image types through supported operators and let/var bindings.
Known nonstring image arguments reject during preparation, including unreachable
branches. Ordered case/match/step/coalesce branches reject known incompatible
outputs; case conditions and step inputs check known boolean/numeric types.
Image interpolation rejects instead of attempting a numeric/color blend.

In a case/match/step output context established by an image branch, subsequent
string or unknown outputs receive an explicit image conversion. Thus an absent
conditional name is unavailable to an enclosing coalesce and correctly falls
back. Coalesce itself keeps its distinct pinned bare-string behavior and does
not wrap every string in image. A string-first/image-later branch combination
is rejected; image-first/string-later is supported where the reference allows it.

Normalization happens only outside Record and only for explicit image syntax.
Original JSON remains64KiB/depth32; type traversal is capped at1024 nodes, and
normalized JSON and compiled nodes are capped again after inserting conversions.
Literal data and match labels are not interpreted as expressions. Compiled
selectors retain immutable binding, existing64 image-operation/8192 execution
limits and the existing image-enabled recording reservations. Unknown/dynamic
values still undergo runtime checks before writes. This is a bounded image-type
island, not a complete expression/property typechecker or default fallback system.

### Finite source-feature text demand

`MapLibreStyle.CompileTextField(fieldJson, transform)` shares the exact token,
string-expression and invariant case-transform compiler used by text import.
`MapLibreTextDemand.Collect` evaluates that selector against explicitly
host-selected features and1..32 finite zoom samples outside Record. It returns
ordinal-sorted unique nonblank strings, no feature/selector/zoom references.
It does NOT select sources, apply style filters or discover every possible
continuous/data-dependent output. Reprepare demand/catalogs when data/style or
requested sample coverage changes; unseen strings remain absent from snapshots.

Whole-plan limits include8192 evaluations by default (configurable up to65536),
1048576 executed nodes by default (up to16777216),8192 nodes per evaluation,
4096 unique strings/1048576 unique UTF16 units and the existing16384-unit result
limit. Duplicate and intermediate string results are also cumulatively charged,
not just unique output keys. The byte policy reserves65536 logical scratch,
conservative string/container retention, and two bytes per charged expression
string character. Available string allowance is admitted before every evaluation;
whole-plan string work is additionally capped at16777216 characters. These are
logical conservative preparation charges, not total CLR RSS or source/font bytes.
Cancellation and capacity/type failures return no partial demand.

`demand.PrepareCatalog` passes only unique finite keys to an existing explicit
registered shaping backend outside recording, sharing its snapshot budget with
demand retention. It never retains the delegate/font engine or adopts resources.
Its result can feed existing distance-atlas generation, explicit upload and
prepared SDF run binding. The native tests assert the shaping callback is not
called during Record, including point/line, rotation/scale, halo/blur and retained
replay. Registered Parley Latin/Japanese shaping is separately verified after
finite demand collection and survives engine disposal. Automatic URL/font
selection, live demand/cache updates and comprehensive official shaping/layout
or Browser parity remain unfinished.

Parent affine ownership verification uses an actual uploaded translucent nine-patch, ResourceManager/Session and native Vulkan readback. Rotation/shear at DPI1/1.5/2 preserve slice interiors without alpha seams and produce identical immediate/retained buffers. Camera bearing, line fitting and official/Browser pixel parity remain unfinished; intrinsic slice rotation is documented above. Physical mask admission remains a Drawing2D preparation budget, not a Map Record logical-byte guarantee.

### Bounded string-array expressions

`split(input, separator)` and `join(array, separator)` are available in prepared
text fields and other supported expression sinks. Both require string separators;
split requires string input and join requires string elements (no implicit
null/number/object conversion). Splitting uses ordinal non-overlapping delimiters,
retains empty fields and, for the empty delimiter, separates UTF-16 units exactly
like the pinned JavaScript implementation, including lone surrogates. This is
intentionally different from the code-point indexing used by `slice`/`length`.
Split output is an immutable array; neither operator mutates feature data.

Split admits its output count before allocation (at most4096); both operators
charge element traversal to the existing8192 evaluation-work limit. Join checks
its total output length before creating one result string (at most16384 UTF-16
units). A shared262144-byte conservative text-array scratch allowance applies
across split/join operations and feature-property snapshots in each evaluation, including repeated let/var
expansion. Split charges64+32*elements+2*copied UTF-16 units, join64+2*output units.
This is an operator-specific logical admission limit, not total CLR/native RSS
or complete frame allocation accounting. Preparation also charges split output
characters to cumulative text-demand string work, and join checks the remaining
allowance before allocation; the ordinary expression-result wrapper charges the
joined result once. Existing parse/depth/node/string, whole-demand, frame and
resource-owner/stop limits remain separate and unchanged.

Known image-selector typing recognizes split arrays and join strings. General
operator/property static inference and default fallback remain incomplete;
ordinary malformed typed values can still reject at evaluation rather than at
import. No shaping, IO or upload is added to Record. Finite text-demand planning,
prepared catalog lookup and native SDF text rendering share the same expression.

### Bounded feature-object access

`["properties"]` returns an evaluation-local immutable snapshot of the feature's
scalar attributes. Explicit `get`/`has` sources can consume it, including prepared
text fields, supported filters and explicitly enabled image selectors. It does
not add feature ID/geometry metadata unless those names are actual attributes.
The object is cached only within one Evaluate; later features/evaluations never
reuse it. Duplicate host attribute names preserve the existing direct-get rule
(first occurrence wins); keys use ordinal lookup, including `__proto__` as an
ordinary key. Caller-mutable containers/resources are not exposed.

This profile accepts null, string, boolean and finite CLR numeric scalars,
preserving float/integer representations. Nested host arrays/objects/foreign
values reject; it is not a general nested GeoJSON property adapter. At most4096
enumerated attributes,1024 UTF-16 units per name and16384 per string value are
allowed. Before allocating its dictionary, it validates all attributes and
reserves256+48*attributeCount+2*(all name/string UTF-16 units) logical bytes from
the SAME262144-byte collection scratch allowance as split/join. Attribute scans
charge the existing8192 execution limit once per snapshot; finite text-demand
preparation additionally charges all name/string characters to cumulative work.
These conservative operator bounds are not full frame/CLR/native accounting.

Feature dependency tracking explicitly includes properties, so it cannot enter
feature-independent camera/background or pure line-gradient paths accidentally.
Image-specific typing recognizes its object result and rejects direct image
conversion; a string property may still feed an image selector. Full general
static typing/default fallback and nested-feature support remain unfinished.
No source acquisition, shaping, upload or GPU ownership is added to Record.

### Deterministic decimal number-format profile

`["number-format", number, options]` supports decimal formatting for explicit
`en`/`en-US`, `de`/`de-DE`, `fr`/`fr-FR`, `ja`/`ja-JP`, `es`/`es-ES`, `it`/`it-IT`, `pt`/`pt-BR`, and `hi`/`hi-IN`/`en-IN` locale profiles. The default
is deterministically en-US rather than the host's ambient locale. Grouping,
decimal separators and optional min/max fraction digits are applied without
loading culture data or resources during Record. French grouping uses U+202F.
Options are compiled expressions, including feature/camera options; dependency,
line-progress and image analysis traverses their object values rather than
mistaking the option object for constant literal data.

Fraction digit options accept finite numbers in0..100, floored as Intl specifies; default min0/max3, with omitted
max raised to min when needed. Decimal rounding uses the finite double's
invariant shortest representation and bounded BigInteger decimal scaling with
half-away-from-zero ties (for example1.005 with max2 gives1.01), not binary fixed
format rounding. Negative zero is preserved; finite scientific extremes remain
bounded. This is a scoped decimal profile, not complete Intl/CLDR compatibility:
other units, other currencies and other locales/numbering systems remain explicitly unsupported; the four-currency profile below is supported. Shortest-number representation differences
outside the compared corpus remain a compatibility risk.

The pinned style-spec27.1.0 parser omits falsy literal option values: notably a
literal `"max-fraction-digits":0` uses the default, whereas the expression
`"max-fraction-digits":["literal",0]` explicitly selects zero digits. This profile
preserves that observed behavior, including in image-specific type analysis.
It must not be mistaken for an intentional general numeric-zero convention.

Each evaluation allows at most64 formatting calls, reserving4096 logical scratch
bytes per call from the shared262144 collection allowance BEFORE formatting.
Locale names are limited64 characters before normalization; existing AST/work/
string limits remain. Finite text-demand evaluation now clamps collection scratch
to its already reserved65536-byte preparation allowance, so it may reject work
that ordinary Evaluate admits. Output-string work is charged by the existing
result wrapper. These are conservative logical bounds, not total CLR/frame/RSS
accounting. No resource ownership, shaping, IO or upload is added to Record.
General property/default/type-error-stage parity remains incomplete.

Extended decimal profiles use Indian3-then2 digit grouping; Spanish and Italian
suppress grouping for four-digit integers but group five or more. Portuguese
uses three-digit grouping. Fraction options0..100 are floored after range checking,
including expression-derived options; pinned falsy literal-zero omission remains.
Existing operation, collection scratch, preparation and result-length guards apply.

### Explicit currency formatting profile

number-format accepts a literal or expression currency option for USD/EUR/GBP/JPY,
CAD/AUD/CNY/CHF/INR/KRW/KWD/BHD
(case-insensitive three-letter codes), using the existing prepared locale profiles.
Symbols, prefix/suffix placement, U+00A0 currency spacing and currency-specific
names follow the pinned locale matrix; Japanese JPY uses full-width yen while
Indian JPY uses JP¥. This is an explicit immutable profile, not runtime currency
or CLDR discovery. Unsupported codes reject rather than silently displaying a
wrong symbol. Other units and currencies remain unfinished; the supported short-unit subset is documented below.
Currency defaults are two fractional digits except JPY/KRW zero and KWD/BHD three. Supplying minimum
raises the default maximum as needed; supplying maximum lowers the default
minimum when necessary. Explicit min>max still rejects. Existing decimal rounding,
negative-zero sign placement, pinned falsy option omission,64-call/shared scratch,
preparation and output guards remain unchanged. Option dependencies and image
typing include currency expressions. No IO/upload/shaping occurs inside Record.

### Explicit short-unit formatting profile

number-format supports unit expressions selecting meter, kilometer,
meter-per-second, kilometer-per-hour, celsius, percent, day, hour, minute or second in existing locale
profiles. Immutable short-unit suffix tables preserve exact localized symbols,
spaces and Unicode punctuation. Percent is a UNIT:12.5 formats as12.5%, not1250%.
There is no automatic conversion between measurement systems. Unit names are
case-sensitive and limited32 characters; unsupported names reject. Currency and
unit options are mutually exclusive before recording. Falsy literal option
omission, numeric grouping/rounding/fraction defaults, operation/shared scratch,
preparation budgets and resource/stop contracts remain unchanged. Typed image
and feature/progress dependency analysis include unit expressions. No runtime
CLDR discovery, IO, upload or shaping occurs in Record. Other units/locales,
plural-sensitive long names and full Intl/CLDR parity remain unfinished.

Short duration profiles (day/hour/minute/second) select grammatical forms from
the rounded VISIBLE numeric text, not the raw input: English1 day versus1.0 days,
Italian1 giorno versus1.0 giorni, Brazilian Portuguese0/1/1.5 dia versus2 dias,
and Indian English1 hr/min/sec versus2 hrs/mins/secs. French/Japanese and other
short forms preserve their exact locale symbols/spaces. Negative operands use
absolute plural operands; a value rounded to1 uses the singular when its visible
precision permits. This is a bounded short-profile rule set, not general CLDR
plural/long-unit support. Existing numeric/preparation/resource limits remain.

## Sceneの背景解析

`MapDrawingScene2D`経路は既定でCPU解析を非同期に行います。`Update()`はMapの所有側で呼び、未完了のworkerを待たずに戻ります。旧来の`MapSession.Record()`は同期記録APIのままです。MVTの取得・decodeは従来から非同期であり、Scene経路ではその後の形状命令、ラベル候補、衝突配置の準備もresource CPU executorへ渡します。

workerはtile・style・cameraの不変snapshotを処理します。1つのScene adapterで実行中のjobは最大1件とし、実行中のcamera変更をjobの列として保持せず、完了後に最新の要求を取り込みます。準備中は保持済み内容をcameraのtransformに追従させ、結果が揃った段階で公開します。Sceneの変更、Textの`Prepare`／`TryGetDrawing`／`GetDrawingAsync`、GPU操作は所有側で行います。Sceneのread leaseを解放してから`Update()`してください。

準備完了は所有側の次の`Update()`で採用するため、フレームごとに`Update()`を継続してください。workerから`MapSession.Changed`を発火することはありません。一時的なexecutorのキュー満杯は次回更新で再試行します。`IResourceExecutor.StreamAsync`がCPU workを呼び出し元以外で実行する必要があります。

`PendingMapPreparations`、`MapPreparationBuilds`、`MapPreparationMilliseconds`、`MapPreparationError`で進行と失敗を確認できます。Buildsは古い要求分も含む完了解析数、Millisecondsは最後に完了したworkerの処理時間で、queue待ちは含みません。`MapPreparationRetainedBytes`と`MapPreparationReservedBytes`は保持解析と実行中の予約量です。命令cache、保持解析、作業予約をSceneのCPU予算内に収めます。

`IsMapPresentationReady`は現在のcamera・style・tile要求をSceneへ公開済みかを表します。CPU解析が終わっても、zoom先の文字assetを待つ間は保持済みの表示に追従するため、`PendingMapPreparations == 0`だけでは表示完了を判断できません。文字まで揃った表示を待つ場合は`IsMapPresentationReady`に加えて`PendingTextLabels == 0`を確認し、Text側の非同期処理と所有側の`Update()`を進めてください。

終了時はScene adapterを先に破棄し、借用元`MapSession.DisposeAsync()`の完了を待ちます。取消要求だけではtileのpinを解放せず、CPU executorが実際に処理を終えた後に解放します。

## 仮想スクロールによる準備

`MapSessionOptions.VirtualizeDrawingContent = true`で、可視範囲、周辺の先行準備、最近使った内容の保持を`Lumyte.Virtualization`へ接続します。空間sessionと`SelectVisibleTiles`を使う有限sessionが対象です。既存呼び出しの取得範囲を保つため、既定値はfalseです。

Mapの既存resource管理がデータの取得とleaseを所有し、汎用cacheがtile×styleの命令とCPU解析を所有します。有限sessionでは`PrefetchRadius`内から`MaxPrefetchTiles`まで追加取得します。画面外の準備済み内容は描画せず、スクロール位置と内容の識別を分けて再利用します。

Scene 側でタイル全体の命令列を所有する場合は `VirtualizeDrawingContent = true` と `MaxRetainedDrawingCpuBytes = 0` を組み合わせると、Map 側のレイヤー別命令キャッシュを作らずに周辺データを先読みできます。有限 session では可視タイルを先に要求します。`PinDrawingTile` で取得した版を作業中保持し、`PrepareDrawingTileWithCostAsync` でタイル内のラベル配置と 2D 命令を準備します。Scene にはローカル座標で記録され、戻り値の `CpuBytes` は共有アトラスを除いた保持サイズの見積もりです。

レイヤー別に保持する場合は命令cache予算の3/4を仮想内容、1/4を既存label cache等へ割り当てます。共有する形状と解析は一度だけ計上し、必要な一時構築量を先に予約します。0または8KiB未満の予算では既存経路を使います。文字の衝突判定は引き続き可視候補全体で行います。

`VirtualContentBuilds`、`VirtualContentHits`、`VirtualContentEvictions`と可視の`VirtualPendingContents`、`VirtualFailedContents`、`VirtualBudgetLimitedContents`で状態を確認できます。失敗や予算不足は通常記録へ戻し、準備不能な保留マーカーを残しません。
