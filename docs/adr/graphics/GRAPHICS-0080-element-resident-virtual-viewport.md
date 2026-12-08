# ADR-GRAPHICS-0080: 要素ごとの命令列とGPUデータを保持して表示範囲だけ描画する

- 状態: 提案
- 日付: 2026-12-08
- 基準コミット: `9be3a1171084744b13d28db631b68c0dd5eea2bb`

## 背景

大量の2D要素を移動・拡大して表示する利用者は、表示対象の選択と描画資産の寿命を対応付ける必要がある。画面外の描画をclipするだけでは命令列の走査と準備が残り、配置を含むGPU資産ではカメラ移動が内容の再準備につながる。

基準コードの `src/Graphics/Lumyte.Graphics.Drawing2D/Retained/DrawingSceneEntry2D.cs` は要素ID、内容、変換、clip、内容と属性の版を保持する。同ディレクトリの `DrawingScene2D.Borrow` は保持内容を貸し出すが、表示範囲を受け取らない。`Execution/Renderer2D.Retained.cs` の `PrepareRetainedAsync` は各entryを走査し、変換、clip、描画先寸法、倍率を含むキーで資産を探す。

[ADR-GRAPHICS-0025「木・ページ・実行順の役割」「device 資産と frame の所有権」](GRAPHICS-0025-retained-drawing-content.md)は内容と配置の分離、順序維持、GPU完了後の再利用を定める。本判断はその所有権を維持し、表示範囲と独立した要素内容の常駐を選択できる経路を追加する。既存経路の再利用条件やノード間batch統合の禁止は変更しない。

## 決定

2D描画層に任意利用の `VirtualDrawingScene2D` を追加し、要素IDごとにCPU命令列、配置、GPU資産への対応を保持する。表示範囲による選択とGPU常駐を分離し、カメラ移動で未変更の内容を再転送しない経路を設ける。UI要素の生成、入力、リストの計測、通信は扱わない。

### 利用者の変更前・変更後

例の目的は、記録済みの図形を保持し、表示位置だけを変えることである。両例の `content` は通常の `Canvas2D.End` が返した `DrawList2D` とする。

変更前は基準コードの既存APIを使う。内容は保持できるが、カメラ相当の変換も準備キーに含まれる。表示対象の選別と巨大座標の管理は呼出し側に残る。

```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;

// content、renderer、targetの初期化は省略する。
using var scene = new DrawingScene2D();
DrawingNodeId2D node = scene.Insert(scene.Root, 0, content);
scene.SetTransform(node, Matrix3x2.CreateTranslation(-100, -200));
PreparedDrawingFrame2D frame;
using (DrawingSceneReadLease2D read = scene.Borrow())
{
    frame = await renderer.PrepareAsync(read, target);
}
// frameの記録・送信・退役は後述の共通手順を使う。
```

変更後は提案APIで要素と表示範囲を別々に指定する。要素のローカル命令列を更新せずに、doubleのWorld原点と倍率を変更できる。

```csharp
using Lumyte.Graphics.Drawing2D;

// content、renderer、targetの初期化は省略する。
using var scene = new VirtualDrawingScene2D();
DrawingElementId2D item = scene.Add(
    content,
    new DrawingPlacement2D(1_000_000_000, 2_000_000_000),
    new Rect2D(0, 0, 100, 40),
    order: 0);
var view = new DrawingViewport2D(
    1_000_000_000, 2_000_000_000, 800, 600, 1);
PreparedDrawingFrame2D frame;
using (VirtualDrawingReadLease2D read = scene.Borrow(view))
{
    frame = await renderer.PrepareAsync(read, target);
}
// frameの記録・送信・退役は後述の共通手順を使う。
```

### 通常描画と仮想表示を同じフレームへ混在させる

通常の `Canvas2D` で記録した `DrawList2D` と仮想表示を、`DrawingFrameBuilder2D` へ追加順に並べる。rendererは一つの描画先に対して全項目を準備し、一つの `PreparedDrawingFrame2D` を返す。別々のframeを手動で重ねる必要はない。

以下は提案APIで「通常背景、仮想マップ、通常前景」を描く例である。背景と前景は既存Canvasで記録した `DrawList2D` とし、初期化は省略する。

