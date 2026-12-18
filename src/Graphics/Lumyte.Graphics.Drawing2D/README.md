# Lumyte.Graphics.Drawing2D

通常のCanvas2DとRenderer2DはRenderGraph・ImageEffectsへ依存しません。
図形、パス、画像、外部文字の描画形式、塗りとclipをCPUに記録し、Graphics command bufferへ直接描画します。
レイヤーと画像エフェクトは別パッケージのDrawing2D.RenderGraphに分離しています。

同パッケージの`DrawingPipelineTemplate2D.Compile(list, targetInfo, device.Caps)`は、
DrawListから直接Graphics専用テンプレートを構築します。解析用の公開中間オブジェクトは使いません。実行時は型付き準備Stageと描画を同じcompiled runで行い、
フレームごとのtarget・画像・native ownerを明示的に渡します。直接Rendererの経路は引き続き使えます。
[GRAPHICS-0073](../../../docs/adr/graphics/GRAPHICS-0073-drawing2d-pipeline-components.md)を参照してください。

色の公開APIは `Lumyte.Mathematics.Colors.SRgba<float>` を使います。SRgbaは有限なencoded raw値を保存し、負値・HDR・範囲外alphaも許します。描画のcanvas、paint、stop、solid node、target clearは受入時にRGBA全成分を0〜1として検証し、不正値を状態へ保存する前にArgumentOutOfRangeExceptionで拒否します。stopのoffsetは有限値で、重複と範囲外を許し、factoryが非減少順を検証します。defaultは透明黒、透明な非黒のRGBも保持します。パレットの `SRgba8` は `SRgba<float>` 引数へ暗黙に byte /255f で正規化され、gamma変換・premultiplyはしません。一般の `SRgba<T>` はraw値のままです。rawコードのcastは `SRgba8.Red.ToCodes().ConvertChecked<float>()`、明示した結果型への正規化は `ToNormalized<double>()` を使います。

名前付き色はC# 14のstatic extension propertyです。encoded描画には `SRgba<float>.Red`、linear値には `LRgba<float>.Red`、byteコードには `SRgba8.Red` を選びます。getterはofflineで焼き込んだreadonly値のcopyだけで、lookup時の変換はありません。CLR初期化とcopyはliteral constではありません。`CssColors.All/TryGet` は149件のreference catalogとして残ります。

```csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

var canvas = new Canvas2D();
canvas.Begin();
canvas.FillRect(new Rect2D(20, 20, 100, 50), SRgba<float>.Red);
DrawList2D list = canvas.End();
PaintGraph2D paint = PaintGraph2D.Solid(SRgba<float>.CornflowerBlue);
SRgba<float> color = SRgba<float>.Red; // 既にtarget型の正規化encoded値。

using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault());
using PreparedDraw2D prepared = await renderer.PrepareAsync(list, new RenderTarget2D
{
    View = targetView,
    LoadOp = AttachmentLoadOp.Clear,
});
using (IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new()))
{
    prepared.Record(commands);
    commands.Finish();
    using IGraphicsSubmission submission = device.Queue.Submit([commands]);
    await submission.WaitAsync();
}
```

targetViewは同一deviceの単一mip/layerのRgba8SrgbまたはRgba16Float attachmentです。
初期target状態はColorAttachment、入力画像はSampledへ可視化済みとします。
PrepareAsyncはgraphを作らず、固定資源とbatchを準備します。Recordは一回だけ使い、GPU完了後に
command buffer、準備ownerの順に解放します。

既定shaderの単色FillRectは、連続する最大1,024矩形をinstance描画へまとめます。
回転・拡大・DPI・最大8段の矩形clipと、元の4×4 coverage・描画順を維持します。
任意path clip、他のpaint、外部shaderは汎用の評価経路を使います。
upload/data bufferとargument tableはRenderer単位で、準備ownerがGPU完了後に解放されてから再利用します。
idleは最大3組・8 MiBです。未完了の準備間で共有せず、device lossや失敗時は破棄します。

