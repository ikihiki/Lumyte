# 段落を折り返す（WrappingLength）

カードの幅が変わっても説明文が右にはみ出さないように、段落を複数行に組みます。

## Playground

右の水色の線が折り返し位置です。`wrapWidth` を狭くすると、後ろの文字が次の行へ移ります。クリックで狭いカードと広いカードを切り替えます。

<!-- lumyte:example id=text-wrap kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Mathematics.Colors;

float wrapWidth = 196;
string message = "この先にコインがあります。あとひとつでクリア！";

var engine = new ParleyTextEngine2D();
using var familyStream = typeof(DrawingExample2D).Assembly.GetManifestResourceStream("Lumyte.Docs.Labels.otf")!;
var family = engine.AddFont(familyStream);

void Draw(Canvas2D canvas)
{
    var paragraph = engine.CreateLayout(message, new ParleyTextOptions2D
    {
        FontFamily = family, FontSize = 20, Locale = "ja",
        WrappingLength = wrapWidth, LineHeight = 1.35f,
    }, PaintGraph2D.Solid(SRgba<float>.White));

    canvas.FillRect(new Rect2D(14, 13, wrapWidth, 154), new SRgba<float>(0.09f, 0.2f, 0.3f, 1));
    canvas.FillRect(new Rect2D(14 + wrapWidth, 13, 2, 154), SRgba<float>.SkyBlue);
    canvas.DrawText(paragraph, new Vector2(14, 17));
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(Vector2.Zero, SRgba<float>.White, revision),
    click: () => { wrapWidth = wrapWidth < 200 ? 280 : 124; revision++; },
    dispose: engine.Dispose);
```

<!-- lumyte:verify -->
```csharp
var first = example.Record();
example.Click();
if (first.Count == 0 || example.Record().Count == 0 || example.Snapshot.Revision != 1)
    throw new InvalidOperationException("Expected text-wrap to draw before and after activation.");
```

## 折り返しと切り抜きは別

`WrappingLength` は行の幅で、既定値は正の無限大です。指定するなら正の値にします。余白を持つカードなら、外側の幅から左右の余白を引いた値を渡します。

- 文章を最後まで読ませる場合は `paragraph.LineCount` と `paragraph.AdvanceBounds.Height` を確認し、カードを広げます。
- 高さを固定する場合は、`Save` → `ClipRect` → `DrawText` → `Restore` の順で記録します。切り抜いても行の位置は変わりません。

## 語の途中で改行されないとき

`Locale = "ja"` は言語を指定します。字幅は一定とは限らず、句読点や改行できない長い語もあります。文字数で分割するより、組んだ結果を[計測](text-bounds.md)してください。行の左右の余白は[配置](text-align.md)で調整できます。

[文字システムの目次に戻る](../text-browser.md)