```csharp
using Lumyte.Graphics.Drawing2D;

// backgroundとforegroundは通常のCanvas2D.Endで得た命令列。
// scene、view、renderer、targetの初期化は省略する。
var composition = new DrawingFrameBuilder2D();
composition.AddDrawing(background);
PreparedDrawingFrame2D frame;
using (VirtualDrawingReadLease2D read = scene.Borrow(view))
{
    composition.AddViewport(read);
    composition.AddDrawing(foreground);
    frame = await renderer.PrepareAsync(composition, target);
    composition.Clear();
}
// 共通手順でframeを一度だけ記録・送信・退役する。
```

背景はマップより前、前景はマップより後に描かれる。各仮想表示の内部では要素の順序を維持する。通常描画と仮想表示をまたぐ並べ替えやbatch統合は行わず、半透明の合成順を守る。

同じbuilderへ複数sceneの表示を追加でき、同じsceneの別カメラも追加できる。それぞれのViewportはローカル座標を持ち、追加時の `Matrix3x2` で描画先の論理座標へ配置する。変換後のViewport矩形をclipとし、要素内clipと交差させる。

以下は画面内の別位置へ仮想表示を埋め込む提案APIの例である。

```csharp
using System.Numerics;

// readはPrepareAsync完了まで生存させる。
composition.AddViewport(read, Matrix3x2.CreateTranslation(40, 80));
```

この配置は仮想表示全体へ適用する。倍率依存の解析は外側変換、カメラ倍率、DPIを合わせた実効倍率で精度を判定し、外側の拡大を無視して低精度の資産を再利用しない。既存CanvasのSave、Transform、Clip状態をbuilderへ暗黙に引き継がず、通常描画は各命令の捕捉済み状態を維持する。追加の外側clipが必要なら `AddViewport` の `targetClip` を描画先論理座標で指定する。

builderは命令列と借用への参照を保持するだけで、その所有権を取得しない。通常命令列は不変なので共有できるが、全読取り借用は準備完了まで呼出し側が保持する。準備済みframeは必要な値と資産の使用権を捕捉するため、準備後はbuilderをClearし、借用を解放できる。

準備中のbuilder編集と同じbuilderによる並行準備は拒否する。解放済み借用を含む場合は記録前に失敗し、準備の途中失敗では全項目の未公開資産を回収する。通常描画の資産も同じframeが所有し、一部だけ成功したframeを返さない。

描画先のclearはフレーム先頭で一度だけ行い、後続項目は既存の色を保持する。通常描画を含めた全フレームは既存の同時frame枠を一枠だけ使用する。仮想化の常駐予算は仮想内容だけに適用し、通常の一回描画を常駐キャッシュへ暗黙登録しない。

### 要素を更新と資産参照の単位にする

要素は不変の `DrawList2D`、ローカルBounds、配置、順序を持つ。IDはsceneとslot世代を含み、削除後のIDや別sceneのIDを拒否する。命令数とdraw数は要素数と一対一にしない。

内容、配置、順序の版を分ける。内容の差替えは当該要素のCPU解析とGPU内容資産への旧版参照を失効させ、配置と順序の変更は内容の版を進めない。同じ命令列を複数要素へ登録した場合も、要素IDは別、共有内容資産は同一にできる。

以下は提案APIによる位置変更と内容変更の例である。

```csharp
// scene、item、nextContentは作成済みとする。
scene.SetPlacement(item, new DrawingPlacement2D(1_000_000_010, 2_000_000_000));
scene.ReplaceContent(item, nextContent, new Rect2D(0, 0, 120, 40));
scene.SetOrder(item, 2);
```

最初と最後の操作では内容資産を再生成しない。内容変更はBoundsも同時に置換し、古い命令列と新しいBoundsが混ざる状態を公開しない。失敗した編集は直前の状態を保つ。

### 表示範囲から対象を選ぶ

sceneはWorld座標の保守的なBoundsを空間索引へ登録する。表示対象は可視矩形との交差で選び、周辺保持の候補は可視矩形を余白分だけ広げて選ぶ。借用時に全要素の命令列を走査せず、変更時に索引を更新する。

Boundsは描画内容内の変換、線幅、装飾を含むローカル描画範囲とする。呼出し側が包含を保証し、システムは過小なBoundsを検出しない。`null` は範囲不明として毎回可視候補に含め、誤った除外を避ける。

以下は提案APIによる範囲不明の内容と空の表示領域の例である。