11描画命令には専用interfaceがあり、DrawingCommandRenderers2Dへ実装を直接渡します。
CreateDefault()はdeviceやDIを使わず既定構成を作ります。UseGraphics2Dによる登録と後勝ち上書きも可能です。
外部batchはRecordでupload・compute・render等の複数コマンドを発行し、内部同期を記録できます。
DeclareResourcesでは外部共有texture・bufferのアクセスを宣言し、graph側のadapterが依存へ変換します。
batch私有資源はbatchが所有・同期し、外部資源の入口・出口のstateと可視性を維持します。

塗りは単色、linear/radial/sweep gradient、画像pattern、path clip、変換、隔離合成を扱います。
`PaintGraph2D.Composite(source, backdrop, mode)`はCOLR v1の全28種類の演算を提供します。
sourceとbackdropを同じsubpixel位置で評価して合成し、描画先attachmentの内容は読みません。
色stopの補間とblendはlinear-lightのpremultiplied RGBAです。

COLRの退化したgradientも表現できます。空のstop列は透明、1 stopは一定色です。
3点linearの投影が退化する場合と、同一の2円radialは透明になります。
2円radialの半径は符号付きfinite値を保持し、描画点では補間半径が正の解だけを使います。
簡略形の単一中心radialのradiusは引き続き正数を要求します。
Repeat/Reflectで2 stop以上のoffset spanが0なら透明です。
開始角と終了角が同じsweepは、Padではその角の前後で端色を切り替え、Repeat/Reflectでは透明になります。
`PaintGraph2D.CoverageMask` は線形画像の赤・緑のいずれかのチャンネルを被覆率として使います。
`CoverageChannel2D.Red` と `CoverageChannel2D.Green` で塗りと縁などを切り替えられます。
領域とその余白が描画完了まで固定されている場合は `immutableContent: true` でキャッシュを許可できます。

`PaintGraph2D.DistanceField`はMSDF/MTSDFで任意のpaintをmaskします。
sourceはsRGBでないRgba8UnormまたはRgba16Floatのatlasとし、0.5を輪郭、値の増加側を内側とします。
DistanceRangeはsource texelで表す距離の総幅です。MSDFはRGB median、MTSDFは拡大時にRGB median、
縮小時にalphaのtrue distanceも使います。sourceのalphaは通常の透明度ではありません。
画像patternのsamplingはraw channel・linear filter・透明な領域外へ正規化されます。
atlasをSampledへ可視化し、GPU完了まで保持する契約は通常の画像patternと同じです。
FillPathはNonZero/EvenOddの複合輪郭を塗り、開いたcontourは塗り時に閉じます。
CPUで内部を三角形化せず、GPU fragment shaderで符号付き交差を加算して巻き数を求めます。
NonZeroは巻き数が0以外、EvenOddは奇数のサンプルを塗ります。同方向の重複輪郭は
NonZeroでは塗られ、EvenOddでは抜けます。逆方向の輪郭は巻き数を相殺します。
共有頂点は半開区間で一度だけ数え、水平辺は交差に含めません。
曲線の辺への分割とuploadはCPU、内外判定と4×4サンプルのcoverage計算はGPUです。
ClipPathとpaintのpath clipも同じGPU判定を使います。
使用例: `canvas.FillPath(path, color, FillRule2D.NonZero)`（既定）、
`canvas.FillPath(path, color, FillRule2D.EvenOdd)`。
文字描画には別パッケージの[Lumyte.Graphics.Text](../Lumyte.Graphics.Text/README.md)を使います。
TextLayout2Dをcanvas.DrawTextで記録すると、文字輪郭と装飾をFillPathへ展開し、
同じpaint・変換・clipを適用できます。COLR v1のTextPaintGeometry2Dは、そのpaint graphとboundsを
FillRectへ展開して2Dバックエンドで直接評価します。カラーglyph用のbitmapやtexture uploadは不要です。
MSDF/MTSDFを選ぶ場合はTextパッケージのDistanceFieldText2Dで通常輪郭のatlasを準備し、
uploadを記録してからDrawで矩形へ展開します。混在するCOLR paintはvector graphを維持します。
基本Drawing2Dへフォントライブラリの依存は加わりません。

