# カラーグリフと前景色（COLR・currentColor）

カラーグリフは、フォントが持っている塗りと、呼び出し側が指定する前景色を組み合わせて表示できます。

## Playground

左はフォントの色を使う字形、右は前景色を参照する字形です。`foreground` を変えたり、クリックして単色とグラデーションを切り替えたりします。

<!-- lumyte:example id=text-color kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Mathematics.Colors;

bool gradient = true;
SRgba<float> foreground = new SRgba<float>(1, 0.5f, 0.1f, 1);

var engine = new ParleyTextEngine2D();
using var familyStream = typeof(DrawingExample2D).Assembly.GetManifestResourceStream("Lumyte.Parley.Sample.ColorFontTest.ttf")!;
var family = engine.AddFont(familyStream);

void Draw(Canvas2D canvas)
{
    var options = new ParleyTextOptions2D { FontFamily = family, FontSize = 88 };
    var paint = gradient
        ? PaintGraph2D.LinearGradient(Vector2.Zero, new Vector2(88, 0),
            [new(0, foreground), new(1, SRgba<float>.SkyBlue)])
        : PaintGraph2D.Solid(foreground);
    var fixedColor = engine.CreateLayout("\U000F0500", options);
    var customColor = engine.CreateLayout("\U000F0B06", options, paint);
    canvas.DrawText(fixedColor, new Vector2(40, 32));
    canvas.DrawText(customColor, new Vector2(184, 32));
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(Vector2.Zero, SRgba<float>.White, revision),
    click: () => { gradient = !gradient; revision++; },
    dispose: engine.Dispose);
```

<!-- lumyte:verify -->
```csharp
var first = example.Record();
example.Click();
if (first.Count == 0 || example.Record().Count == 0 || example.Snapshot.Revision != 1)
    throw new InvalidOperationException("Expected text-color to draw before and after activation.");
```

## どこに前景色が入るか

この例は同梱の ColorFontTest の私用領域にある検証用の字形を使います。一般のフォントに同じ文字コードを渡しても同じ絵は出ません。

`ColorPaletteIndex` はフォントの CPAL パレットを選びます。それとは別に、COLR が `currentColor` を参照する箇所には段落または範囲の塗りが入ります。全体にフィルターを掛けているわけではありません。

## 単色の輪郭との違い

`layout.Geometry` には通常の輪郭しか入りません。色付きのものも含めて表示する場合は、両方の描画順を保持する `DrawText` を使います。カラーグリフは[距離場](text-quality.md)に変換するときもベクターの塗りを保ちます。

[文字システムの目次に戻る](../text-browser.md)
