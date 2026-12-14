# Lumyte.Graphics.Text

文字組みエンジンから受け取ったベクター文字を、既存の2D描画へ接続する共通パッケージです。
不変な`TextLayout2D`、輪郭・カラーpaintの描画、MSDF/MTSDF生成とatlasの所有権を提供します。
外部のフォント読込・文字組みAPIを公開境界へ出しません。

文字組みには[Parley実装](../Lumyte.Graphics.Text.Parley/README.md)を使います。
フォントの読込・シェーピング・双方向処理・折り返しの対応範囲は、その公開APIで確認できます。

## レイアウトと描画

`TextLayout2D`は配置済みの輪郭とpaintを保持するCPU snapshotです。
レイアウトエンジンやフォントを解放した後も使え、同じsnapshotを複数回・複数のcanvasへ記録できます。

```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;

// layoutはParley等の文字組みエンジンが作ったTextLayout2D。
var canvas = new Canvas2D();
canvas.Begin();
canvas.DrawText(layout, new Vector2(20, 30));
DrawList2D list = canvas.End();
// 通常のRenderer2D.PrepareAsync → Record → Submitへ渡します。
```

`DrawText`はBeginとEndの間で呼び、呼び出し前後のcanvasの変換とclipを維持します。
originはレイアウト全体の平行移動です。paintも同じ座標で動くため、gradientは文字ごとに伸縮しません。
`RenderTarget2D.PixelScale`は、通常の2D描画と同じ論理座標から物理pixelへの倍率です。

独自の文字組みエンジンは、次のfactoryで共通snapshotを作れます。

```csharp
TextLayout2D layout = TextLayout2D.FromDrawings(
    text, inkBounds, advanceBounds, lineCount, drawings);
```

`text`と`drawings`はnullを受け付けず、drawing要素にもnullを含められません。
矩形の成分はfinite、幅・高さとlineCountは非負を要求します。
factoryはdrawingの列をコピーし、作成後の列の変更がsnapshotへ影響しないようにします。
各pathとpaintはDrawing2Dの不変なmodelを参照します。

- `Text`は元のUnicode文字列です。
- `Bounds`は輪郭の制御点・装飾・カラーpaintを含む保守的な描画矩形です。
- `AdvanceBounds`は空白等も含む組版上の矩形、`LineCount`は行数です。
- `Geometry`は通常輪郭の`TextGeometry2D`だけを列挙します。
- `Drawings`は通常輪郭と`TextPaintGeometry2D`を統合したpainter orderです。

通常輪郭は`FillPath`、COLR等のカラーpaintは有限なboundsへの`FillRect`へ展開します。
カラーpaintは既存のgradient・clip・transform・compositeをGPUで直接評価し、
文字全体のbitmap化やカラーtextureのuploadを必須にしません。
画像patternのpaintを渡す場合は、通常のDrawing2Dと同様に参照したtextureをGPU完了まで保持してください。

## MSDF/MTSDF描画

輪郭を直接描く経路に加え、SeasonMSDF 0.2.0のmanagedな生成器で距離場を作れます。
MSDFはRGBの異なるedge channelとmedianを使い、拡大時に鋭い角を保ちます。
MTSDFはさらにalphaへtrue signed distanceを保持し、縮小時にはその距離も使います。
MTSDFのalphaは透明度ではありません。生成時の解像度とDistanceRangeを選び、
同じownerを複数のフレームやcanvasで再使用します。

```csharp
using var distanceText = await DistanceFieldText2D.CreateAsync(
    device, layout, pixelsPerUnit: 1, distanceRange: 8,
    mode: DistanceFieldMode2D.Mtsdf);

canvas.Begin();
distanceText.Draw(canvas, new Vector2(20, 30));
DrawList2D distanceList = canvas.End();
using PreparedDraw2D prepared = await renderer.PrepareAsync(distanceList, target);
using (IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new()))
{
    distanceText.RecordUpload(commands); // ownerにつき一度だけ。submitはしません。
    prepared.Record(commands);
    commands.Finish();
    using IGraphicsSubmission submission = device.Queue.Submit([commands]);
    await submission.WaitAsync();
}
// 同じatlasを再使用するときはRecordUploadを繰り返さず、Drawから記録します。
// 全upload/drawのGPU完了後にprepared・distanceTextを解放します。
```