文字組みは外部ライブラリが担当し、パス・mesh・coverage・SDF/MSDF/MTSDF・画像で描画を依頼できます。
既存のsampler付き`DrawDistanceField`も引き続き利用できます。
Textのatlasでは、任意のpaintと組み合わせられる`PaintGraph2D.DistanceField`を使います。
設計・APIは以下を参照してください。

- [基本描画・paint・資源管理](../../../docs/adr/graphics/GRAPHICS-0018-2d-graphics-engine.md)
- [線・パス](../../../docs/adr/graphics/GRAPHICS-0019-2d-paths-and-strokes.md)
- [画像・mesh](../../../docs/adr/graphics/GRAPHICS-0020-2d-images-and-meshes.md)
- [文字向け形式・COLRv1](../../../docs/adr/graphics/GRAPHICS-0021-2d-glyph-representations.md)
- [Parleyによる文字組み・COLR対応の拡張](../../../docs/adr/graphics/GRAPHICS-0024-text-rendering.md)

## 外部の描画資源

ResourceManagerなしでは、生成済みのpipelineと任意のsamplerをまとめて渡します。

```csharp
using var vertex = device.CreateShader(vertexArtifact);
using var fragment = device.CreateShader(fragmentArtifact);
using var pipeline = device.CreateGraphicsPipeline(new() { VertexShader = vertex, FragmentShader = fragment });
var resources = new DrawingResources2D(device, pipeline);
using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault(), resources);
using var prepared = await renderer.PrepareAsync(drawList, target);
// Record/SubmitとGPU完了の後に、上記所有者を逆順に解放する。
```

DrawingResources2DはDevice/Pipeline/Samplerの借用参照で、fragment artifactはpipelineのshaderから取得します。
resourcesを省略するとDrawingShaders2Dの埋め込みartifactから必要時に生成し、renderer内で共有します。
既定artifactはDrawingShaders2D.Vertex/Fragmentからも参照できます。

外部資源の所有者をrendererへ移譲する場合はresourceOwnerへIDisposableを渡します。
rendererとpreparedは内部でその所有者を共有し、最後の使用が返った時に一度だけ解放します。
validateResourcesにはResourceLease.Value等の有効性検査を接続できます。検査失敗時に埋め込みへ切り替えません。

Resources連携はLumyte.Resources.Graphics.Drawing2Dを使います。

長方形のsolid/imageと、その単一opacityは、疎なimage metadataを共有する専用record pipelineで評価します。CPUで形状・paintの適格性を検査します。丸角・円も含む小規模なimage/solidグラフ（opacity・clip・合成、透明zeroを含む8エントリ以内）には別の限定record pipelineを使います。勾配、一般geometry、大きなグラフは従来の汎用graphへ戻します。clip・image sampling・premultiplied値の計算順序と256命令上限は変更しません。

既定fragment shaderは命令数に応じて8・16・256要素の作業配列を使い分けます。単純なshape・paint・clipで256要素を各coverageサンプルに初期化する負荷を避け、既存の256命令上限と4×4サンプルのcoverage評価を維持します。8/9・16/17・256命令はGPU画素テストで検証します。
AddGraphics2Dで登録し、AcquireRenderer2DAsync→CreateRendererで生成します。
元のResourceLeaseを所有者として一つだけ保持し、描画用のproviderや別のpipeline leaseは作りません。

`DrawingCanvas2D.Replay(DrawList2D)`で保持した描画commandを現在のtransform/clipの下へ再生できます。元のDrawListを変更せず、Widget等の上位構築やOnRecordの再実行を要求しません。描画commandが参照するtexture/font等の借用資源は通常どおりGPU完了まで保持してください。

