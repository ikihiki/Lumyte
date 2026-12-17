# 合字と字詰め（FontFeatures）

同じ英単語でも、隣り合う文字によって字形や文字の間隔が変わります。各グリフの原点をオレンジの印で示します。

## Playground

`ligatures` を切り替えて office の ffi の下の印を、`kerning` を切り替えて AV の間隔を比べます。クリックで合字が切り替わります。

<!-- lumyte:example id=text-features kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Mathematics.Colors;

bool ligatures = true;
bool kerning = true;

var engine = new ParleyTextEngine2D();
using var familyStream = typeof(DrawingExample2D).Assembly.GetManifestResourceStream("Lumyte.Parley.Sample.DejaVuSans.ttf")!;
var family = engine.AddFont(familyStream);

void Draw(Canvas2D canvas)
{
    var detail = engine.CreateDetailedLayout("office AV", new ParleyTextOptions2D
    {
        FontFamily = family, FontSize = 52,
        FontFeatures = [new("liga", ligatures ? 1u : 0u), new("kern", kerning ? 1u : 0u)],
    }, PaintGraph2D.Solid(SRgba<float>.White));

    canvas.DrawText(detail.Layout, new Vector2(30, 42));
    foreach (var glyph in detail.Glyphs)
        canvas.FillCircle(new Vector2(30 + glyph.Origin.X, 122), 3, SRgba<float>.Orange);
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(Vector2.Zero, SRgba<float>.White, revision),
    click: () => { ligatures = !ligatures; revision++; },
    dispose: engine.Dispose);
```

<!-- lumyte:verify -->
```csharp
var first = example.Record();
example.Click();
if (first.Count == 0 || example.Record().Count == 0 || example.Snapshot.Revision != 1)
    throw new InvalidOperationException("Expected text-features to draw before and after activation.");
```

## 字形と元の文字を結び付ける

`liga` は標準合字、`kern` は文字の組み合わせごとの間隔調整です。4 文字の OpenType タグに対して 0 で無効にします。対応していないフォントでは変化しません。一律に空きを増やす [LetterSpacing](text-spacing.md) とは目的が異なります。

`GlyphId` はそのフォント内での字形の番号です。元の文字列を知るには `Utf16Start` と `Utf16Length` を使います。UTF-8 のバイト位置を使う処理であれば、対応する `Utf8Start` と `Utf8Length` を参照します。

## 可変フォントの太さを変えるには

可変フォントなら `FontVariations = [new("wght", 650)]` のように軸の値を指定できます。値の範囲はフォントによります。この例の DejaVu Sans は固定書体なので、可変軸の見本にはなりません。太字のフェイスを別に登録した場合は [TextRuns の FontWeight](text-style.md) で選択できます。

[文字システムの目次に戻る](../text-browser.md)