`CreateAsync`は輪郭ごとの距離場をRgba8Unorm atlasへpackし、upload用bufferを準備します。
COLR v1を含むlayoutでは、カラーpaint graphをそのまま保持し、
通常輪郭の距離場とDrawingsの順序で描画します。カラーpaintを距離場へ符号化しません。
`RecordUpload`はcopyとSampledへのbarrierを記録します。uploadを別のcommand bufferへ記録する場合も、
後続のdrawがatlasをsampleする前に完了・可視化される順序を利用側が保証します。
自動submit、GPU wait、フォント全体を保持する永続glyph cacheはありません。
ownerの`View`は距離場atlasの借用参照です。atlasとupload stagingのownerをGPU完了まで維持します。

CPUのpixelデータだけが必要な場合は、次のAPIを使います。

```csharp
DistanceFieldImage2D image = DistanceFieldGenerator2D.Generate(
    outlinePath, pixelsPerUnit: 1, distanceRange: 8,
    mode: DistanceFieldMode2D.Mtsdf);
// Pixels: 先頭行が上のRGBA8線形データ。
// PlaneBounds: paddingを含む配置矩形。DistanceRange: source texel単位の距離の総幅。
```

例えばDistanceRange=8は、輪郭を0.5としておよそ-4～+4 texelの距離を符号化します。
0.5より大きい値が内側です。paddingは`ceil(DistanceRange / 2) + 1` texelです。
生成器は線・二次曲線・三次曲線を保持し、InkTrap edge coloring、overlap対応、error correctionと
NonZeroの符号補正を行います。open contourは閉じ、空の輪郭は外側を表す1×1画像になります。
入力輪郭は4096 segment、出力は4,194,304 pixelまで、単辺は`maximumDimension`以下です。
`maximumDimension`は1～4096、既定2048で、超過はNotSupportedExceptionになります。
生成は同期処理で、独立した呼び出しの間で変更可能な状態を共有しません。

独自atlasはDrawing2Dの`PaintGraph2D.DistanceField`へ接続できます。
sourceはRgba8UnormかRgba16Floatを使い、sRGB形式は指定できません。
sourceの整数texel矩形とPatternToLocalで配置し、glyphのplane boundsへFillRectします。
色やgradientはchild paintで指定するため、輪郭描画と同じpaint・変換・clipを使えます。

SeasonMSDFはMITライセンスです。[依存の出典とライセンス](DistanceFields/THIRD-PARTY-NOTICES.md)を参照してください。

## 制約と依存

この共通パッケージはmarkup parserやhit test、caret・selectionを定義しません。
そのような機能やフォント形式の対応は、文字組みアダプターの公開APIで確認してください。
大量の文字を描く場合は、輪郭の直接描画と距離場atlasの生成・転送・描画の負荷を測定してください。
距離場atlasはsnapshot単位で再使用でき、フォント全体の永続cacheや自動退避は行いません。

MSDF/MTSDF生成の依存はMITライセンスのSeasonMSDF 0.2.0です。
Drawing2Dのpaint model・shaderの深さ、命令数、geometry budgetは文字にも適用されます。
COLR v1向けの全28合成とgradientの境界条件は[Drawing2D](../Lumyte.Graphics.Drawing2D/README.md)を参照してください。

設計・対応範囲は[GRAPHICS-0024](../../../docs/adr/graphics/GRAPHICS-0024-text-rendering.md)を参照してください。

## 文字所有MTSDFと通常2D命令

`TextDrawingContext2D`がMTSDF生成・atlas・GPU転送を所有します。
`AdvanceAsync`は完了した生成jobだけを取り込み、上限内の画像領域をまとめて1回の送信で転送します。
転送元はGPU完了後に再利用します。`UploadedBytes`は画素の合計、`StagingBytes`は行・領域の整列を含む転送元の確保量です。
`GetDrawing`は`GlyphRun2D`から画像またはpathの通常命令パックを返します。
glyphはこのTextパッケージの入力であり、2D Rendererには渡しません。

2D側は`DrawingPacketStore2D`の64bit IDと不変命令を保持します。
`DrawingPipelineComponents2D.PreparedContent`をBuilderで選ぶと、通常の距離場画像を軽量pipelineと保持batchで描画します。
大文字・距離場で表現できない入力は、通常のpathとしてBuilderの図形部品で描きます。
互換用`GetDrawing`は未準備文字も一時pathで返します。対話表示には次の非同期準備を使います。