clip の CPU 正規化は binary64 の順序付き FMA・半開 Y 遷移・4×4 の各 sample bit を維持します。固定 sample 行で辺の厳密な winding 寄与が消える位置を同じ述語で二分探索し、符号付き区間を合成します。交点の除算や epsilon、平均 alpha への置換は行いません。異なる不変 clip stack も captured transform・fill rule・全 segment が一致すれば同じ準備内で共有し、hash 衝突は全要素比較で検証します。準備をまたぐ mask cache は追加しません。従来の面積・sample-edge 予算を保ち、cache は最大4096 identity・推定 payload 32 MiB（geometry と alias も課金）、構造 hash は最大65536 source segment に制限します。deferred pack 完了または中止時に両 cache を解放します。

## 内容と配置を保持する

`Canvas2D.End()` が返す不変の `DrawList2D` を、そのまま `DrawingScene2D` に配置します。別の内容型への変換は不要です。同じ記録を複数の配置・scene で共有でき、位置の変更では Canvas 全体の再記録は不要です。`DrawList2D.Count` は記録済み命令数です。従来の `PrepareAsync(DrawList2D, ...)` も引き続き使用できます。

正規化済みの CPU ページは `DrawList2D` 内で遅延生成・cache し、配置や scene をまたいで共有します。ページ列・容量・ページ数は公開しません。ページ／範囲の公開編集 API はなく、内部の `WithPage` はテスト・計測用の実装です。内容を変更するときは Canvas で新しい `DrawList2D` を記録し、`scene.ReplaceContent(item, replacement)` で置換してください。

```csharp
var canvas = new Canvas2D();
canvas.Begin();
canvas.FillRect(new Rect2D(0, 0, 100, 50), new SRgba<float>(1, 0, 0, 1));
DrawList2D content = canvas.End();

using var scene = new DrawingScene2D();
DrawingNodeId2D group = scene.AddGroup(scene.Root, 0);
DrawingNodeId2D item = scene.Insert(group, 0, content);
scene.SetTransform(group, Matrix3x2.CreateTranslation(20, 10));

PreparedDrawingFrame2D frame;
using (DrawingSceneReadLease2D read = scene.Borrow())
{
    frame = await renderer.PrepareAsync(read, target, cancellationToken);
}
// read の解放後は scene を編集可能。frame の GPU 資源は独立して保護される。
frame.Record(commands);
commands.Finish();
IGraphicsSubmission submitted = device.Queue.Submit([commands]);
frame.AttachSubmission(submitted);
await submitted.WaitAsync(cancellationToken);
commands.Dispose();
frame.Retire();
submitted.Dispose();
frame.Dispose();
```

device、renderer、target、commands の初期化と target の ColorAttachment 状態遷移は省略しています。内容が変われば `ReplaceContent`、親子関係・順序が変われば `Move` を使用します。無効な ID、循環、無効な属性は拒否し、失敗した操作で直前の状態を変更しません。

- 借用中は scene の全編集を拒否します。非同期 Prepare が返るまで借用を解放しないでください。借用解放後の古い CPU メモリーは使用できません。
- 過去の配置が必要な場合だけ `CaptureSnapshot()` を呼びます。通常の編集に、毎回の過去 snapshot 保持を要求しません。
- 木の節は自身の内容を先に描き、次に子を順序通り描きます。自身の描画と子を交互に置く場合は、それぞれを内容を持つ子として配置してください。
- CPU ページと GPU batch は別です。同じ内容ノード内の隣接する互換命令を既存の batch 条件でまとめ、標準矩形の fast path を維持します。ノードをまたいだ batch 統合は行いません。小さなノードへの分割は局所置換を小さくしますが、draw 数が増える場合があります。大きな記録を新しく作って ReplaceContent すると、その内容のページ参照はすべて変わります。group transform/clip の変更では影響する資産を再準備する場合があり、GPU の O(1) 属性更新を保証しません。
- 所有量の観測は毎回最新の共有 owner・page・pool の概算を読み直します。集計辞書のみ再利用し、観測終了時（例外時も）に参照を消去します。辞書配列の最大容量は生存中の cache に残り得ますが、資産がなくなるか renderer を破棄すると解放対象になります。この scratch は `CachedBytes` の資産概算に含まれず、managed heap 全体や実 VRAM の厳密値ではありません。
- renderer の同時 frame と未使用 cache は `DrawingRetentionOptions2D` で制限します。`RetentionStatistics` は renderer が発行した compile/reuse と未使用資産の概算量で、driver 全体の draw/upload/VRAM 計測ではありません。
- 独自 renderer は既存の登録表を通ります。標準 renderer のみが資産再利用へ参加し、独自 renderer の準備呼出しを推測で省略しません。
- texture/view は借用です。内容の再利用を終え、全 GPU 使用が完了するまで生存させてください。