```csharp
// contentは外部描画を含む記録とする。
DrawingElementId2D unknown = scene.Add(
    content, new DrawingPlacement2D(0, 0), localBounds: null, order: 1);
using VirtualDrawingReadLease2D empty = scene.Borrow(
    new DrawingViewport2D(0, 0, 0, 600, 1));
```

幅または高さが0なら描画対象は空とし、範囲不明の要素も描かない。通常の表示領域では範囲不明の要素が常に候補になるため、その件数に比例する走査は残る。

初期のsceneは平坦な順序付き要素群とする。既存sceneの親子木やclipを暗黙に平坦化しない。要素間は `order` の昇順、同値なら追加順で描き、要素内は命令順を維持する。

リストは縦に並ぶBounds、マップはXYに広がるBoundsとして同じ経路を使う。全域が見える縮小では可視要素数も増える。集約やLODを自動生成する契約ではなく、呼出し側が内容または登録要素を切り替える。

### doubleの配置とローカルGPUデータを分離する

World座標はdoubleの平行移動、内容は既存floatのローカル座標で表す。表示式は `viewport = (world - origin) × zoom` とし、DPIは既存 `RenderTarget2D.PixelScale` で最後に適用する。初期経路はカメラの回転と非一様ズームを扱わない。

カメラ原点との差をdoubleで求めてからfloatへ変換する。絶対World座標をfloatへ変換して引き算しない。単一の巨大形状の内部精度は改善しないため、呼出し側が近傍原点を持つ要素へ分割する。

以下は同じ位置を2倍で表示する提案APIの例である。

```csharp
var zoomed = new DrawingViewport2D(
    1_000_000_000, 2_000_000_000, 800, 600, 2);
using VirtualDrawingReadLease2D read = scene.Borrow(zoomed);
```

表示領域は800×600論理単位、Worldの可視範囲は400×300になる。clipはViewport座標の矩形として固定し、カメラで動かさない。要素内部のclipは配置とカメラの両方を適用する。

非finite値、負の寸法、0以下の倍率は拒否する。右端の加算、可視範囲への逆変換、GPU用floatへの変換が表現不能な場合も、準備で `ArgumentOutOfRangeException` として失敗する。精度が足りない値を飽和させたり、要素を黙って消したりしない。

### GPU内容資産とフレーム配置を分ける

GPU内容資産はローカルgeometryと不変の補助データを保持する。フレームは可視要素IDから内容資産の使用権を取得し、配置、カメラ、clipの小さなデータと実行順を別に記録する。絶対位置を含むgeometryや引数表をフレーム間で使い回さない。

内部では以下の対応を保つ。

```text
要素ID → 内容版 → 内容資産キー → allocation handle
要素ID → 配置版・順序版 → 今回の配置データと描画参照列
```

内容資産キーは不変命令列の同一性、device世代、描画方式、共有資源の有効性を含む。精度や解析が倍率依存なら、必要な倍率帯と描画先条件もキーに含める。カメラの平行移動だけでは内容資産キーを変更しない。

要素とallocationの対応はsceneに従属するrenderer別の内部接続で管理し、別deviceへGPU資産を共有しない。物理bufferは共有arenaの領域に分け、handleを介して参照する。領域の移動は参照中のフレームへ影響させず、旧領域は完了後に回収する。

以下は同じsceneを移動して再準備する提案APIの例である。

```csharp
// 前フレームは共通手順で退役済みとする。
using VirtualDrawingReadLease2D read = scene.Borrow(
    new DrawingViewport2D(1_000_000_020, 2_000_000_000, 800, 600, 1));
PreparedDrawingFrame2D moved = await renderer.PrepareAsync(read, target);
// movedも共通手順で記録・送信・退役する。
```

同じ倍率帯で常駐済みの標準内容なら、geometryの解析・転送は発生しない。配置データの転送とGPU命令記録は残る。内容の再利用とGPUコマンドバッファの再実行を混同しない。

曲線の分割精度などは倍率帯ごとに用意し、要求精度を満たす版だけ再利用する。ヒステリシスを使う場合も精度条件を下回らない。倍率変更で一切再準備しない保証はしない。

外部rendererは既存の登録を優先する。内部の再配置対応batchへ変換できない場合は、可視要素について従来の準備を行う。標準rendererへ黙って置換せず、このfallbackではカメラ移動時の再転送抑止を保証しない。

要素内の互換命令をbatch化し、要素間batch統合は行わない。要素ごとのdraw増加は残るが、一要素の変更で隣の要素を再uploadしない境界を優先する。

