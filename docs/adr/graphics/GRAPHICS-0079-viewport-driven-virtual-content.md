# ADR-GRAPHICS-0079: 可視範囲から仮想コンテンツの準備と保持を制御する

- 状態: 採用
- 日付: 2026-12-07
- 基準コミット: `ed7873b8dee95f92af45c5b5816eea6010c02d9f`

## 背景

大きな地図や図面では、利用者が表示範囲の検索、内容の準備、画面外の保持を組み合わせる必要がある。[DrawList2D](https://github.com/ikihiki/Lumyte/blob/ed7873b8dee95f92af45c5b5816eea6010c02d9f/src/Graphics/Lumyte.Graphics.Drawing2D/Model/DrawList2D.cs)は不変の描画命令を表すが、どの内容を先に取得して残すかは表さない。スクロールで繰り返される需要の変化を、描画方式に依存せず管理する境界が必要である。

## 決定

スクロールを、カメラに対する要素の需要を更新する操作として扱う。可視要素の実体化、周辺の先行準備、画面外のキャッシュ保持を汎用の仮想コンテンツ管理へ集め、UIと2D描画はそれぞれの実体化方法を接続する。準備済みタイルは、この管理下に置く空間要素の一種とする。

### 利用者の変更前・変更後

変更前は、利用者が可視要素の検索、取得待ち、保持辞書、不要な内容の解放を管理してから、描画命令を記録する。変更後は配置情報を提供するlayoutと、不変の内容を準備するsourceを登録し、カメラの範囲を更新する。

次は提案APIの利用例である。layoutとsourceの実装、入力からカメラ範囲を求める処理、描画先の初期化は省略する。`DrawVisible`は利用側の関数であり、Readyの内容を描き、ほかの状態には明示した代替表示を行う。

```csharp
using Lumyte.Graphics.Drawing2D;
using Lumyte.Virtualization;

using var viewport = new VirtualViewport<string, DrawList2D>(
    layout, source, new VirtualCacheOptions
    {
        MaxCpuBytes = 128 * 1024 * 1024,
        MaxEntries = 2048,
        MaxConcurrentBuilds = 2,
    });

viewport.Update(new VirtualView(cameraBounds, preloadBounds, retentionBounds));
await viewport.AdvanceAsync(TimeSpan.FromMilliseconds(2), cancellationToken);
using var visible = viewport.AcquireVisible();
DrawVisible(visible.Items);
```

可視範囲の更新は位置の変更だけで内容を再生成しない。準備の完了通知はownerへ送り、次の更新境界で可視snapshotへ反映する。周辺の準備済み要素は描画対象へ追加せず、キャッシュに残す。

### 需要とキャッシュの範囲

content座標で三つの領域を指定する。領域は有限の半開矩形で、可視範囲、先行準備範囲、保持範囲の順に包含する。不正な範囲は`Update`が`ArgumentException`で拒否し、直前の需要を保つ。

| 領域 | 要素への操作 | 保持の強さ |
| --- | --- | --- |
| 可視範囲 | 内容を要求し、状態付きの表示項目を公開する | 最新の可視需要と使用中snapshotが参照する |
| 先行準備範囲 | 空き予算で内容を取得・準備する | 可視要素より先に取り消し・退避できる |
| 保持範囲 | 以前準備した内容を残す | 未取得要素を新規に取得せず、予算不足なら退避する |

保持範囲は保持の許可であり、常駐の保証ではない。予算超過時は保持範囲外、保持のみ、先行準備の順で参照のない資産を退避する。すべての可視内容が予算に収まらない場合は、未収容要素を`BudgetLimited`として公開する。

例えば右方向への移動では、右側だけ先行準備範囲を広げられる。`Update`へ新しい三領域を渡すだけで優先順位を更新し、同じ内容の進行中作業は引き継ぐ。速度からの領域予測はhostが行い、viewportは渡された範囲に従う。

### 配置と内容の識別

layoutは安定した要素キー、内容revision、bounds、描画順を提供する。キャッシュはキーと内容revisionで識別し、boundsとスクロール位置を識別へ含めない。sourceを差し替える場合はviewportを作り直し、異なるsourceのrevisionを混同しない。

layoutは1次元の等間隔計算、可変長の累積長索引、2次元の空間索引から実装できる。viewportは全件走査や全件取得を要求しない。カメラが回転する場合は包絡矩形で候補を検索し、adapterが正確なclipと必要な追加判定を行う。

次は同じ要素の再利用を示す。layoutがキー`road-1`とrevision`7`を維持している場合、二回目の更新でも準備済み内容を使う。

```csharp
viewport.Update(viewBeforeScroll);
viewport.Update(viewAfterScroll);
```

内容やstyleの変更はlayout側でrevisionを更新する。新しい位置への配置だけならrevisionを維持し、2D側のtransformを更新する。品質別の曲線解析やGPU資産は描画adapterとrendererで管理する。

### 公開状態と準備の順序

可視snapshotは要素ごとに`Pending`、`Ready`、`Failed`、`BudgetLimited`を返す。失敗や予算拒否を`Pending`として無期限に隠さない。hostは読み込み表示、通常描画、品質を落とした表示、エラー表示のいずれを使うか決める。

同じキーとrevisionの準備は一つにまとめる。可視要求を最優先にし、同順位では待機時間を考慮する。先行準備は同時実行枠と予約bytesの一部だけを使い、可視要求が来たら譲る。

`Failed`は明示的な`Retry`またはrevision変更まで再実行しない。`BudgetLimited`は需要や予算の変化に応じて再評価する。sourceから遅れて返った旧revisionの結果は公開せず解放する。

次は失敗した要素の再試行である。画面の移動だけでは失敗した通信を毎フレーム再実行しない。

```csharp
viewport.Retry("road-1");
await viewport.AdvanceAsync(TimeSpan.FromMilliseconds(2), cancellationToken);
```

時間予算は協調的な上限とする。sourceは短い区間でキャンセルとyield要求を確認する必要があり、単一の重い処理が指定時間内に終わる保証はしない。非同期I/Oの完了待ちでownerの更新を止めず、完了した結果を予算内で採用する。

### 所有権とスレッド

`Update`、`AdvanceAsync`、snapshot取得、再試行、解放はownerスレッドで直列に呼ぶ。sourceの準備は最大同時実行数まで並行し、不変の入力だけを扱う。UI要素の生成、mount、入力接続、GPU操作はadapterがそれぞれのownerで実行する。

sourceは事前のCPU費用見積もりと、完了結果の実費を返す。予約できない作業は開始せず、`BudgetLimited`にする。sourceが作業中に予約を超えるなら追加予約を要求し、予約を超えた結果を返す契約違反は結果を解放して`Failed`にする。

cacheが内容の所有権を持ち、snapshotはleaseを取得する。snapshotの解放でcache内容は直ちに消えず、退避できる状態へ戻る。viewportの解放は作業をキャンセルし、遅延完了結果も回収する。使用中snapshotと提出済みGPU資産は、それぞれの利用完了まで生存させる。

使用中の内容lease、作業の予約、採用待ちの結果もCPU予算へ含める。退避できる内容がなければ新しい収容を止める。管理メタデータは待機要求を含む項目数上限で別に制限し、巨大な可視集合は分割検索の未完了領域として明示する。

`AdvanceAsync`のキャンセルはその回の進行を止め、共有する準備結果を破棄しない。需要がなくなった作業の取消とviewportの解放は別に行う。キャンセル後も返る結果の回収責任はviewportに残る。

描画adapterは内容からGPU資産を作る要求をrendererへ渡し、その予算と完了を別に追跡する。CPU内容のReadyとGPU描画のReadyを区別する。共有資産は所有元で一度だけ計上し、leaseの数だけbytesを加算しない。

共有ownerの計上には、空の`IVirtualContentAccounting<TValue>`をviewportへ渡せる。例えば同じ形状を持つ二つのstyleの内容を登録しても、共通の形状bytesは一度だけ増える。登録はviewportが直列に行い、adapterは追加時の増分を結果の宣言bytes以下に保つ。

### 公開API差分

次は新規の`Lumyte.Virtualization`に追加する境界の抜粋である。既存描画APIの削除や契約変更は行わず、UIと描画のadapterがこの層を参照する。

```diff
+namespace Lumyte.Virtualization;
+
+// double精度のcontent座標。幅と高さは非負、全値は有限。
+public readonly record struct VirtualBounds(double X, double Y,
+    double Width, double Height);
+public sealed record VirtualView(VirtualBounds Visible,
+    VirtualBounds Preload, VirtualBounds Retention);
+public sealed record VirtualItem<TKey>(TKey Key, long Revision,
+    VirtualBounds Bounds, long Order) where TKey : notnull;
+
+public interface IVirtualLayout<TKey> where TKey : notnull
+{
+    // owner上で呼ぶ。同じ世代内のキーは一意。
+    // 検索は継続位置付きの分割結果。全件完了までCompleteとしない。
+    VirtualQueryPage<TKey> Query(VirtualBounds bounds,
+        int maximumItems, object? continuation);
+    long Generation { get; }
+}
+public interface IVirtualContentSource<TKey, TValue> where TKey : notnull
+{
+    // CPU内容を生成する。UIやGPUの操作は呼び出し側adapterの責務。
+    ValueTask<VirtualContent<TValue>> PrepareAsync(
+        VirtualItem<TKey> item, VirtualBuildContext context,
+        CancellationToken cancellationToken);
+    long EstimateCpuBytes(VirtualItem<TKey> item);
+}
+public sealed record VirtualCacheOptions
+{
+    // bytesは正、件数と並行数は1以上。不正値は構築時に拒否する。
+    public long MaxCpuBytes { get; init; } = 128 * 1024 * 1024;
+    public int MaxEntries { get; init; } = 2048;
+    public int MaxConcurrentBuilds { get; init; } = 2;
+}
+public interface IVirtualContentAccounting<TValue>
+{
+    long CpuBytes { get; }
+    // 失敗時には状態を変えない。共通ownerを一度だけ数える。
+    void Add(TValue value);
+    void Remove(TValue value);
+}
+public sealed class VirtualViewport<TKey, TValue> : IDisposable, IAsyncDisposable
+    where TKey : notnull
+{
+    // layoutとsourceは借用する。viewportが内容と作業を所有する。
+    public VirtualViewport(IVirtualLayout<TKey> layout,
+        IVirtualContentSource<TKey, TValue> source, VirtualCacheOptions options,
+        IVirtualContentAccounting<TValue>? accounting = null);
+    public void Update(VirtualView view);
+    // 有限かつ非負の予算。0は新しいCPU処理を開始しない。
+    public ValueTask AdvanceAsync(TimeSpan budget,
+        CancellationToken cancellationToken = default);
+    // snapshotが内容をpinする。呼び出し側がDisposeする。
+    public VirtualVisibleSnapshot<TKey, TValue> AcquireVisible();
+    // 次のowner更新まで有効。長期保持にはsnapshotを使う。
+    public bool TryGetReady(TKey key, out TValue? value);
+    public VirtualItemState? GetState(TKey key);
+    public int Count(VirtualItemState state, bool visibleOnly = false);
+    public void Retry(TKey key);
+    // 旧source世代などの内容を無効化し、使用中leaseは維持する。
+    public void Remove(TKey key);
+    // owner上で通知し、再入による更新は次の境界へ送る。
+    public event Action? Changed;
+    public void Dispose();
+    // producerの実際の終了と遅延結果の回収まで待つ。
+    public ValueTask DisposeAsync();
+}
```

`VirtualQueryPage`は項目列、次の継続位置、検索完了を持つ。layout世代が変わったら継続位置を捨て、候補を再検索する。検索中も直前の有効な配置を保持し、未検索領域をsnapshotの`UnresolvedBounds`として公開する。

可視範囲を先に検索し、次に先行準備範囲を検索する。結果はキーで重複を除き、snapshotでは現在の可視範囲で絞って描画順に並べる。順序が等しい項目はlayoutが与える安定した列挙順を保ち、準備完了順で描画順を変えない。

`VirtualBuildContext`は追加予約と協調yieldを提供する。`VirtualContent`は値、実費、所有leaseを持ち、sourceからviewportへ一度だけ移譲する。`VirtualVisibleSnapshot`は`Items`、`UnresolvedBounds`、`IsComplete`を持ち、各項目には配置、状態、Readyの場合だけ値、失敗理由を持たせる。

Map adapterは次の明示指定で有効にする。既定値はfalseとし、既存の取得範囲を維持する。

```csharp
var options = new MapSessionOptions { VirtualizeDrawingContent = true };
```

対象は空間sessionと可視範囲を選択する有限sessionである。後者も周辺の取得を許可し、取得そのもののleaseと予算はMapのresource管理に残す。対応する追加宣言の抜粋は次のとおりである。

```diff
+namespace Lumyte.Maps;
+public sealed record MapSessionOptions
+{
+    // 既定値false。固定集合の全件表示は従来経路を使う。
+    public bool VirtualizeDrawingContent { get; init; }
+}
```

## 検討した代替案

描画rendererへスクロールと取得処理を組み込む案は、準備資産を直接使える。一方で、項目配置、通信、UIのmountまで描画層が所有し、描画を伴わない一覧の先読みと共有しにくいため採らない。

固定サイズのタイルだけを公開単位にする案は、地図の検索を単純にできる。可変長の行、大きい図形、重なりのあるノードを扱う際に人工的な分割が必要になるため、任意boundsの要素を基本単位にする。

画面外に出た内容を即座に解放する案は、使用メモリを抑えられる。往復スクロールで同じ内容を繰り返し準備するため、bytesと件数で制限した保持cacheを採る。

## 結果と影響

地図、図面、一覧は可視需要と保持方針を共有できる。hostは配置索引、内容revision、失敗時の表示を提供し、adapterはUI接続や描画の寿命を管理する。追加した汎用層はGPUとUIへ依存せず、2Dの形状入力と画面分割は既存の描画層が担う。

先行準備は表示時の待ちを減らすための方策であり、急な遠距離移動や取得の遅延まで60fpsの完全表示を保証しない。静止時も要求された可視内容を描き、画面外のcacheだけを描画から除く。キャッシュ量が可視集合より小さい場合も、理由付きの未完了を公開する。

検証では、往復移動の再利用、連続移動での準備完了、revision変更後の旧結果破棄、失敗と予算拒否からの回復、snapshot使用中の退避を確認する。高速移動、巨大な可視集合、可変長項目の再計測でも、検索の取りこぼしを完了扱いにしないことを受け入れ条件にする。
