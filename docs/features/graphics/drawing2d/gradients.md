# グラデーションと透明度

夕焼けの空に光を重ねます。下半分の青い帯が透けるかどうかで、色の変化と透明度の変化を区別できます。

## Playground

`midpoint` で黄色の位置、`opacity` で塗り全体の不透明度を変えます。`radial` で線形と放射状を切り替え、`extend` で範囲外の色を比べます。クリックでも切り替えられます。

## コードと操作例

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

## 端の色を予測する

線形の場合、0 が X = 80、1 が X = 240 です。`midpoint` を 0.25 にすると、黄色は矩形の左から 25% ではなく、グラデーションの始点から 40 進んだ X = 120 に来ます。

- `Pad`：始点の左と終点の右は、その端の色を保ちます。
- `Repeat`：終点の直後で始点に戻ります。両端が違う色なら境目が見えます。
- `Reflect`：終点から逆順にたどります。折り返しても色が連続します。

透明度を上げたいときは **不透明度を下げます**。`Opacity(0, paint)` は完全に透明です。複数の塗りを合成する場合は [どの段階で不透明度を掛けるか](layers.md) も見比べてください。

次へ：[座標変換で向きを変える](transform.md)