同じcontextの操作は直列に行い、Scene／Rendererの実行と並行して変更しません。
資源leaseが存続する間はatlasの領域とpaddingを再利用しません。
生成・画像容量の上限に達した場合はpathで表示し、先行画像を破壊しません。

詳細は[全体設計](../../../docs/design/mtsdf-text-rendering.md)を参照してください。

MTSDFは既定32個の連続したUnicode scalarを範囲単位で生成し、複数の範囲を同じ物理テクスチャに配置します。
`AtlasPageSize`（既定1024）とデバイス上限・残り予算に合わせてページを確保し、大きい範囲は単独の画像にします。
`Statistics.Pages`は使用中の物理テクスチャ数です。各ページは同じsamplerを共有します。
公開済みの範囲は移動せず、予算内に新しい範囲が収まらない場合はpathで描画します。
被覆画像は塗りと縁の2チャンネルをRG8に格納し、RG8の転送に非対応のデバイスはRGBA8を使います。MTSDFはRGBA8のままです。
各文字の参照位置は固定セルとscalar indexから計算し、文字ごとのslotは割り当てません。
合字の正規化ができないshaping結果や大きい文字はpathにします。
Parleyのplain textでは`NormalizeForMtsdf`でNFC・合字互換分解・任意合字抑制を有効にできます。
編集offsetやstyled rangeを持つ入力は、この正規化の対象にしません。

### 非同期準備

```csharp
text.Prepare(run, physicalScale, style); // 範囲要求を保持。同時生成上限を超えても失わない。
await text.AdvanceAsync(token); // フレーム間に結果回収と容量上限付きGPU転送。
if (text.TryGetDrawing(run, out DrawList2D? ready, physicalScale, style))
{
    viewport.ReplaceContent(node, ready, bounds);
}
// 待機できる用途では、準備の進行も含めて取得できる。
DrawList2D complete = await text.GetDrawingAsync(run, physicalScale, style, token);
```

`TryGetDrawing` と `GetDrawingAsync` の戻り値は借用です。次に同じコンテキストで命令を作成・公開する前に Scene に登録してください。後から登録する場合は `AcquireDrawingAsync`、準備済みのものだけを保持する場合は `TryAcquireDrawing` を使います。固定・可変サイズのスタイルが返す `PreparedText2D` には `Retain()` があります。

```csharp
using TextDrawingLease2D lease = await text.AcquireDrawingAsync(run, physicalScale, style, token);
await text.AdvanceAsync(token);
viewport.ReplaceContent(node, lease.Content, bounds);
```

Scene は登録時に自身の参照を確保するので、登録後に呼び出し側のリースを解放できます。

タイルやリスト行ごとに待機と取り消しを分ける場合、同じコンテキストでバッチを作成できます。

```csharp
using TextDrawingBatch2D batch = text.BeginPreparationBatch();
foreach (GlyphRun2D item in runs)
{
    TextDrawingAdmission2D status = batch.Prepare(item, physicalScale, style);
    if (status == TextDrawingAdmission2D.QueueFull)
    {
        break;
    }
}

await batch.CompleteAsync(token);
```

`Ready` は公開済み、`Queued` は既存の要求との共有を含む受付済み、`QueueFull` は空き待ちです。`CompleteAsync` が待つのはそのバッチで受け付けた要求だけです。取り消しやバッチの破棄で、ほかの利用者がいない未公開の要求を取り下げます。Unicode 範囲の生成や転送とその上限は引き続き共有します。

`MaxRecordings` は待ち行列と公開済みキャッシュそれぞれの上限です。満杯で受け付けられなかった要求や、古い順に退避された命令は `TryGetDrawing` が失敗したときに `GetDrawingAsync` で再要求できます。コンテキスト全体の要求を一括で待つ場合は `await text.CompletePendingDrawingsAsync(token)` を使います。この待機を取り消してもキューは保持されます。

Try取得は生成やGPU転送を始めず、一つでも範囲が未準備ならfalseを返します。
表現不能・容量不足による恒久pathは準備完了に含めます。
GetDrawingAsyncの取消は待機を止め、共有範囲の生成は保持します。
同じcontextへ別の操作を並行発行せず、await完了・取消後に次の操作を行ってください。

SceneのViewportは`QueueContent(node, task, bounds)`で旧内容を保持し、
`PublishPreparedContent()`で完成済みの通常命令列だけを採用できます。
Mapは初回にアイコンを表示し、ズーム中は必要な資産が揃うまで以前の地図を拡大・縮小します。
