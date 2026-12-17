# グラデーションを作る（LinearGradient・RadialGradient）

`PaintGraph2D` で位置に応じて色が変わる塗りを作ります。夕焼けの空には直線に沿って色が変わる塗りを、光のにじみには中心から広がる塗りを使えます。

## Playground

`midpoint` で黄色の位置、`opacity` で塗り全体の不透明度を変えます。下半分の青い帯が透ける様子を確認してください。`radial` またはプレビューのクリックで線形と放射状を切り替え、`extend` で両端の色の外側を比べます。

<!-- lumyte:example id=gradients kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

float midpoint = 0.45f;
float opacity = 0.9f;
ExtendMode2D extend = ExtendMode2D.Reflect;
bool radial = false;

void Draw(Canvas2D canvas)
{
    canvas.FillRect(new Rect2D(0, 0, 320, 180), new SRgba<float>(0.05f, 0.12f, 0.2f, 1));
    canvas.FillRect(new Rect2D(16, 90, 288, 64), new SRgba<float>(0.3f, 0.4f, 0.6f, 1));
    ColorStop2D[] stops = [
        new(0, new SRgba<float>(1, 0.26f, 0.4f, 1)),
        new(midpoint, new SRgba<float>(1, 0.86f, 0.37f, 1)),
        new(1, new SRgba<float>(0.34f, 0.16f, 0.86f, 1))
    ];
    var paint = radial
        ? PaintGraph2D.RadialGradient(new Vector2(160, 90), 70, stops, extend)
        : PaintGraph2D.LinearGradient(new Vector2(80, 90), new Vector2(240, 90), stops, extend);
    canvas.FillRoundedRect(new Rect2D(16, 26, 288, 128), 20, PaintGraph2D.Opacity(opacity, paint));
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(new Vector2(midpoint, opacity), SRgba<float>.Orange, revision),
    click: () => { radial = !radial; revision++; },
    caption: () => $"{(radial ? "放射状" : "線形")} ・ 不透明度 {opacity:P0}");
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count != 3) throw new InvalidOperationException("Linear gradient");
example.Click();
if (example.Caption?.StartsWith("放射状", StringComparison.Ordinal) != true || example.Record().Count != 3) throw new InvalidOperationException("Radial gradient");
```

## 色と位置を組にする（ColorStop2D）

`ColorStop2D(Offset, Color)` で「この位置ではこの色」と指定します。`Offset` の小さい順に並べると、隣り合う色の間が補間されます。同じ位置に二つの色を置けば、そこで色を急に切り替えられます。

見本の赤・黄・紫の位置は 0、`midpoint`、1 です。`midpoint` を動かしても両端の色や位置は変わりません。

## 直線に沿って変える（LinearGradient）

`PaintGraph2D.LinearGradient(start, end, stops, extend)` では、異なる 2 点 `start` と `end` で色の変化する向きと距離を決めます。上下に変化させるなら 2 点の X をそろえます。

見本では 0 が X = 80、1 が X = 240 です。`midpoint` を 0.25 にすると、黄色は矩形の左端から 25% ではなく、グラデーションの始点から 40 進んだ X = 120 に来ます。

## 中心から広げる（RadialGradient）

`PaintGraph2D.RadialGradient(center, radius, stops, extend)` は中心が 0、半径の位置が 1 です。この形式の `radius` は 0 より大きい有限値です。見本の半径は 70 なので、`midpoint` が 0.5 なら中心から距離 35 の円周が黄色になります。

## 端の外まで塗る（ExtendMode2D）

- `Pad`（既定）：最初と最後の色をそれぞれ外側まで保ちます。
- `Repeat`：終点の直後で始点に戻ります。両端が違う色なら境目が見えます。
- `Reflect`：終点から逆順にたどります。折り返しても色が連続します。

## 下地を透かす（Opacity）

`PaintGraph2D.Opacity(opacity, paint)` は塗り全体の不透明度に 0〜1 を掛けます。0 なら青い帯だけが背景に残り、1 なら元の塗りと同じです。端だけを透かしたいときは、代わりにその位置の色のアルファを下げます。

ここまでで作ったのは塗りの指定です。見本では [FillRoundedRect](rounded-rect.md) に渡して角丸の範囲に描きます。同じ塗りを [FillCircle](paint.md) に渡しても、色の中心や半径は自動で円に合わせ直されません。

次へ：[複数の塗りを合成する](layers.md) ／ [座標変換で向きを変える](transform.md)
