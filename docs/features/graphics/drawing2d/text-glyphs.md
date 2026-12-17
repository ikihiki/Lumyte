# 字形の列を再利用する（DrawGlyphRun）

同じラベルを位置や倍率だけ変えて何度も記録します。グリフとは、フォントから選ばれた描画用の字形です。

## Playground

`magnify` で下の列だけ拡大します。クリックで等倍と拡大を切り替えます。どちらにも同じ `run` を渡しています。

<!-- lumyte:example id=text-glyphs kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Mathematics.Colors;

float magnify = 1.6f;

var engine = new ParleyTextEngine2D();
using var familyStream = typeof(DrawingExample2D).Assembly.GetManifestResourceStream("Lumyte.Docs.Labels.otf")!;
var family = engine.AddFont(familyStream);

void Draw(Canvas2D canvas)
{
    var layout = engine.CreateLayout("GOAL", new ParleyTextOptions2D
    {
        FontFamily = family, FontSize = 26,
    }, PaintGraph2D.Solid(SRgba<float>.SkyBlue));
    if (layout.GlyphRun is not { } run)
    {
        canvas.DrawText(layout, new Vector2(20, 15));
        return;
    }

    canvas.Save();
    canvas.Translate(new Vector2(20, 15));
    canvas.DrawGlyphRun(run);
    canvas.Translate(new Vector2(0, 50));
    canvas.Scale(new Vector2(magnify));
    canvas.DrawGlyphRun(run);
    canvas.Restore();
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(Vector2.Zero, SRgba<float>.White, revision),
    click: () => { magnify = magnify == 1 ? 2 : 1; revision++; },
    dispose: engine.Dispose);
```

<!-- lumyte:verify -->
```csharp
var first = example.Record();
example.Click();
if (first.Count == 0 || example.Record().Count == 0 || example.Snapshot.Revision != 1)
    throw new InvalidOperationException("Expected text-glyphs to draw before and after activation.");
```

## 文字列とグリフ列は一対一ではない

複数の文字が一つの字形になったり、一文字が複数の字形になったりします。`GlyphRun2D` はすでに配置済みの字形と塗りを保持します。`DrawGlyphRun` に文字列や折り返し幅を渡すことはできません。

## GlyphRun が null の場合

`TextLayout2D.GlyphRun` は、同じ塗りを共有できる通常の輪郭がある場合に使えます。空白だけの行、[部分ごとに色の異なる文字](text-style.md)、カラーグリフなどでは取り出せないことがあります。その場合は `DrawText` または [DrawTextRun](text-run.md) でレイアウトを記録します。

拡大時も同じ折り返しを保つなら変換を使います。大きい文字で段落を組み直したいなら `FontSize` を変更して再レイアウトします。大量のラベルを繰り返す場合は[準備と再利用](text-quality.md)も参照してください。

[文字システムの目次に戻る](../text-browser.md)