`Retire` は実際の送信結果が Completed、コマンドが Disposed、device が Ready のときだけ資産を返却します。記録しただけでは転送済みになりません。送信を試していないことが確実な場合は、コマンドを破棄して `AbortUnsubmitted()` を使用します。送信の成否が不明、待機を取り消した、device を失った場合は frame を保持し、GPU が完了したものとして破棄・再利用しないでください。未記録の frame は Dispose で返却できます。

返却済み状態は資産ではなく frame ごとの使用権に保持します。cleanup が失敗して古い Retire を再試行しても、後の frame に貸し出した資産を返却し直しません。GPU 完了または未送信が確定した枠の返却と、失敗した資産 cleanup の再試行を分け、失敗した資産は cache 側が保持します。Prepare が返る前に失敗した場合も枠を失わず、次の Prepare または renderer.Dispose で保留 cleanup を再試行します。cleanup が継続して失敗する場合は新規準備より先にその失敗を通知し、使用中 frame と誤って報告しません。Prepare と cleanup の両方が失敗した場合は、両方の例外を AggregateException に保持します。

この直接描画経路は既存 direct renderer と同様に、RenderGraph の layer/effect 命令を受け付けません。対応しない命令は明示的に失敗し、別 shader へ黙って置き換えません。

## pixelの所有範囲の分割

`DrawingCanvas2D.ClipOwnershipRect(rect)`は、通常のアンチエイリアス付き`ClipRect`によるUI境界とは別の矩形を記録します。準備時にtargetのpixel scaleと原点を適用し、変換後のdevice座標における半開領域`[minimum, maximum)`内に中心があるpixelを丸ごと含めます。含まれたpixelは形状・paintのすべてのアンチエイリアス用サンプルを維持するため、隣接する半透明の余白付き描画で、端数位置の継ぎ目に部分clip coverageが重ねて乗算されません。変えるのは所有範囲だけで、カメラ座標や形状は変更しません。

平行移動、軸平行の拡縮、反転は既存の矩形fast pathで処理します。記録、Replay、保持型sceneの変換で加わる回転・せん断にも対応します。共有端点をdevice座標へ変換し、向きを正規化した共有辺のFMA winding判定をpixel中心で評価します。所有したpixelは16サンプルすべてを維持し、所有しないpixelはすべて除外します。所有clipのunionは非対応です。特異変換は空領域になります。Replayと保持型ページの再配置でも所有情報を維持し、構造的なclip cacheは所有範囲とアンチエイリアス形状を区別します。外側のUI境界には通常の`ClipRect`を使用してください。

共有端点を持つ呼出側は `ClipOwnershipRect(Vector2 minimum, Vector2 maximum)` で幅への変換と再加算を避け、端点をそのまま記録できます。矩形 overload と同じ device 中心の所有・変換契約を使います。

## GPU Scanline によるパスの塗りつぶし

標準の `Renderer2D` は、連続するアンチエイリアス付き単色パスの合計が
512 セグメント以上になると、対応する GPU で走査線ごとにカバレッジを計算します。
通常の描画リスト、保持型シーン、`DirectDrawingTileRasterizer2D` に適用されます。
RenderGraph の追加や地図側の設定変更は不要です。

