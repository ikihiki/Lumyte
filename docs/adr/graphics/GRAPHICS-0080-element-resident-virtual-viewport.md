# ADR-GRAPHICS-0080: Scene内のViewportで部分的な仮想スクロールを行う

- 状態: 採用
- 日付: 2026-12-08
- 更新日: 2026-12-10（既存の保持SceneとSessionに統合）
- 基準コミット: `2a77965f5db075d433e507497e94c135e69201e8`
- 変更関係: 一部変更
- 変更元: [GRAPHICS-0081「保持Sceneの差分転送」](GRAPHICS-0081-drawing2d-pipeline-session.md#保持sceneの差分転送)
- 変更対象: Viewport内の可視選択、配置による転送、ノード削除の資産反映
- 継続する判断: Rendererによる専用資産所有、Sessionによる実行と容量管理、描画順、借用入力の寿命

## 背景

マップや長いリストを2D描画に混在させる利用者は、一部分だけをスクロール・拡大したい。画面外をclipするだけでは全内容の準備が残り、Scene全体へカメラを適用すると固定の背景や操作表示まで動いてしまう。

基準コードの `src/Graphics/Lumyte.Graphics.Drawing2D/Retained/DrawingScene2D.cs` は安定ノードIDと内容・属性の版を持つ。同じ基準の `src/Graphics/Lumyte.Graphics.Drawing2D.RenderGraph/DrawingRetainedSceneState.cs` はノードごとに準備済みページを保持するが、属性変更でも変換済み内容を再解析する。削除ノードの資産は次の宣言時に生存ノードと照合して解放する。

[GRAPHICS-0025「木・ページ・実行順の役割」](GRAPHICS-0025-retained-drawing-content.md#木ページ実行順の役割)の木と命令列を維持する。[GRAPHICS-0081「所有権、容量、失敗」](GRAPHICS-0081-drawing2d-pipeline-session.md#所有権容量失敗)の共通Sessionに接続し、別の実行器や仮想描画Sceneを追加しない。

## 決定

既存 `DrawingScene2D` の部分木にViewportを設け、その配下だけへカメラ、可視範囲検索、表示領域のclipを適用する。操作はScene所有の `DrawingViewport2D` ハンドルから行い、CPU登録とRendererのノード寿命を一致させる。通常描画との合成、容量予約、GPU実行と完了確認は既存の共通PipelineとSessionを使う。

### 利用者の変更前・変更後

変更前は既存Sceneへ内容を登録し、表示位置を変更する。clipは設定できるが、独立したカメラやBoundsによる可視選択はない。

```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;

// contentはCanvas2D.Endで記録済みとする。
using var scene = new DrawingScene2D();
DrawingNodeId2D node = scene.Insert(scene.Root, 0, content);
scene.SetTransform(node, Matrix3x2.CreateTranslation(-100, -200));
```

変更後はViewportへ登録する。以下の追加APIで、通常描画と仮想表示を同じSceneに配置する。

```csharp
using Lumyte.Graphics.Drawing2D;

// background、content、foregroundの記録は省略する。
using var scene = new DrawingScene2D();
scene.Insert(scene.Root, 0, background);
DrawingViewport2D viewport = scene.AddViewport(
    scene.Root, 1, new Rect2D(40, 80, 800, 600));
DrawingNodeId2D item = viewport.Insert(
    0, content, new Rect2D(0, 0, 100, 40));
viewport.SetWorldOffset(item, new DrawingOffset2D(1e12 + 20, 1e12 + 10));
viewport.SetCamera(new DrawingCamera2D(1e12, 1e12, 1));
scene.Insert(scene.Root, 2, foreground);
```

背景と前景は移動せず、Viewport内の内容だけがスクロールする。Viewportの位置は親座標系、カメラの原点はViewport内のWorld座標で表す。

### 既存Sessionで実行する

描画定義は同じbuilderへ保持Sceneを追加する。通常の命令列や画像効果も同じbuilderへ追加でき、独立した送信を挟まない。

```csharp
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;

// device、resources、targetはhostが用意する。
// resourcesとtargetの借用資源は保持参照の解放まで生かす。
await using var session = new GraphicsPipelineSession(
    device, new GraphicsSessionLayoutBuilder().Build(), new());
using DrawingRenderer2D renderer =
    new StandardDrawingPipelineBuilder2D().Build(session);
var drawing = new SceneDrawing(renderer, resources);
using (DrawingSceneReadLease2D read = scene.Borrow())
{
    await session.ExecuteAsync(drawing, (read, target));
}
// ExecuteAsyncが実GPU完了と安全な後処理まで管理する。

sealed class SceneDrawing(
    DrawingRenderer2D renderer, DrawingPipelineResources2D resources)
    : IGraphicsPipelineDefinition<(
        DrawingSceneReadLease2D Scene, DrawingTarget2D Target)>
{
    public void AppendTo(
        GraphicsPipelineBuilder builder,
        (DrawingSceneReadLease2D Scene, DrawingTarget2D Target) input,
        CancellationToken cancellationToken = default)
    {
        renderer.AppendTo(builder, input.Scene, input.Target,
            resources, cancellationToken);
    }
}
```

`SceneDrawing` は利用側の合成定義であり、新しいライブラリ型ではない。借用は非同期実行の完了まで保持する。SessionのResetはGPU資産を失効させるが、SceneのCPU登録は維持する。

### Viewportの範囲と更新

Viewportハンドルは所有SceneとノードIDを参照する。独立したScene、allocator、GPUキャッシュを所有しない。初期対応はViewportの直接の内容子に限定し、入れ子のViewportや仮想スコープをまたぐ部分木の移動は明示的に拒否する。

以下はカメラ、表示枠、内容を別々に更新する例である。

```csharp
viewport.SetCamera(new DrawingCamera2D(1e12 + 100, 1e12, 2));
viewport.SetBounds(new Rect2D(40, 80, 1000, 600));
viewport.ReplaceContent(item, nextContent, new Rect2D(0, 0, 120, 40));
```

カメラは中を見る位置を、Boundsは表示枠を、内容差替えは命令列を変更する。Viewport自身の `Node` を既存 `SetTransform` へ渡せば、枠全体を祖先に対して配置できる。要素の順序は既存の木の順序と命令順を維持し、半透明をmaterial順へ並べ替えない。

異なるViewportは独立したカメラを持つ。通常描画は仮想化の対象にせず、Viewportのclipを外側へ漏らさない。0幅または0高さのViewportは描画対象を持たない。

### 可視性と生存を分離する

Boundsはローカルの命令内変換、線幅、装飾を含む保守的な描画範囲とする。呼出し側が包含を保証し、システムは過小なBoundsを検出しない。`null` は範囲不明として可視候補から除外しない。

以下は範囲不明の内容を登録する例である。

```csharp
DrawingNodeId2D unknown = viewport.Insert(1, externalContent);
// null Boundsなので画面外除外を行わない。
```

Boundsの階層的な矩形索引であるBVHを使い、Viewportごとに可視候補を求める。`ViewportQueryVisits` は直近の空間検索で検査した枝数を示す。Sceneの計画更新と描画順の列挙まで可視件数だけに比例する保証ではない。

可視集合は描画対象、生存集合は登録要素を表す。画面外へ出ても削除扱いにせず、GPU資産を予算内で保持する。索引はBoundsと配置の更新で維持し、検索のために全命令列を展開しない。範囲不明の要素はその件数に応じた走査が残る。

縮小して全域が見える場合は可視件数も増える。自動LODやデータの集約は行わず、呼出し側が要素または内容を切り替える。リストの計測・項目生成・通信は2D描画層へ持ち込まない。

### World座標とGPU内容を分離する

Worldの配置とカメラ原点はdouble、既存命令列はfloatのローカル座標を使う。原点との差をdoubleで求めてからGPUへ渡し、絶対座標を先にfloatへ変換しない。

Viewport内の基本式は以下のとおりである。

```text
viewport = (local + worldOffset - cameraOrigin) × zoom
target   = Viewport内の位置 → 表示枠の位置・祖先変換 → DPI
```

ローカル変換がある場合は内容へ先に適用する。Viewportのclipはカメラでは動かさず、表示枠と祖先のclipを交差する。単一geometry内部のfloat精度までは改善しないため、巨大な形状は近傍原点の要素へ分ける。

非finiteな配置と原点、0以下または非finiteの倍率、負または非finiteの表示寸法は拒否する。計算結果が表現不能な場合も黙って飽和させない。検証失敗で直前のカメラや配置を壊さない。

### 要素とGPU資産のライフサイクル

CPU登録の正本はScene、device別の資産所有者は既存Rendererとする。Sceneは接続先へノードの変更・削除を通知し、Renderer側に別の論理寿命を持たせない。

```csharp
viewport.Remove(item);
// CPU登録と全Renderer接続の対応を失効する。
// Renderer側へ個別にRemoveを呼ぶ必要はない。
scene.Remove(viewport.Node);
// Viewportとその配下を削除する。以後ハンドルは使用できない。
```

内容差替えは当該ノードの旧版だけを失効する。削除とScene破棄は次の描画を待たず新規利用を止め、GPU使用中の領域だけを安全な退役まで保持する。古い実行の完了が削除済み要素を復活させてはならない。

既存の明示snapshotは過去状態の所有者として扱う。Sceneの編集から独立した凍結内容を維持し、生存する最新Sceneの登録と混同しない。通常の借用中の編集は禁止する。

Renderer破棄は専用GPU資産と接続を解放するが、SceneのCPU原本は消さない。Sessionの実行中・解放失敗・送信成否不明の保護は既存契約を維持し、CPU削除をGPU完了と見なさない。

### 内容の再利用と容量

カメラの平行移動と内容の版を分離する。標準の保持経路ではローカルgeometryを保持し、配置・clipに必要なフレームデータだけを更新する。要素内容の変更では該当ノードの資産だけを更新する。

常駐の再利用例は以下のとおりである。

```csharp
// 前のExecuteAsyncが完了している。
viewport.SetCamera(new DrawingCamera2D(1e12 + 20, 1e12, 1));
using DrawingSceneReadLease2D moved = scene.Borrow();
await session.ExecuteAsync(drawing, (moved, target));
```

Sessionの標準保持経路で再配置対応の内容が常駐済みならgeometryの転送を繰り返さない。rootや配置の更新、グラフ宣言、draw記録は残る。ズームで要求精度が変わる場合の再準備と、通常の即時描画の転送は別に扱う。

所有領域を表すclipとpaint graph内部の画素依存maskなど、再配置で描画意味を維持できない内容は既存の変換済み解析へ戻す。このfallbackと従来の直接Renderer経路では、カメラ変更時の再解析・転送省略を保証しない。独自の選択規則を使う保持Scene受付の制限は変更しない。

GPU資産、解析結果、索引・接続の保持メタデータは対応する既存容量管理へ接続する。画面外の資産は上限内で保持し、不要な資産を回収してから新規準備する。予算不足を描画の欠落で隠さず、既存の容量不足として報告する。

要素とGPU bufferを一対一にせず、既存の型付きallocatorとページ所有者を使う。ノードをまたぐbatch統合は追加しない。基本Canvasと即時命令列の互換性を維持し、未対応の実行経路は危険な描画を行う前に明示的に拒否する。

### API 差分

以下は基準コミットへの追加の主要宣言である。既存のCanvas、命令列、Scene、RendererとSessionの呼び出しは削除しない。

```diff
 namespace Lumyte.Graphics.Drawing2D
 {
+    public readonly record struct DrawingOffset2D(double X, double Y);
+    // Originはfinite、Zoomはfiniteかつ正。defaultのカメラは不正。
+    public readonly record struct DrawingCamera2D(
+        double OriginX, double OriginY, double Zoom);
+
     public sealed partial class DrawingScene2D
     {
+        // boundsは親座標系の有限・非負寸法。入れ子はNotSupportedException。
+        public DrawingViewport2D AddViewport(
+            DrawingNodeId2D parent, int index, Rect2D bounds);
+        // 直近のViewport空間検索で検査した枝数。フレーム全体の計算量ではない。
+        public long ViewportQueryVisits { get; private set; }
     }
+
+    // Scene所有の型付きハンドル。独立したDisposeは設けない。
+    public sealed class DrawingViewport2D
+    {
+        public DrawingNodeId2D Node { get; }
+        // null Boundsは除外判定をしない。contentは不変の既存命令列。
+        public DrawingNodeId2D Insert(
+            int index, DrawList2D content, Rect2D? localBounds = null);
+        public void SetCamera(DrawingCamera2D camera);
+        public void SetBounds(Rect2D bounds);
+        // nodeはこのViewportの直接の子に限る。
+        public void SetWorldOffset(DrawingNodeId2D node, DrawingOffset2D offset);
+        public void ReplaceContent(
+            DrawingNodeId2D node, DrawList2D content,
+            Rect2D? localBounds = null);
+        public void Remove(DrawingNodeId2D node);
+    }
 }
```

数値不正は `ArgumentOutOfRangeException`、null内容は `ArgumentNullException` とする。別Scene、削除済みID、別Viewportの子は `ArgumentException` とし、破棄済みSceneは `ObjectDisposedException` とする。借用中の編集と未対応の階層操作は既存の状態検査と追加の `NotSupportedException` で拒否する。

内部の描画root引数は再配置のため64バイトから128バイトへ拡張する。追加領域はaffine変換とViewport clipの逆変換を持ち、CPU宣言・転送レイアウト・shaderのABI検査を同時に更新する。既存の公開命令形式は変更せず、新しいshaderと古いrootレイアウトの組合せを許容しない。

```diff
 namespace Lumyte.Graphics.Drawing2D
 {
     internal partial record struct DrawRangeArguments2D
     {
+        public partial System.Numerics.Vector4 PlacementLinear { get; set; }
+        public partial System.Numerics.Vector4 PlacementOffset { get; set; }
+        public partial System.Numerics.Vector4 ViewportLinear { get; set; }
+        public partial System.Numerics.Vector4 ViewportBounds { get; set; }
     }
 }
```

通常の基本描画用と型付きroot引数にも同じ領域を追加する。再配置しない描画は従来の座標処理を選び、変更したABIで記録する。

## 検討した代替案

比較した案と不採用理由は以下のとおりである。

- **Scene全体へカメラを渡す**: 引数は少ないが、固定表示や複数の独立したスクロール領域を表せない。
- **独立した仮想Sceneと実行器を作る**: 機能を隔離できるが、既存の保持Scene、Session、通常描画との合成と寿命管理を重複させる。
- **SceneだけにInsertを置く**: 所有権は明確だが、仮想スコープへの所属が読み取りにくい。操作はViewport、所有権はSceneに分ける。
- **可視ノードだけを生存ノードとして渡す**: 実行列は単純だが、画面外へ出るたびにGPU資産を削除して再準備する。
- **変換済み命令列を保持する**: 現行の解析を再利用しやすいが、パンでgeometry再転送が起きる。
- **画面外でCPU命令列も破棄する**: CPU常駐量を削減できるが、内容生成providerと非同期取得の別契約を要求する。

## 結果と影響

利用者は通常描画と仮想表示を一つのSceneへ配置し、Viewportから要素を登録できる。既存の保持描画と共通Pipelineを使うため、別の送信・GPU完了通知を管理する必要はない。保守的なBounds、外部借用資源の生存、CPU要素の登録と削除は利用者に残る。

索引、配置データ、資産対応の管理費用が増える。ノード数とdraw数の増加は残り、一定fpsや全フレームの変更件数比例は保証しない。初期対応の直接子制約と未対応階層は明示的な制約として扱う。

### 受け入れ条件

設計の成立を以下の振る舞いで確認する。

- 固定の兄弟、複数Viewport、半透明、祖先変換とclipが描画順を保ち、通常描画の結果と一致する。
- 巨大World座標、パン、ズーム、表示枠の変更で相対位置とclipが一致する。
- 画面外ノードは生存を維持し、常駐済みの再表示でgeometryの転送を繰り返さない。
- 可視検索は全命令を展開せず、Bounds索引を利用する。null Boundsの費用は区別する。
- 要素の変更・削除・Scene破棄が全接続へ反映され、古い実行から再登録されない。
- 範囲不正、0寸法、失効ハンドル、別スコープ、未対応階層、失敗時の原子性を検証する。
- Session容量不足、Reset、準備失敗、取消、解放再試行で所有権を失わない。
- 実バックエンドで変更後の二回目の実行を検証層と画素読戻しで確認する。

UIの項目生成、選択、入力、計測、通信、地理座標系、自動LODは対象外とする。性能値と実行ログは本判断へ含めず、実装と検証の結果は別に報告する。
