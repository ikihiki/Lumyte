# ADR-GRAPHICS-0083: 文字側がMTSDFを所有し、2Dは64bit ID付き描画パックを保持する

- 状態: 採用
- 日付: 2026-12-11
- 基準コミット: `6aaa8c8b`
- 変更関係: 独立した追加
- 継続する判断: [GRAPHICS-0082の部品選択](GRAPHICS-0082-interchangeable-scanline-renderer.md#決定)、[GRAPHICS-0081の実行と資産所有](GRAPHICS-0081-drawing2d-pipeline-session.md#決定)

## 背景

文字の共有資産と配置を分離し、移動で形状の準備を繰り返さない構成が必要である。文字固有のglyphやatlas管理を2Dへ持ち込むと、通常の画像やpathの準備と所有契約が重複する。文字側がGPU資産を所有したまま、2Dの描画準備を共有できる境界を設ける。

基準コードの[DistanceField2D](https://github.com/ikihiki/Lumyte/blob/6aaa8c8b/src/Graphics/Lumyte.Graphics.Drawing2D/Model/DistanceField2D.cs)は外部のtexture viewとsamplerを借用する。[DrawingCanvas2D.DrawDistanceField](https://github.com/ikihiki/Lumyte/blob/6aaa8c8b/src/Graphics/Lumyte.Graphics.Drawing2D/Model/DrawingCanvas2D.cs)は画像と配置を記録し、[PrecomputedDrawingContent2D](https://github.com/ikihiki/Lumyte/blob/6aaa8c8b/src/Graphics/Lumyte.Graphics.Drawing2D/Model/PrecomputedDrawingContent2D.cs)はCPU解析を保持する。この境界を使い、文字に限定しない共有単位を追加する。

## 決定

font、glyph、MTSDF生成、atlas所有、pathへ切り替える品質判断を文字描画システムへ置く。2Dは通常の距離場画像・fill・stroke等の命令列を、不変の描画パックとして64bit IDで参照する。2Dへglyph IDやfont情報を渡さず、同じcache機構をアイコン等にも適用する。

公開APIは以下の通常命令と汎用resource leaseの契約とする。

### 利用者の変更前・変更後

基準コードでは、外部MTSDFの命令を文字列ごとに記録する。以下のfield、矩形、paintは呼び出し側が用意する。

```csharp
canvas.Begin();
canvas.Translate(position);
canvas.DrawDistanceField(field, source, planeBounds, paint);
DrawList2D content = canvas.End();
```

変更後は小命令列を登録し、配置だけを変えて参照する。`resources`は文字側のatlas領域とtexture/view/samplerを保持するlease sourceとする。領域のGPU転送は完了済みとする。

```csharp
using var packets = new DrawingPacketStore2D();
canvas.Begin();
canvas.DrawDistanceField(field, source, planeBounds, paint);
DrawingPacketId2D id = packets.Create(canvas.End(), resources);

canvas.Begin();
canvas.Translate(position);
canvas.DrawPacket(packets, id);
DrawList2D content = canvas.End();
// Sceneへ登録して保持し、移動ではSceneのtransformを更新する。
// Sceneとcacheの退役・GPU完了後に外部leaseを解放する。
```

### IDとcache

IDは一つの`ulong`とし、0を無効値にする。storeがprocess内で一意な単調増加値を発行する。値を再利用せず、上限では登録を失敗させる。glyph ID、内容hash、native pointerとして扱わない。

一つのIDの命令・子参照・画像領域は変更不能とする。内容やatlas bindingを変える場合は新IDを発行する。同じ内容の再登録は別IDとし、利用側のcacheで既存IDを再利用する。2Dのcacheにはdevice世代や描画部品等のvariant条件も含める。

パックは登録済みの子だけを参照し、後から参照先を変更しない。これにより登録順のDAGになる。painter順、transform、clip、layerの意味は通常命令列と同じとし、一パックを一draw callへ固定しない。GPUが公開IDを直接resource indexとして使う契約は設けない。

### 所有と退役

storeは登録時に外部leaseを取得する。Scene、親パック、準備cache、submissionが保持する間はleaseを解放しない。外部所有者は保護された領域とpaddingを変更・再利用しない。未admitのCPU命令列だけではnative資産をpinしない。

`Release`と`Dispose`は新規参照を閉じ、store所有を外す。すでに保持するSceneや親パックは描画を継続でき、その保持元からのadmissionも許可する。保持元がなくなったcacheを退役させ、実行完了後に外部leaseを解放する。storeを閉じる操作自体はGPUを同期的に待たない。

device非依存の不変解析はstoreの定義とともに保持する。Rendererのvariant解析とGPU資産は同じ保持単位で予約・退役し、GPU streamの物理保存先はRenderer内の共通ページとする。外部MTSDFの物理容量は文字側で計上し、2Dへ重複計上しない。

### 共通コマンド保存とフレーム参照列

可視集合や描画順に応じて命令列を結合した別のbatch定義を作らない。Sceneの不変内容と描画条件に対する準備結果を共通GPUページ内の範囲へ格納し、フレームはその範囲とtransform・viewport clipを描画順に参照する。パンや順序変更だけでは内容を再解析・再転送しない。利用側の公開APIは変更しない。

```text
保持Sceneの内容 → variant解析 → 共通ページの範囲
フレームの可視順 → 範囲参照 + transform + viewport clip
```

ページは既存領域を移動せず追加する。保持元の削除・内容変更時に解析とGPU範囲を同時に退役させ、完了済みの範囲を空き領域へ戻す。転送元ページも共用する。ページの未使用部分にある古い参照は消去せず、登録する論理範囲だけを検証・描画する。ページ全体の同期では、更新領域と未更新領域の過去アクセスを覆う。

初回実装の共通ページ経路は、viewportへ配置でき、解析結果が軽量距離場画像のpageとなる通常2D命令を対象とする。複雑なclip・paint、path、配置条件を満たさない内容はBuilderで選んだ図形部品へ渡す。画像のbindingは準備結果の寿命中保持し、文字側のtexture所有を変更しない。最終pixel cacheはこの上の表示用cacheであり、その可視集合の変更でパケットのGPU範囲を交換しない。

### MTSDF資産の16バイトkey

輪郭供給元はprocess内で一意な単調増加の内部IDを持つ。0を無効とし、IDを再利用しない。別の供給元instanceを内容hashやobjectの独自equalsで混同しない。IDは永続化せず、公開APIへ追加しない。

資産keyは参照を含まない16バイトのreadonly構造体とする。`ulong`の供給元ID、`uint`のUnicode範囲先頭、`ushort`の解像度コード、`ushort`の距離範囲コードを格納する。blockサイズ・device・生成仕様は描画context内で固定し、同一contextの辞書で使う。

解像度コードは2倍刻みの整数指数を表す。生成scaleを`(33/32) × 2^指数`とし、要求密度以上となる最小段階を選ぶ。理想的な倍率の境界付近に3.125%の余裕を設け、回転行列の丸めだけで別段階へ移らないようにする。

距離範囲はquarter-texel単位の最近傍整数へ量子化し、生成にはその区分の上端`(コード + 0.5) / 4`を使う。例えば要求8 texelはコード32、生成8.125 texelとなる。検索だけを丸めず、格納・生成・cell寸法確認で同じ復元値を使う。数値やコードで表現できない要求は既存path表現へ渡す。

### Unicode範囲単位のMTSDF

MTSDFは既定32個の連続したUnicode scalarを一つの生成・転送・GPUテクスチャ・退役の単位とする。文字ごとの空き領域allocatorを設けず、範囲内のscalar indexと固定セル寸法から参照位置を計算する。未対応文字のセルも予約し、後から詰め直さない。小描画パックはこの範囲テクスチャを参照し、テクスチャを文字単位で確保しない。

font snapshotから範囲のcanonicalな輪郭を取得する。NFCと合字の互換分解、任意合字featureの抑制をplain textの明示オプションとし、編集offsetとstyled rangeは書き換えない。単一scalarと対応しない必須合字や文脈依存形は、元のshaping結果をpathで送る。

### 文字から通常命令への変換

通常はMTSDFとし、表現不能な形状や品質を満たせない大きい文字はpathで送る。画面倍率、必要texel密度、距離範囲、容量で判断し、固定のfontサイズだけで決めない。境界には余裕を持たせ、zoomで方式を往復させない。

通常の非同期取得では、初出文字の生成要求を保持し、文字列全体のMTSDF転送完了まで命令列を公開しない。表現不能な文字と容量で生成できない文字だけは恒久的なpath表現として完了できる。互換用の`GetDrawing`は準備中もpath版を返すが、Mapはこの互換経路を使用しない。2DはpathをBuilderで選択した図形部品へ送る。halo全体を先に、fill全体を後に並べ、画像とpathの混在でも順序を維持する。

2Dは通常の距離場命令の構造から軽量pipelineを選ぶ。文字所有atlasの内部識別やglyph情報を必要としない。色glyphは通常の色画像やpaintで表現する。

### 明示的な事前準備と取得

Textの要求・CPU生成・GPU転送・通常命令の取得を分ける。同時生成数の上限を超えるUnicode範囲も、contextの件数とCPU容量の範囲でFIFOへ保持する。生成中のピーク容量を予約し、CPU画像の転送と解放によって次の要求を開始する。予算上実行不能な要求はpath表現で終了し、永久待機にしない。

```csharp
text.Prepare(run, physicalScale, style);
await text.AdvanceAsync(token); // フレーム間に生成結果を回収し、上限付きで転送する。
if (text.TryGetDrawing(run, out DrawList2D? drawing, physicalScale, style))
{
    viewport.ReplaceContent(node, drawing, bounds);
}
// 非対話用途は上記の進行も含めて待機できる。
DrawList2D complete = await text.GetDrawingAsync(run, physicalScale, style, token);
```

`Prepare`は生成を要求するがGPU転送を行わない。`TryGetDrawing`は新しい生成や転送を開始せず、必要な範囲が一つでも未準備ならfalseとnullを返す。trueではhaloとfillを含む文字列全体の通常命令を返し、必要なら恒久pathを混在させる。`GetDrawingAsync`は事前要求・生成結果回収・転送を進めて同じ結果を返す。

contextの操作はawaitをまたいでも直列にする。`GetDrawingAsync`を待機中に別の操作を呼ばない。呼び出し元の取消はその待機だけを中断し、共有する範囲の生成は残す。SceneやRendererへ登録した命令の寿命は既存leaseに従う。非同期取得を完了・取消してからcontextを解放する。

```csharp
public void Prepare(GlyphRun2D run, float physicalScale = 1,
    GlyphRunStyle2D? style = null);
public bool TryGetDrawing(GlyphRun2D run, out DrawList2D? drawing,
    float physicalScale = 1, GlyphRunStyle2D? style = null);
public ValueTask<DrawList2D> GetDrawingAsync(GlyphRun2D run,
    float physicalScale = 1, GlyphRunStyle2D? style = null,
    CancellationToken cancellationToken = default);
```

### 公開API差分

以下は実装した主要宣言である。既存のCanvas命令と距離場descriptorは再利用する。

```csharp
namespace Lumyte.Graphics.Drawing2D
{
    public readonly record struct DrawingPacketId2D(ulong Value);
    public interface IDrawingResourceLeaseSource2D { IDisposable Retain(); }

    public sealed class DrawingPacketStore2D : IDisposable
    {
        public DrawingPacketStore2D();
        public DrawingPacketId2D Create(
            DrawList2D content, IDrawingResourceLeaseSource2D? resources = null);
        public void Release(DrawingPacketId2D id);
        public void Dispose();
    }

    public enum DistanceFieldBoundary2D { MultiChannel, TrueDistance }
    public sealed record DistanceFieldDrawOptions2D
    {
        public DistanceFieldBoundary2D Boundary { get; init; }
        public float OutsetTexels { get; init; }
        public IGraphicsSampler? Sampler { get; init; }
        public bool ImmutableContent { get; init; }
    }

    public abstract partial class DrawingCanvas2D
    {
        public void DrawPacket(DrawingPacketStore2D store, DrawingPacketId2D id);
    }

    public sealed class PaintGraph2D
    {
        public static PaintGraph2D DistanceField(
            ImagePattern2D pattern, float distanceRange, PaintGraph2D paint,
            DistanceFieldMode2D mode, DistanceFieldDrawOptions2D options);
    }
}
```

`Create`は子参照とleaseを検証し、失敗時は取得分を解放する。無効・別store・退役済みIDは`ArgumentException`、閉じたstoreは`ObjectDisposedException`とする。異なるdeviceの画像はadmission時に拒否する。登録と参照計数は同期し、Canvas／Sceneのthread契約は維持する。

距離場の通常描画は`MultiChannel`、offsetは0とする。`TrueDistance`はMTSDFのAまたはSDFを使い、MSDFでは拒否する。`OutsetTexels`は有限な符号付きtexel距離で、正値が外向き拡張となる。十分な距離範囲とpaddingは文字側が用意する。既存overloadは維持し、haloだけに次を指定する。

```csharp
PaintGraph2D halo = PaintGraph2D.DistanceField(pattern, distanceRange, haloPaint,
    DistanceFieldMode2D.Mtsdf,
    new() { Boundary = DistanceFieldBoundary2D.TrueDistance, OutsetTexels = radius });
canvas.FillRect(planeBounds, halo);
```

### 検証条件

IDの準備共有、無効参照、入れ子、Scene保持中のstore閉鎖、実行中退役、device再生成を検証する。純粋な距離場命令のpan・並べ替え・画面外からの復帰で、解析回数と共通ページ数が増えないことを確認する。削除後の追加では空き範囲を再利用する。path混在と初出範囲は再準備が残るため、検証対象を区別する。halo、透明度、clip、layer、path混在は参照描画と比較する。パック数とdraw call数を別々に測り、本判断だけで60fpsを保証しない。

## 検討した代替案

| 案 | 利点 | 扱い |
| --- | --- | --- |
| 2Dがglyphとatlasを所有 | Renderer内で準備を統合できる | 文字固有の責務を2Dへ持ち込むため採用しない |
| 文字列全体を一枚の画像にする | 合成が単純 | glyph共有と道路沿い再配置に不利なため基本経路にしない |
| 内容hashをIDにする | 自動重複排除が可能 | 衝突判定と内容検査を避け、一意な登録IDを使う |
| texture viewだけを借用 | APIが小さい | slotとin-flightの寿命を保証するleaseを統合経路に追加する |

## 結果と影響

文字側がMTSDF品質と容量を管理し、2Dは汎用命令の共有と描画準備に専念できる。pathへの切替も通常命令として扱える。代わりに、外部leaseとパック・cache・submissionの参照を一貫して管理する必要がある。

一意なIDだけで準備不要になるわけではなく、初回の命令解析やbinding準備は残る。共通ページ化だけではdraw callは減らないため、描画順を維持する範囲結合やdraw callの削減は別に検証する。外部画像の内容不変を明示しない限り、最終pixel cacheは適用しない。