```csharp
using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault())
{
    PathFillMode = DrawingPathFillMode2D.GpuScanline,
};
```

`Auto` が既定です。`GpuScanline` は短いパスにも適用し、`Analytic` は従来の評価方式を使います。
準備後の `PreparedDraw2D.ScanlineBatchCount` と `PreparedDrawingFrame2D.ScanlineBatchCount`
で実際に選択されたバッチ数を確認できます。

描画先は各辺 2048 ピクセル以下、クリップは矩形に対応します。
共有メモリは 16 KiB を使用し、候補の辺が 1 行に 1024 本を超えた場合だけ、その行のマスクを CPU で計算します。
描画順を保つため、画像、グラデーション、ストロークなどをまたいでパスをまとめません。
非対応の入力、GPU の制限、画面タイル分割や段階的なアップロードを伴う準備では従来の方式を使います。
独立して再利用できるバッチごとに 16 MiB の作業バッファを持ち、1 回の準備で新規に確保するのは最大 4 個です。

## GPU Patches による線の描画

標準の `Renderer2D` は、連続する単色の `StrokePath` が合計 512 セグメント以上になると、
線の形状を GPU でマスクに描き、元の順序で色を合成します。パスの塗りとは独立に選択されます。
通常の描画リストと保持型シーンの両方で、準備後の `StrokePatchBatchCount` を確認できます。

- `PathStrokeMode = DrawingPathStrokeMode2D.Auto` が既定です。
- `GpuPatches` は短い線にも適用します。`Records` は従来の描画方式に固定します。
- 描画先は各辺 2048 ピクセル以下で、クリップなし、または矩形クリップに対応します。
  ぼかした輪郭、グラデーション、画面タイル分割、段階的な準備や非対応のデバイスでは従来の方式を使います。

マスクには 8192 × 8192 の R8 テクスチャ（64 MiB）を使います。
同じフレームの線のバッチはこのテクスチャを共有します。別のフレームで同時に書き込まないよう、
保持型シーンでも GPU Patches を含む描画単位はフレームごとに準備します。

## FillPath shape coverage selection

`DrawingCanvas2D.SetPathAntialias(bool)` records an immutable
`DrawingState2D.PathAntialias` snapshot, default true. Save/Restore and fresh Begin
retain/reset it like other state; immediate replay and retained scene transform/
clip rebasing preserve each recorded command's value rather than replacing it
with the caller's current setting. It affects FillPath only, not strokes, mesh
coverage, paint/image filtering, distance-field reconstruction or geometric clips.

Enabled paths keep integrated subpixel shape coverage. Disabled paths evaluate
winding at the physical target pixel center, while paint and clip sampling remain
unchanged. Both nonzero and even-odd rules are retained. The existing native path
mode carries bit0 for fill rule and bit1 for pixel-center shape coverage; fixed
record and generic paint-program shader routes interpret both bits. Typed GPU
record size/layout is unchanged. No new offscreen target, image allocation,
resource ownership or submission lifetime is introduced. This is a path mask
control, not a promise that filtered paints or geometric clip edges become binary.

## Rounded polygon path preparation

PathBuilder2D.AddRoundedPolygon appends a closed quadratic-rounded contour while
preserving input winding. cornerDistance trims along each adjacent edge (not a
circular radius), clamped to half both edge lengths to avoid crossing neighboring
corner cuts. Adjacent duplicate and repeated closing vertices normalize before
construction. Input is bounded to at most65536 vertices; generation checks
cancellation and commits segments only after complete validation/preparation.
No native resources or references to mutable vertex input are retained. Opposite
winding contours can be appended for holes. This is a logical-coordinate path
primitive, not MapLibre meter-distance conversion or an arbitrary polygon offset
/ boolean repair algorithm.

### Bounded soft stroke coverage

