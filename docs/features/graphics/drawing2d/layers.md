# レイヤーの合成と不透明度

水色の帯とオレンジの帯が重なるところを観察します。`PaintGraph2D.Composite` の背景は引数で渡した塗りで、すでに画面に描いた背景とは別です。

## Playground

`mode` を SrcOver、Multiply、Screen の順に比較します。`swap` で前後を交換し、`opacity` で合成後の全体を薄くできます。クリックでも前後を交換できます。

## コードと操作例

<!-- lumyte:example id=layers kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

CompositeMode2D mode = CompositeMode2D.SrcOver;
float opacity = 1;
bool swap = false;

void Draw(Canvas2D canvas)
{
    canvas.FillRect(new Rect2D(0, 0, 320, 180), new SRgba<float>(0.05f, 0.12f, 0.2f, 1));
    PaintGraph2D Band(float left, float top, SRgba<float> color)
    {
        var rect = new PathBuilder2D();
        rect.MoveTo(new Vector2(left, top));
        rect.LineTo(new Vector2(left + 142, top));
        rect.LineTo(new Vector2(left + 142, top + 86));
        rect.LineTo(new Vector2(left, top + 86));
        rect.Close();
        return PaintGraph2D.Clip(rect.Build(), PaintGraph2D.Solid(color));
    }

    var sky = Band(46, 24, SRgba<float>.SkyBlue);
    var sun = Band(130, 70, SRgba<float>.Orange);
    var both = swap ? PaintGraph2D.Composite(sky, sun, mode)
                    : PaintGraph2D.Composite(sun, sky, mode);
    canvas.DrawPaintGraph(PaintGraph2D.Opacity(opacity, both));
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(new Vector2(160, 90), swap ? SRgba<float>.SkyBlue : SRgba<float>.Orange, revision),
    click: () => { swap = !swap; revision++; },
    caption: () => $"{mode} ・ 手前の入力は{(swap ? "水色" : "オレンジ")}");
```

<!-- lumyte:verify -->
```csharp
example.Click();
if (example.Snapshot.Color != SRgba<float>.SkyBlue || example.Record().Count != 2) throw new InvalidOperationException("Layers");
```

## 何を一度だけ薄くするか

`SrcOver` では不透明な前景が背景を隠します。`Multiply` は重なる色を暗くし、`Screen` は明るくします。この例では両方とも不透明なので、後の二つは前後を交換しても重なりの色が同じです。計算はリニア空間で行うため、画面の 8 ビット値を直接掛けた結果とは一致しません。

`Opacity(0.5f, both)` は合成後に一度だけ適用します。先に各帯を半透明にして `SrcOver` で重ねると、重なった部分のアルファは 0.5 + 0.5 × (1 − 0.5) = 0.75 になり、別の絵です。

[画像・SVG とエフェクト](../rendering.md) ／ [中間画像を使う RenderGraph](../render-graph.md) ／ [色と大きさに戻る](paint.md)
