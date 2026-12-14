# Lumyte.Maps

CPU上で扱うXYZ識別子、倍精度のWebメルカトル座標、不変のMVT形状モデルを提供します。zoom 0での世界幅は512論理pixelです。Xは世界を繰り返し、Yは繰り返しません。各レイヤーは固有のextent、入力順、型付き属性、タイル外の余白を含む座標、ポリゴン輪郭の向きを保持します。

ローカルMVTのsourceとpipelineの使い方は[入力パッケージのREADME](../Lumyte.Maps.Mvt/README.md)を参照してください。OSM XMLや`.osm.pbf`の解釈、任意のオンライン配信元の選択、外部スタイルとの互換性は提供しません。対応するアプリケーションスキーマを明示して使用します。

## タイル単位の準備と表示

UI でタイルを表示するときは [MapView](../Lumyte.Maps.UI/README.md) に `Rendering = MapRenderingMode.Tiled` を指定し、アプリケーションから毎フレーム `map.Advance()` を呼びます。以降は独自に画面合成する場合の手順です。

`MapSession.CreateTileViewport(text, rasterizer)` で地図に表示用の `MapTileViewport` を接続します。取得と描画は同じカメラ、表示サイズ、登録範囲、先読み候補を使います。アプリケーションは専用の `TextDrawingContext2D` と `IDrawingTileRasterizer2D` を渡します。RenderGraph を使う場合は Builder で描画部品を選んだ `DrawingTileRasterizer2D` を渡せます。

タイル内の文字は `text.BeginPreparationBatch()` で要求をまとめ、`batch.CompleteAsync()` でそのタイルの準備を待ちます。キャンセルの範囲もこのバッチに限られます。同じ描画パスで連続する準備済みの文字列は `DrawContentInstances` で一括記録し、途中にベクター描画や未準備の文字があれば区切ります。次の準備でテキストキャッシュから退避されても、記録済みの描画資源はタイルのシーンが保持します。メモリ予算には各配置を個別に計上します。

複数フレームを並行して扱う場合は、所有スレッドで `map.Advance()` の後に `MapTileFrameLease lease = viewport.AcquireFrame(offset, scale, format)` を呼びます。`lease.Frame.Images` は次の取得後も有効です。画面の送信時に `viewport.OnFrameSubmitted()` を呼び、GPU の読み取りと旧バインディングの置き換えが完了してから `lease.Complete()` で返します。送信前に中止したフレームは `lease.Dispose()` で返します。送信結果が不明なときは GPU 完了またはデバイス退役の確認まで保持してください。借用中は手動の `Advance`、`ReleaseRetired`、表示領域の破棄はできません。画面送信のないホストでは `MapTileViewportOptions.Unpaced = true` で送信通知なしに準備を進められます。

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

内部の所有境界には`ClipOwnershipRect`を使います。targetのDPIと累積した軸平行変換を適用した後、device pixel centerが半開領域に含まれるかで所有を分割し、所有pixelでは形状のアンチエイリアス用サンプルを維持します。カメラ座標やパス頂点を丸めず、隣接する半透明の余白付きタイルで独立した部分clip coverageが乗算されることを防ぎます。平行移動、軸方向の拡縮、反転に対応します。保持型描画やReplayで加わるものを含め、回転・せん断は準備時に明示的に拒否します。外側のUI境界は通常のアンチエイリアス付きclipを維持します。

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
