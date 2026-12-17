# 字間と行間（LetterSpacing・LineHeight）

見出しの文字を離す操作と、次の行までの距離を広げる操作を分けて試します。

## Playground

`letterSpacing` だけを動かし、次に `lineHeight` を変えます。クリックすると文字の間隔だけが切り替わります。

<!-- lumyte:example id=text-spacing kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Mathematics.Colors;

float letterSpacing = 3;
float lineHeight = 1.4f;

var engine = new ParleyTextEngine2D();
using var familyStream = typeof(DrawingExample2D).Assembly.GetManifestResourceStream("Lumyte.Docs.Labels.otf")!;
var family = engine.AddFont(familyStream);

void Draw(Canvas2D canvas)
{
    var layout = engine.CreateLayout("LUMYTE\nSTAGE 02\nスタート", new ParleyTextOptions2D
    {
        FontFamily = family, FontSize = 22,
        LetterSpacing = letterSpacing, LineHeight = lineHeight,
    }, PaintGraph2D.Solid(SRgba<float>.SkyBlue));
    canvas.DrawText(layout, new Vector2(42, 15));
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(Vector2.Zero, SRgba<float>.White, revision),
    click: () => { letterSpacing = letterSpacing == 0 ? 6 : 0; revision++; },
    dispose: engine.Dispose);
```

<!-- lumyte:verify -->
```csharp
var first = example.Record();
example.Click();
if (first.Count == 0 || example.Record().Count == 0 || example.Snapshot.Revision != 1)
    throw new InvalidOperationException("Expected text-spacing to draw before and after activation.");
```

## LetterSpacing：文字の間に加える量

論理座標での加算値です。0 はフォント本来の送り、正の値は広く、負の値は狭くなります。短い見出しに余裕を持たせても、同じ値では本文が読みにくくなる場合があります。

## LineHeight：行の高さの倍率

`FontSize` に対する倍率です。たとえばサイズ 22、倍率 1.5 なら 33 が目安です。既定は 1.2。0 以下は指定できません。1 より小さくすると、隣の行の輪郭と重なることがあります。

ここでは明示改行で 3 行を固定しました。自動で[折り返す](text-wrap.md)と、字間を広げた分だけ行数も増えることがあります。

[文字システムの目次に戻る](../text-browser.md)