### Sceneを正本とする要素のライフサイクル

要素の論理寿命は `VirtualDrawingScene2D` が一元管理する。rendererは独立した要素登録簿を持たず、sceneに従属するdevice別の資産対応表を管理する。要素の削除とGPU領域の物理回収だけを分離し、CPUとGPUで別々に削除するAPIは設けない。

初回の準備でsceneとrendererの内部接続を作る。sceneは接続一覧を保持し、各接続には要素ID、内容版、資産参照の対応を保存する。rendererは同じ接続を追跡してallocatorと予算を管理し、sceneとrendererのどちらを破棄しても接続を解除する。

状態の反映は以下のとおりである。

- `Add` はsceneへ要素を登録する。GPU未準備も同じ要素の状態であり、別の要素生成とは扱わない。
- `ReplaceContent` は同じIDの内容版を進め、全接続の旧版への登録参照を失効させる。
- `Remove` はCPU登録、索引、全接続の要素対応を同じ編集境界で除去する。次の描画やLRU回収まで削除通知を遅らせない。
- sceneの `Dispose` は全要素を論理的に削除し、全接続を解除する。
- rendererの `Dispose` はそのrendererへの接続とGPU常駐状態を除くが、sceneの要素は削除しない。別rendererで同じCPU原本を再準備できる。

以下は提案APIでCPUとGPUの登録を同時に終了する例である。

```csharp
// sceneはrendererで準備済み。読取り借用は解放済みとする。
scene.Remove(item);
// 全rendererの対応表からitemが消える。
// renderer側のRemove呼出しは不要であり、そのような公開APIは設けない。
```

編集・準備・接続解除は同じownerで直列化し、複数rendererへの同時準備も呼出し側が直列化する。編集前の検証に失敗した場合は全接続を含めて状態を維持する。論理削除後の物理cleanup失敗は要素を復活させず、回収台帳へ残して再試行する。

共有内容資産は、生存する要素の登録参照と実行中frameの使用権を別に数える。最後の登録参照が消えた資産は未使用cacheへ残さず回収対象にする。他の生存要素が同じ資産を参照していれば、その資産自体は残せる。

GPU使用中の資産は削除後もframeが保持するが、sceneに生存要素として残さない。最後のframeが安全に退役した時点で領域を回収する。古いframeの退役が、削除済み要素や差替え前の版をcacheへ再登録することはない。

### 常駐予算とCPU命令列の寿命

sceneは登録中のCPU命令列と索引を保持し、rendererはsceneとの接続に従属してGPU内容資産と解析結果を保持する。画面外へ出ること、GPU資産を退避すること、sceneから削除することは別の操作とする。画面外でもCPU命令列は `Remove` またはscene破棄まで残す。

`DrawingVirtualizationOptions2D` は周辺保持の余白、未使用の要素参照の件数、GPU確保量、CPU解析の推定量を制限する。共有領域はowner単位で一度だけ計上し、断片化による未使用領域とpoolの確保量もGPU確保量へ含める。外部借用textureとsceneのCPU命令列はこの予算に含めない。

以下は提案APIで周辺保持と予算を指定する例である。

```csharp
// deviceとrenderersの初期化は省略する。
using var renderer = new Renderer2D(device, renderers);
renderer.ConfigureVirtualization(new DrawingVirtualizationOptions2D
{
    RetentionMargin = 128,
    MaxIdleElements = 512,
    MaxGpuBytes = 64 * 1024 * 1024,
    MaxAnalysisBytes = 64 * 1024 * 1024,
});
```

余白はViewport論理単位で倍率に応じてWorldへ換算する。初期経路は画面外の未準備要素を先行準備せず、既に準備した周辺要素を優先的に保持する。周辺外の未使用資産からLRUで回収し、予算が足りなければ周辺内の未使用資産も回収する。

可視準備に必要な予約は割当前に予算へ照合する。参照中と回収待ちの領域も計上し、収まらなければ `DrawingResidencyBudgetExceededException2D` で準備全体を失敗させる。画面の一部を黙って省略せず、rendererが送信やGPU待機を代行しない。

予算の0は該当資産を保持できないことを表す。既存の `DrawingRetentionOptions2D.MaxFramesInFlight` は両経路を合わせて適用し、仮想化経路の内容資産は既存idle cacheへ二重登録しない。

