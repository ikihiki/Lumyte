# ADR-GRAPHICS-0077: 描画の準備単位を保持してフレームをまたいで公開する

- 状態: 採用
- 日付: 2026-12-06
- 基準コミット: `ed7873b8dee95f92af45c5b5816eea6010c02d9f`

## 背景

動的な地図では、画面全体の準備を完了するまで描画を待つと、カメラ操作に必要な応答時間を確保できない。[DrawingCanvas2D](https://github.com/ikihiki/Lumyte/blob/ed7873b8dee95f92af45c5b5816eea6010c02d9f/src/Graphics/Lumyte.Graphics.Drawing2D/Model/DrawingCanvas2D.cs)に形状を記録する契約を維持しながら、準備を分割する単位と、古い準備結果を現在の表示へ合わせる手掛かりが必要になる。

## 決定

命令列へ任意の準備単位の識別子と座標変換を付けられるようにする。対応するレンダラーは、準備を協調的に中断して次のフレームで再開し、完成した単位を元の描画順に従って公開する。

### 利用者の変更前・変更後

従来は形状の記録だけを行い、レンダラー側で準備単位を識別できなかった。変更後も同じ形状を記録し、必要な呼び出し側だけが次のヒントを追加する。例では記録開始・終了と形状の作成を省略する。

```csharp
canvas.Save();
canvas.SetPreparationGroup(tileIdentity, tileToView);
canvas.FillPath(path, color);
canvas.Restore();
```

ヒントを無視するレンダラーの描画結果は変わらない。識別子は不変の等値性とハッシュを持ち、同じ論理単位を再記録する際にも一致させる。ヒントと命令列が保持するオブジェクトの寿命を呼び出し側が保証する。

### API と契約

名前空間は`Lumyte.Graphics.Drawing2D`とする。

```csharp
public void DrawingCanvas2D.SetPreparationGroup(
    object? identity, Matrix3x2? logicalToView = null);
public void DrawingCanvas2D.DeferPreparationGroup();
public object? DrawingState2D.PreparationGroup { get; init; }
public Matrix3x2 DrawingState2D.PreparationTransform { get; init; }
```

`SetPreparationGroup`は記録中に呼ぶ。省略時の行列は単位行列で、指定した行列に呼び出し時点のcanvas変換を合成して保存する。非有限の行列、識別子がある場合の逆行列を作れない行列は`ArgumentException`となる。`Save`と`Restore`はこの状態も保存・復元する。

```csharp
canvas.SetPreparationGroup(null); // 以降の命令のヒントを解除する。
```

準備する命令自体が未完成の場合、同じ単位を保留として記録できる。

```csharp
canvas.SetPreparationGroup(tileIdentity, tileToView);
canvas.DeferPreparationGroup();
```

対応するレンダラーは以前の準備結果を保持できる。通常のレンダラーでは空の記録となる。識別子を設定していない場合は`InvalidOperationException`となる。描画順、clip、塗り規則の意味はヒントによって変更しない。

Map側には`Lumyte.Maps.MapSessionOptions.DeferUnpreparedTileDrawing`を追加する。既定値は`false`で、従来の同期記録を維持する。`true`では非同期のタイル命令が未完成の間、利用可能な親タイルの命令か保留マーカーを記録する。対応する表示側と組み合わせて使う。

### 準備と表示の寿命

2D層が元命令、CPU解析、GPUバッファを一つの実行資産として所有する。表示リストから外れても資産はcacheへ保持し、CPUとGPUを同じ単位で退避する。準備中にGPU命令記録へ進む際は中断点への到達を待ち、共有資源への同時アクセスを避ける。

同じ論理単位の視点が変わっても、実行中の準備は引き継ぐ。完成した旧視点の結果を一時表示し、最新視点の準備へ進む。表示中の要求を優先し、画面外の準備は中断点で保持して、空き時間に進める。

呼び出し側の形状記録は変わらない。例えば内容Aを表示し、別の内容Bへ移動した後にAへ戻る操作では、cacheへ残るAの元命令とGPU資源を再利用する。同じ視点の結果が残る場合はCPU再準備と再転送を行わず、通常の形状描画は各frameで実行する。

異なる視点の準備結果は、同じ論理単位の複数の派生資産として保持できる。新しい視点の結果が完成しても、古い資産は直ちに破棄しない。異なる内容revision、倍率やclipの条件を無視して完成扱いにせず、再投影中の近似表示と完全一致する資産を区別する。

CPU保持量、GPU保持量、資産件数に上限を設け、非表示の資産から最近使っていない順に退避する。描画中の参照はGPU完了まで固定し、退避する資産のCPU定義とGPU資源をまとめて解放する。共通の入力ownerは重複計上せず、renderer世代で共有するpipelineと一時atlasは別の共有所有者が保持する。

準備中の資産も同じcacheの件数と保持量へ含める。退避が必要な場合は取消を通知し、実際のtask終了を待ってからCPUとGPUを解放する。描画先やdevice世代の変更でcacheを失効させる場合も、片方だけを残さない。

元命令の参照が変わっても、展開後の描画順、形状、paint、変換、clipが一致すれば、保存済み資産を使用できる。事前計算結果の参照は最適化情報として扱い、それだけで内容変更としない。hintだけを一致条件にせず、実際の内容が変わった資産は新しく準備する。

内部の所有境界は次の追加宣言で表す。上限は呼び出し側が正の値で検査し、操作はGPU完了とCPU中断点の境界で直列に行う。

```diff
+namespace Lumyte.Graphics.Drawing2D;
+internal sealed class DrawingPreparationAssetCache2D
+{
+    internal DrawingPreparationAssetCache2D(long cpuLimit, long gpuLimit, int entryLimit);
+    // trueでcacheへ所有を移す。falseなら呼び出し側がrendererを解放する。
+    internal Task<bool> AddAsync(Entry entry, IReadOnlySet<Entry> pinned);
+    // 入力を含むCPU保持量とGPU保持量を別に計数する。
+    internal long CpuBytes { get; }
+    internal long GpuBytes { get; }
+    // cache全体の終了は、準備taskを取消・回収してから両方を解放する。
+    internal Task ClearAsync();
+    internal sealed class Entry
+    {
+        internal FillMethodRenderer2D Renderer { get; }
+        internal DrawingPreparationGroup2D Request { get; }
+    }
+}
```

準備予算は協調的な目標値とする。分割できない処理、メモリ確保、実行環境の停止時間を含む厳密なフレーム時間を保証しない。古いcoverageを座標変換した表示は、最新倍率での線幅・アンチエイリアスや新しく露出した範囲を保証せず、最新の準備完了時に置き換える。

## 検討した代替案

画面全体を一度に準備する方法は実装と資源管理が単純だが、視点変更時の費用が一つのフレームへ集中する。視点変更ごとに全処理を破棄する方法は、連続操作で準備が完成しなくなる。描画済み画像だけを保持する方法は表示が速い一方、形状の再利用とは別に画像の寿命・解像度を管理する必要があるため、この準備機構には含めない。

## 結果と影響

呼び出し側は形状の入力を維持し、タイルやレイヤーという論理単位をヒントとして渡せる。対応するレンダラーには単位ごとの資源保持、保留状態、公開順、中断と解放の管理が増える。複数のラベルで共有する衝突判定はMap側で維持し、その結果をまとめて公開する。

検証では、中断・再開、未完成からの逐次表示、視点変更中の旧結果の保持、最新命令への収束、通常描画との画素比較を行う。画面外からの復帰で再準備・転送が発生しないことと、CPU・GPU・件数の予算が一つの資産を退避することも確認する。性能は操作中のフレーム時間と準備完了までの遅延を別々に測定する。
