# Lumyte.Virtualization

content座標の可視範囲から、不変の内容を取得・準備し、周辺の内容を有限のcacheへ保持する。UI、Map、GPUに依存しない。

`IVirtualLayout<TKey>`は安定キー、内容revision、bounds、描画順を分割検索する。固定長の行なら区間計算、図面や地図なら空間索引を実装できる。`IVirtualContentSource<TKey, TValue>`はピークCPU費用を予約し、不変の結果と所有leaseを返す。

```csharp
using var viewport = new VirtualViewport<string, MyContent>(layout, source, new()
{
    MaxCpuBytes = 128 * 1024 * 1024,
    MaxEntries = 2048,
    MaxConcurrentBuilds = 2,
});
viewport.Update(new(visibleBounds, preloadBounds, retentionBounds));
await viewport.AdvanceAsync(TimeSpan.FromMilliseconds(2), cancellationToken);
using var snapshot = viewport.AcquireVisible();
foreach (var item in snapshot.Items)
{
    // Readyなら内容を配置し、それ以外は状態に対応する代替表示を行う。
}
```

visible、preload、retentionはこの順で包含する有限の半開矩形とする。保持領域はcacheの優先順位であり、領域内の常駐を保証しない。CPU予算は内容の所有bytesと進行中のピーク予約へ適用し、要求とcache管理のメタデータ件数は`MaxEntries`で別に制限する。

owner操作は直列に行う。`AdvanceAsync`はI/Oやworker終了を待たず、分割検索、完了結果の採用、作業の開始を時間予算内で進める。sourceの呼び出し自体はownerで行うので、重いCPU処理を開始するsourceはexecutorへ送り、直ちにyieldする必要がある。時間予算は協調的で、単一のcallbackによる超過を強制中断しない。

同じ形状や解析を複数の値が共有する場合は、constructorの第4引数へ`IVirtualContentAccounting<TValue>`を渡せる。ledgerは空の状態で移譲し、viewportだけが登録を変更する。`Add`と`Remove`は失敗時に状態を変えず、追加時のbytes増分は結果が宣言する`CpuBytes`以下とする。Map adapterはDrawing2Dの共有owner追跡をここへ接続する。

`Pending`、`Ready`、`Failed`、`BudgetLimited`を区別する。`Failed`は`Retry(key)`か内容revisionの変更で再試行する。未検索領域はsnapshotの`UnresolvedBounds`に残り、検索が完了したように見せない。スクロール位置だけでは同一内容の作業をやり直さない。

snapshotは内容のleaseを持つ。`TryGetReady`の値は次のowner操作まで有効で、長期間保持する場合はsnapshotを使う。viewportの`Dispose`は取消と遅延結果の回収を開始し、`DisposeAsync`はproducerの終了まで待つ。snapshotが参照する旧内容は、viewportの解放後もsnapshot解放まで生存する。

GPU資産のuploadと寿命、UIの実体化と入力接続はadapterが管理する。CPUのReadyはGPU描画可能を意味しない。

非同期の文字・画像準備を含む2D adapterは、`DrawingViewport2D.QueueContent`へ完成命令のtaskを渡し、
Sceneのborrow外で`PublishPreparedContent`を呼べます。未完了中は旧内容やplaceholderを残せます。
このCoreパッケージはDrawing2DやGPUへ依存しません。Text contextを共有する場合は、ownerで事前生成・Try取得と転送を直列に進め、
複数producerから同じcontextの非同期取得を並行呼び出ししないでください。