### 借用・非同期準備・GPU退役

sceneの編集は単一ownerで直列化する。読取り借用の生存中は編集とscene破棄を拒否し、複数の読取り借用は許可する。呼出し側は `PrepareAsync` の完了まで借用を保持し、返却されたframeはCPU借用へアクセスしない。

以下は提案APIで禁止する編集の例である。

```csharp
using VirtualDrawingReadLease2D read = scene.Borrow(view);
scene.Remove(item); // InvalidOperationException。sceneは変化しない。
```

準備途中の取消・失敗は未公開の使用権と予約を戻し、内容資産を常駐済みとして公開しない。同じrendererの並行準備は既存経路と同様に拒否する。

成功したframeは既存 `PreparedDrawingFrame2D` の手順で退役する。以下は両方の利用例で共通の成功経路である。

```csharp
using Lumyte.Graphics.Abstractions;

// frame、commands、deviceは初期化済みとする。
frame.Record(commands);
commands.Finish();
IGraphicsSubmission submission = device.Queue.Submit([commands]);
frame.AttachSubmission(submission);
await submission.WaitAsync();
commands.Dispose();
frame.Retire();
submission.Dispose();
frame.Dispose();
```

記録失敗では送信せず、コマンド破棄後に `AbortUnsubmitted` を呼ぶ。以下は未送信が確定している失敗の例である。

```csharp
// frameとcommandsの初期化は省略する。まだSubmitを試していない。
try
{
    frame.Record(commands);
}
catch
{
    commands.Dispose();
    frame.AbortUnsubmitted();
    frame.Dispose();
    throw;
}
```

Submitの成否不明、待機取消、device喪失は未送信や完了と見なさず、使用権を隔離する。以下は送信を試した後の失敗の例である。

```csharp
using Lumyte.Graphics.Abstractions;

// ownerはframeとcommandsを保持済みで、まだ解放しない。
// Record成功とcommands.Finishまでは完了している。
IGraphicsSubmission? submission = null;
try
{
    submission = device.Queue.Submit([commands]);
    frame.AttachSubmission(submission);
    await submission.WaitAsync(cancellationToken);
}
catch
{
    // AbortUnsubmitted、Retire、commands.Disposeを呼ばない。
    // ownerは取得できたsubmissionも保持し、実完了または
    // device世代の安全な退役を別途確認するまで隔離する。
    throw;
}
// 成功時だけ、共通手順のcommands.Dispose以降を行う。
```

後者はエラーを上位へ通知する抜粋であり、隔離した参照を保存するアプリのowner実装は省略する。待機取消でもGPU処理は継続し得るため、例外を観測しただけで資産を返却しない。device世代の退役を確認する仕組みはこの追加APIでは提供しない。

`Remove` と内容差替えは、新しい準備から旧資産を参照しないようにする。既に取得したframeは旧内容と領域を保持し、全GPU使用の退役後に回収する。device世代が変われば旧常駐情報を無効化し、新deviceにはCPU命令列から準備し直す。

借用した画像・textureの実体は呼出し側が全使用期間を通して生存させる。CPU参照の保持を資源の所有権移譲とは扱わない。renderer破棄も実行中GPU資産の強制解放や暗黙待機を行わない。

### API 差分

以下は基準コミットに対する追加宣言の抜粋である。既存の `DrawingScene2D`、`DrawingNodeId2D`、通常の `PrepareAsync` と `PreparedDrawingFrame2D` の契約は維持する。追加型は `Lumyte.Graphics.Drawing2D` assemblyに置き、UIやResourcesへの依存を加えない。

