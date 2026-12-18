# 塗りを重ねて描く（DrawPaintGraph）

`DrawPaintGraph` は複数の色や形を組み合わせた `PaintGraph2D` を一度に描きます。たとえば、二つの帯を重ねた後で全体を半透明にすると、重なった部分だけが濃くなるのを防げます。

## Playground

`mode` を SrcOver、Multiply、Screen の順に変え、水色とオレンジの帯が重なる部分を比べます。`swap` またはプレビューのクリックで前後を交換し、`opacity` で合成後の全体を薄くできます。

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

## 描画する範囲（DrawPaintGraph）

`canvas.DrawPaintGraph(graph)` の引数は塗りを表す `PaintGraph2D` 一つです。`FillRect` のように図形を渡さないので、単色だけを指定すると描画先のクリップ内全体に色が付きます。

## 帯の形を作る（Solid・Clip）

`PaintGraph2D.Solid(color)` で単色の塗りを作り、`PaintGraph2D.Clip(path, paint)` でその塗りをパスの内側に限定します。見本の `Band` はこれを使って、幅 142、高さ 86 の帯を作ります。

[canvas.ClipPath](clip-path.md) と違い、ここで切り抜くのは引数に渡した塗りだけです。水色の帯を切り抜いても、次に作るオレンジの帯には影響しません。

## 前景と背景を合成する（Composite）

`PaintGraph2D.Composite(source, backdrop, mode)` の第 1 引数は前景、第 2 引数は背景です。**背景は渡した塗り**であり、先に `FillRect` で画面に描いた紺色ではありません。

- `SrcOver`（既定）：不透明な前景が背景を隠します。`swap` を切り替えると重なりの色が変わります。
- `Multiply`：色を掛け合わせ、重なりを暗くします。
- `Screen`：光を重ねたように重なりを明るくします。
- `SrcIn`：前景のうち背景と重なった部分だけを残します。見本では小さな長方形になります。

この例では両方とも不透明なので、`Multiply` と `Screen` は前後を交換しても同じ結果になります。計算はリニア空間で行うため、画面の 8 ビット値を直接掛けた結果とは一致しません。

## まとめて薄くする（Opacity）

`PaintGraph2D.Opacity(0.5f, both)` は合成後の結果に一度だけ 0.5 を掛けます。先に各帯を半透明にして `SrcOver` で重ねると、重なった部分のアルファは 0.5 + 0.5 × (1 − 0.5) = 0.75 になります。

## 何枚も重ねる（Layers）

すべて `SrcOver` でよいなら、`PaintGraph2D.Layers(children)` に奥から手前の順で塗りを並べます。たとえば `Layers([sky, sun])` は `Composite(sun, sky)` と同じ前後関係です。前景を先に渡す `Composite` とは順序が逆になります。

次へ：[グラデーションを作る](gradients.md) ／ [画像・SVG とエフェクト](../rendering.md) ／ [中間画像を使う RenderGraph](../render-graph.md)