`StrokeStyle2D.EdgeSoftness` is a nonnegative logical edge-ramp half-width,
bounded to 65,536 and a finite expanded stroke width. Zero keeps the original
single-mask lowering. Positive values integrate sixteen stroke union masks at
smoothstep-weighted widths before applying paint once. Self-crossings and the
triangles inside a stroke do not create darker overlapping paint. This is a
bounded stepped approximation, not a Gaussian convolution or a blur of a
completed scene. Butt caps retain their tangential cutoff; round/square cap
expansion follows each sampled width.

Both the instruction renderer (shape18) and compact records (shape10) carry
sixteen float descriptors containing numeric payload offset, triangle count and
weight. Compact records remap offsets and include all descriptors and triangle
ranges in fixed-stream admission; no GPU resource ownership changes. Existing
geometry/payload/instruction caps still reject excess preparation. Scissors use
the expanded width, including square caps and miter/round-limit envelopes.
Caller transforms and target DPI scale both the stroke and its softness.

### Bounded polyline-arclength paint

`PaintGraph2D.PolylineGradient` snapshots a finite polyline and a normalized color
line. It accepts2..1025 input vertices and2..256 ordered stops in[0,1]; adjacent
duplicate vertices normalize away. Coordinates have magnitude<=1e12, nonzero
edges have lengths>=0.0001, and individual/total lengths stay<=1e12. Caller
arrays are not retained. Endpoint colors pad outside the stop interval.

The nearest centerline segment determines normalized cumulative logical
arclength. At equal distances the earliest segment wins; corners, self-crossing
features and heavily nonuniform transforms are not a stroke-mesh interpolation
or geodesic metric. Both linear-light premultiplied interpolation and optional
straight-alpha sRGB interpolation reuse existing color-line semantics. Paint
transforms, opacity, clipping and retained drawing compose normally.

Instruction paint19 and compact paint-directory leaf10 carry copied segment
endpoints/cumulative metrics and stop data. The96-byte draw ABI is unchanged;
compact admission/copying accounts for both ranges and remaps their offsets.
No GPU resource borrowing or asynchronous ownership is introduced.

#### Original source-fraction transfer

The `PolylineGradient(points, sourceProgress, stops, ...)` overload snapshots
explicit fractions for each vertex. Fractions must match the point count, be
strictly increasing in[0,1] and remain distinct after float conversion; adjacent
geometry duplicates reject rather than silently dropping their fraction.
Nonuniform per-edge fractions and clipped subranges are preserved, never
renormalized to local0..1. Existing geometry/stop caps still apply.

The existing metric vector's spare channels carry each edge's original fraction
start/delta. A descriptor flag selects these channels in both shader backends;
compact relocation preserves it. No ABI or resource-count increase is needed.
Nearest-centerline projection still determines the edge and interpolation
parameter, so join/self-intersection and extreme-precision restrictions remain.

Affine ownership masks share existing preparation limits: 4096 captured clip elements, 65536 aggregate edges (four per affine owner), 1048576 mask pixels and 268435456 conservative sample-edge work. The existing clip cache and vector payload limits also apply. Oversized masks fail before allocation; no shader or GPU payload ABI is added. Outer antialiased clip samples remain independent of the hard ownership decision.

`SetPreparationGroup(identity, logicalToView)`は、後続の命令へ準備単位と座標系のヒントを付けます。`Save`と`Restore`で保存・復元され、通常の描画結果には影響しません。記録中に非nullの識別子を設定してから`DeferPreparationGroup()`を呼ぶと、未完成の単位を空の参照として記録できます。対応する逐次準備レンダラーだけが旧結果の保持へ利用します。通常のレンダラーでは保留マーカーは描画しません。実験用GPU走査線の適用範囲は[逐次準備の記録](../../../docs/performance/drawing2d-progressive-preparation.md)を参照してください。

## 汎用の画面タイルとローカル準備

`Renderer2D.Tiling`で描画先を物理pixelのタイルへ分割できます。命令順・sample格子・塗り規則を保ち、標準record rendererは一つのpageのrender pass内でscissorを切り替えます。タイルごとのRendererや描画済み画像は作りません。大きい共通の描画rangeはタイル間で共有し、planの予算を超えたpageや外部rendererは通常描画へ戻します。