```diff
 namespace Lumyte.Graphics.Drawing2D
 {
+    // 順序付きのフレーム構成。参照先の所有権は取得しない。
+    public sealed class DrawingFrameBuilder2D
+    {
+        public DrawingFrameBuilder2D();
+        // nullはArgumentNullException。
+        public void AddDrawing(DrawList2D drawing);
+        // null変換はIdentity。finite行列、非負finite clip寸法を検査する。
+        // targetClipは描画先論理座標。nullなら追加clipなし。
+        public void AddViewport(VirtualDrawingReadLease2D source,
+            System.Numerics.Matrix3x2? transform = null, Rect2D? targetClip = null);
+        // 参照を除去する。参照先のDisposeは呼ばない。
+        public void Clear();
+    }
+
+    public readonly struct DrawingElementId2D : IEquatable<DrawingElementId2D>;
+
+    // Worldの平行移動。各成分はfinite。defaultは原点。
+    public readonly record struct DrawingPlacement2D(double X, double Y);
+
+    // 原点はWorld座標、寸法と保持余白はViewport論理単位。
+    // Borrow時にfinite、非負寸法、Zoom > 0を検査。defaultは不正。
+    public readonly record struct DrawingViewport2D(
+        double OriginX, double OriginY, double Width, double Height, double Zoom);
+
+    public sealed class VirtualDrawingScene2D : IDisposable
+    {
+        public VirtualDrawingScene2D();
+        // null内容、不正配置、不正Boundsを拒否。IDはsceneと世代に所属する。
+        public DrawingElementId2D Add(DrawList2D content,
+            DrawingPlacement2D placement, Rect2D? localBounds, long order = 0);
+        // 内容とBoundsを原子的に更新する。null Boundsは除外判定を行わない。
+        public void ReplaceContent(DrawingElementId2D element,
+            DrawList2D content, Rect2D? localBounds);
+        public void SetPlacement(DrawingElementId2D element, DrawingPlacement2D placement);
+        public void SetOrder(DrawingElementId2D element, long order);
+        // 全renderer接続の対応も同時に除去。実行中GPU領域は退役後に回収。
+        public void Remove(DrawingElementId2D element);
+        // 借用中の編集・破棄はInvalidOperationException。viewの値を捕捉する。
+        public VirtualDrawingReadLease2D Borrow(DrawingViewport2D view);
+        // 全要素を論理削除し、全renderer接続を解除。GPU待機はしない。
+        public void Dispose();
+    }
+
+    // sceneと表示選択の読取り権。Disposeは複数回呼べる。
+    public sealed class VirtualDrawingReadLease2D : IDisposable
+    {
+        public void Dispose();
+    }
+
+    public sealed record DrawingVirtualizationOptions2D
+    {
+        public double RetentionMargin { get; init; } = 128;
+        public int MaxIdleElements { get; init; } = 512;
+        public long MaxGpuBytes { get; init; } = 64 * 1024 * 1024;
+        public long MaxAnalysisBytes { get; init; } = 64 * 1024 * 1024;
+    }
+    public sealed class DrawingResidencyBudgetExceededException2D : InvalidOperationException;
+
     public sealed class Renderer2D
     {
+        // 最初の仮想化準備より前だけ設定可。null、負数、非finite余白を拒否する。
+        // 未指定ならDrawingVirtualizationOptions2Dの既定値を使う。
+        public void ConfigureVirtualization(DrawingVirtualizationOptions2D options);
+        // 全項目を追加順に準備する。準備中のbuilder編集はInvalidOperationException。
+        // 空構成も有効で、描画先のLoadOpだけを適用する。
+        public ValueTask<PreparedDrawingFrame2D> PrepareAsync(
+            DrawingFrameBuilder2D source, RenderTarget2D target,
+            CancellationToken cancellationToken = default);
+        // 借用をawait完了まで保持する。失敗時はframeを返さない。
+        public ValueTask<PreparedDrawingFrame2D> PrepareAsync(
+            VirtualDrawingReadLease2D source, RenderTarget2D target,
+            CancellationToken cancellationToken = default);
     }
 }
```

不正数値は `ArgumentOutOfRangeException`、null内容は `ArgumentNullException` とする。不正な要素IDは `ArgumentException`、借用中の編集と破棄後以外の不正な状態操作は `InvalidOperationException` とする。破棄後の操作と解放済み借用による準備は `ObjectDisposedException` とする。

GPU拡張境界は既存 `IPreparedCommandBatch2D` を維持し、再配置可能な内容だけ内部の追加interfaceを使う。公開の外部rendererに内部interfaceの実装を要求しない。以下は内容とフレーム配置の内部契約であり、既存の `IRetainedCommandBatch2D` とは別に扱う。

