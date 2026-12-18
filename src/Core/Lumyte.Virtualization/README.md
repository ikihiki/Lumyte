# Lumyte.Virtualization

content座標の可視範囲から、不変の内容を取得・準備し、周辺の内容を有限のcacheへ保持する。UI、Map、GPUに依存しない。

## 描画結果を使い回す仮想スクロール

[固定長の縦・横リストと等間隔グリッド](Layouts.md) は、画面付近の要素だけを列挙します。可変長の行や不規則な領域には `IVirtualLayout<TKey>` を実装できます。描画結果も保存する場合は `VirtualScroll<TKey, TCommands, TResult>` が命令用の `VirtualViewport` と画像用の `VirtualResultRing` を管理します。

```csharp
var rows = new VirtualListLayout<int>(100_000, 24, 320, i => i);
var ranges = VirtualScrollRanges.ForList(preload: 48, retention: 240);
await using var scroll = new VirtualScroll<int, DrawingScene2D, IGraphicsTexture>(
    source, new() { MaxEntries = 64, MaxCpuBytes = 32 << 20 },
    columns: 1, rows: 32, maxResultBytes: 4 << 20, render: RenderRowAsync);

// 各フレームで前回の画像の利用が終わった後に呼ぶ。
scroll.Update(ranges.CreateView(new(0, offset, 320, 240)), rows, rows.GetAddress);
scroll.Advance(TimeSpan.FromMilliseconds(2), cancellationToken);
foreach (var row in scroll.Visible)
{
    if (scroll.TryGetResult(row, out var texture))
    {
        Place(texture, row.Item.Bounds.Y - offset);
    }
}
```

- `source` は要素ごとの `IVirtualContentSource` です。行やタイル内を原点として命令を記録し、`VirtualContent` に保持量と解放する所有者を渡します。Map ではタイル到着ごとに `Update(view, requests)` へ現在の要求一覧を渡します。要素ごとにキー、リビジョン、配置、描画順、リングの絶対列・行を指定します。同じ表示位置でも内容や解像度が変わればキーかリビジョンを更新します。
- `MaxEntries` は先読みを含む要求数以上にします。可視範囲と先読み範囲を分け、保持範囲に残る命令を優先して再利用します。CPU の同時準備数は `MaxConcurrentBuilds` で制限します。描画コールバックは一度に 1 件で、GPU の完了を待って独立した画像とそのバイト数を返します。重い処理はワーカーに送ります。
- リングの列数と行数は少なくとも可視範囲全体を覆うサイズにします。先読みまで覆うとスロット競合も防げます。画像は必要になった時点で作ります。格納先は絶対座標を各軸の周期で折り返して決め、座標と内容の両方を照合します。容量が足りなければ可視範囲外の古い画像から解放します。出力用の一時画像、作業用テクスチャ、文字アトラスは保持画像の上限に含みません。
- 画像が残っていれば命令が退避済みでもすぐに使えます。画像が失われた場合は保持中の命令から再描画します。GPU が読んでいる命令は準備完了まで保持し、キャンセル後に完成した画像は破棄します。`StopAsync` は画像を残して準備を停止し、`DisposeAsync` が画像も解放します。
- `GetState`、`GetError`、`Retry` で失敗を扱えます。`CommandBuilds` は命令作成の開始数、`Renders` は先読みを含む画像生成の開始数、`VisibleRenders` はそのうち開始時点で表示対象だった件数です。`TryGetResult` は次の進行または破棄までの借用です。描画先が画像ビューを保持する場合、ビューが解放されるまで実テクスチャの破棄を遅らせます。

[リスト行の実行例と画素検査](../../../tests/Graphics/Lumyte.Graphics.Drawing.Conformance.Tests/Gpu/SceneRasterizationGpuTests.VirtualTile.cs) と [地図のタイル準備](../../Maps/Lumyte.Maps/MapTileViewport.Generation.cs) も参照してください。

## 命令やデータだけを保持する場合