`RequestPreparation`は画面外も含む不変contentのCPU解析を共有し、`AdvancePreparationAsync`はdeviceへ提出せずに準備を進めます。`PrecomputedDrawingContent2D`を渡すoverloadでは既存解析を取り込めます。同じcontentの移動・複製はsceneの配置とframeの`ViewTransform`で表現し、カメラ移動だけで全nodeを変更する必要はありません。

```csharp
// device、content、targetと入口barrierはホストで用意する。
using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault())
{
    Tiling = new() { TileSizePixels = 256 },
};
using var scene = new DrawingScene2D();
DrawingNodeId2D node = scene.Insert(scene.Root, 0, content);
using var request = renderer.RequestPreparation(content, new());
await renderer.AdvancePreparationAsync(2);
scene.SetTransform(node, Matrix3x2.CreateTranslation(12.125f, 8.375f));

using var snapshot = scene.CaptureSnapshot();
using var frame = await renderer.PrepareAsync(snapshot, target, new DrawingFrameOptions2D
{
    Availability = DrawingFrameAvailability2D.Progressive,
    PreparationBudgetMilliseconds = 2,
    MaximumUploadBytes = 4 * 1024 * 1024,
});
using var commands = device.CreateCommandBuffer(new());
frame.Record(commands);
commands.Finish();
using var submission = device.Queue.Submit([commands]);
frame.AttachSubmission(submission);
await submission.WaitAsync();
commands.Dispose();
frame.Retire();
```

`PreparationProgress`はCPUの準備と転送の待機・失敗を、`TileStatistics`は画面の完全／未完成を報告します。未完成の単位がある間は部分表示です。既存のPrepare overloadと`Availability = Complete`は、現在の描画に必要な準備を完了して返します。

GPU転送は0または256byte以上の予算で分割でき、GPU完了が確認されたcopyだけを次frameへ引き継ぎます。`AbortUnsubmitted`は未提出の進捗を戻します。確認済みの不変payloadは共有し、一致する先頭部分はdevice内copyで再利用します。`SharedNumericPayloadHits`と`ReusedNumericUploadBytes`はこの再利用の選択を数えます。

CPU時間予算は協調的な解析sliceの目標です。大きい一つのpathやframe固有のmetadata作成には停止が残る場合があります。`PreferredLocalTileSize`はヒントで、標準実装は既存のローカル索引を使用します。`ReprojectPrevious`を許可しても、この実装は現在の座標で正確に評価し、近似表示数は0です。レイヤー・filterは従来のRenderGraph側で扱います。

座標、品質、所有権、予算の契約は[詳細設計](../../../docs/design/drawing2d-tiling-and-prepared-content.md)、確認範囲は[汎用タイルの検証](../../../docs/performance/drawing2d-generic-tiles.md)を参照してください。

## 画像を保持する仮想viewport

`DrawingVirtualViewport2D<TKey,TMetadata>`は不変sceneのCPU準備と非同期画像制作を調停します。
`DirectDrawingTileRasterizer2D`は`Renderer2D`だけで画像を作り、RenderGraphやPipelinesに依存しません。
完成画像cache、制作中reservation、退避frameのpinを`DrawingImageBudget2D`で合算します。
配置の変更と内容revisionを分離し、panだけでは画像を作り直しません。

UIは`UiVirtualImageLayer`で可視需要・配置・owner通知を接続します。入力可能なUI要素を
一律に画像化する仕組みではありません。任意threadの完了通知はdispatcherでownerへqueueします。
frameのpinは提出通知ではなくGPUの読み取り完了後に返します。
API、停止順序、失敗時の隔離、対応する描画条件は
[画像仮想化契約](../../../docs/design/virtual-scroll-content-cache.md#drawing2dとuiの画像仮想化契約)を参照してください。