```diff
 namespace Lumyte.Graphics.Drawing2D
 {
+    internal readonly record struct DrawingFramePlacement2D(
+        System.Numerics.Matrix3x2 LocalToViewport,
+        Rect2D ViewportClip);
+
+    internal interface IPlacedDrawingAsset2D : IDisposable
+    {
+        // 推定CPU解析量と、共有allocation ownerの台帳へ接続する。
+        long EstimatedAnalysisBytes { get; }
+        // 外部資源の宣言は既存契約を維持する。
+        void DeclareResources(IDrawingResourceDeclarations2D resources);
+        // 直列記録のみ。residentはGPU完了後にownerが公開した状態。
+        // placementを資産へ保存せず、フレーム私有の領域へ記録する。
+        void RecordPlaced(
+            Lumyte.Graphics.Abstractions.IGraphicsCommandBuffer commands,
+            Lumyte.Graphics.Abstractions.IGraphicsTextureView target,
+            DrawingFramePlacement2D placement, bool resident);
+    }
 }
```

## 検討した代替案

比較した案と採用しない理由は以下のとおりである。

- **全命令を記録してclipだけ適用する**: 既存経路をそのまま使えるが、画面外の準備と走査を削減できない。
- **既存sceneへ暗黙に仮想化を適用する**: 利用側の追加指定を減らせるが、正しいBoundsがない内容と既存の親子clip契約を変更する。明示的な追加経路を選ぶ。
- **要素ごとにGPU bufferを作る**: 所有者は明確だが、小さな要素でもGPU allocationが増える。論理的な要素対応と物理的な共有領域を分ける。
- **カメラ変換込みの資産を保持する**: 既存の準備済み資産を使いやすいが、平行移動で同じgeometryを再生成する。内容と配置を分離する。
- **ノード間のbatch統合を同時に導入する**: draw数を減らせるが、隣接要素間の更新・所有権まで変わる。既存の要素境界を維持する。
- **画面外でCPU命令列も自動破棄する**: 常駐量を抑えられるが、再生成providerと非同期取得の契約が必要になる。登録と削除は呼出し側が管理する。

## 結果と影響

利用者は要素単位で命令列とGPU資産の対応を保持し、表示範囲だけを準備できる。標準の再配置対応資産では平行移動によるgeometryの再解析と再転送を避けられる。一方、要素登録、保守的なBounds、CPU命令列の削除、外部資源とGPU退役の管理は利用者に残る。

CPU索引、資産台帳、arenaの断片化、可視要素の順序付けが追加費用になる。全フレームが変更要素数だけに比例する保証や、一定のfps保証はしない。未使用資産の回収と参照中資産の予算不足を区別し、予算不足は明示的な準備失敗として扱う。

### 受け入れ条件

検証する振る舞いは以下のとおりである。

- 通常背景、仮想表示、半透明の通常前景、複数scene、同一sceneの複数カメラを追加順に合成し、通常経路と画素比較する。外側変換、clip、空構成、一回だけのclear、全項目の失敗時回収も確認する。
- 固定矩形を100万要素登録し、借用・準備時に全命令列を列挙せず、可視候補だけを準備する。初回登録費用と索引更新費用は別に確認する。
- 範囲不明、空Bounds、負の位置、境界接触、0寸法、不正値、演算のoverflowを確認する。過小Boundsは呼出し側の契約違反として区別する。
- 同じ倍率帯でパンして戻った場合、常駐済み内容の解析回数とgeometry転送量が増えない。配置データ転送は別に数える。
- 巨大World座標と通常座標で、相対位置と画素が一致する。DPI変更、clip、ズーム、倍率帯変更も検証する。
- 半透明、画像、文字、曲線、要素内clip、同じ内容の複数配置、同順序値を既存経路と画素比較する。
- 一要素の更新と削除が他要素の内容資産を失効させない。古いID、別sceneのID、借用中編集、不正操作後の原子性を確認する。
- LRU退避、共有owner計上、断片化、0予算、単一巨大要素、複数frameの予算不足で無制限確保や描画欠落がない。
- 複数rendererで準備した要素のRemove、内容差替え、scene破棄が、描画の再実行なしに全接続へ反映される。最終登録参照の除去後に旧資産がidle cacheへ残らず、古いframeの退役でも再登録されない。
- rendererだけを破棄してもCPU要素は残り、別rendererへ再準備できる。sceneとrendererの各破棄順で接続参照が残らない。
- GPU実行中の差替え、退避、削除、取消、記録失敗、送信成否不明、device喪失で領域を早期再利用しない。
- 外部rendererが呼ばれ、再配置非対応のfallbackが従来の描画結果と一致する。

この判断はUI、入力、可変長リストの計測、地理座標、通信、非同期の内容生成、自動LODを対象にしない。受け入れ条件は実装時の確認事項であり、この設計文書だけで達成済みとは扱わない。