`IVirtualLayout<TKey>`は安定キー、内容revision、bounds、描画順を分割検索する。固定長の行なら区間計算、図面や地図なら空間索引を実装できる。`IVirtualContentSource<TKey, TValue>`はピークCPU費用を予約し、不変の結果と所有leaseを返す。

```csharp
using var viewport = new VirtualViewport<string, MyContent>(layout, source, new()
{
    MaxCpuBytes = 128 * 1024 * 1024,
    MaxEntries = 2048,
    MaxConcurrentBuilds = 2,
});
viewport.Update(new(visibleBounds, preloadBounds, retentionBounds));
viewport.Advance(TimeSpan.FromMilliseconds(2), cancellationToken);
using var snapshot = viewport.AcquireVisible();
foreach (var item in snapshot.Items)
{
    // Readyなら内容を配置し、それ以外は状態に対応する代替表示を行う。
}
```

visible、preload、retentionはこの順で包含する有限の半開矩形とする。保持領域はcacheの優先順位であり、領域内の常駐を保証しない。CPU予算は内容の所有bytesと進行中のピーク予約へ適用し、要求とcache管理のメタデータ件数は`MaxEntries`で別に制限する。

所有側の操作は直列に行います。`Advance` は I/O やワーカーの終了を待たず、分割検索、完了結果の採用、作業の開始を時間予算内で進め、進捗の有無を同期的に返します。従来の `AdvanceAsync` も同期完了します。重い処理はワーカーへ送り、呼び出し側へ直ちに制御を返してください。単一のコールバックによる時間超過は強制中断しません。

初期予約は `EstimateCpuBytes` で決めます。必要量が判明した時点で、確保前に `context.EnsureReservation(totalBytes)` を呼びます。追加予約を確保できない場合は例外をそのまま呼び出し側へ伝えます。所有者が `BudgetLimited` として扱い、次回からは増額後の予約が通るときだけ再実行します。小さい結果に切り替えられる場合は `TryReserveAdditional(extraBytes)` を使えます。先読みは初期予約と追加予約の合計を、その作業分を除いた空き容量の半分までに制限します。

`GetState` は画像の退避順を変更しません。実際に画像を使う `TryGetResult` が成功した時点で、最近使われた画像として記録します。

同じ形状や解析を複数の値が共有する場合は、constructorの第4引数へ`IVirtualContentAccounting<TValue>`を渡せる。ledgerは空の状態で移譲し、viewportだけが登録を変更する。`Add`と`Remove`は失敗時に状態を変えず、追加時のbytes増分は結果が宣言する`CpuBytes`以下とする。Map adapterはDrawing2Dの共有owner追跡をここへ接続する。

`Pending`、`Ready`、`Failed`、`BudgetLimited`を区別する。`Failed`は`Retry(key)`か内容revisionの変更で再試行する。未検索領域はsnapshotの`UnresolvedBounds`に残り、検索が完了したように見せない。スクロール位置だけでは同一内容の作業をやり直さない。

snapshotは内容のleaseを持つ。`TryGetReady`の値は次のowner操作まで有効で、長期間保持する場合はsnapshotを使う。viewportの`Dispose`は取消と遅延結果の回収を開始し、`DisposeAsync`はproducerの終了まで待つ。snapshotが参照する旧内容は、viewportの解放後もsnapshot解放まで生存する。

GPU資産のuploadと寿命、UIの実体化と入力接続はadapterが管理する。CPUのReadyはGPU描画可能を意味しない。

非同期の文字・画像準備を含む2D adapterは、`DrawingViewport2D.QueueContent`へ完成命令のtaskを渡し、
Sceneのborrow外で`PublishPreparedContent`を呼べます。未完了中は旧内容やplaceholderを残せます。
このCoreパッケージはDrawing2DやGPUへ依存しません。Text contextを共有する場合は、ownerで事前生成・Try取得と転送を直列に進め、
複数producerから同じcontextの非同期取得を並行呼び出ししないでください。
