# 文字に縁取りを付ける（DrawTextRun）

背景に明暗の差があってもラベルを読みやすくするために、文字の輪郭に丸い縁を付けます。

## Playground

`haloWidth` を 0 と 6 で見比べます。クリックでも縁の有無を切り替えられます。`haloColor` は文字の中ではなく縁の色を変えます。

<!-- lumyte:example id=text-run kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Mathematics.Colors;

float haloWidth = 6;
SRgba<float> haloColor = new SRgba<float>(0.03f, 0.12f, 0.24f, 1);

var engine = new ParleyTextEngine2D();
using var familyStream = typeof(DrawingExample2D).Assembly.GetManifestResourceStream("Lumyte.Docs.Labels.otf")!;
var family = engine.AddFont(familyStream);

void Draw(Canvas2D canvas)
{
    var layout = engine.CreateLayout("STAGE 1", new ParleyTextOptions2D
    {
        FontFamily = family, FontSize = 48,
    }, PaintGraph2D.Solid(SRgba<float>.White));
    canvas.FillRect(new Rect2D(160, 0, 160, 180), SRgba<float>.SkyBlue);
    canvas.DrawTextRun(layout, new Vector2(52, 52), new GlyphRunStyle2D
    {
        HaloWidth = haloWidth, HaloColor = haloColor,
    });
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(Vector2.Zero, SRgba<float>.White, revision),
    click: () => { haloWidth = haloWidth > 0 ? 0 : 6; revision++; },
    dispose: engine.Dispose);
```

<!-- lumyte:verify -->
```csharp
var first = example.Record();
example.Click();
if (first.Count == 0 || example.Record().Count == 0 || example.Snapshot.Revision != 1)
    throw new InvalidOperationException("Expected text-run to draw before and after activation.");
```

## DrawTextRun：レイアウトをそのまま渡す

`GlyphRunStyle2D.HaloWidth` は負にできません。縁は文字の背後に記録され、0 なら輪郭線を追加しません。本文と同じだけ余白を取っていると縁が切れることがあるので、クリップ範囲に余裕を持たせます。

## DrawText と DrawGlyphRun との違い

- 装飾や色の順序を保ってそのまま描くなら [DrawText](text.md)。
- 縁取りしたいが、単色か複数色かは決まっていないなら `DrawTextRun`。単一のグリフ列が作れない場合は通常の輪郭に縁を描いてから、元の順で文字を描きます。
- すでに単一のグリフ列があるなら [DrawGlyphRun](text-glyphs.md)。段落を組み直す必要はありません。

[文字システムの目次に戻る](../text-browser.md)
