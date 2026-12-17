# 一部の文字だけ強調する（TextRuns・Decorations）

距離表示の数値だけ大きくし、その部分だけ色と装飾を変えます。

## Playground

`accentSize` で数字の大きさを変え、`decoration` で下線・取り消し線・上線を選びます。クリックすると強調色が変わります。

<!-- lumyte:example id=text-style kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Mathematics.Colors;

float accentSize = 40;
ParleyTextDecorations2D decoration = ParleyTextDecorations2D.Underline;
SRgba<float> accent = new SRgba<float>(1, 0.64f, 0.12f, 1);

var engine = new ParleyTextEngine2D();
using var familyStream = typeof(DrawingExample2D).Assembly.GetManifestResourceStream("Lumyte.Docs.Labels.otf")!;
var family = engine.AddFont(familyStream);

void Draw(Canvas2D canvas)
{
    var layout = engine.CreateLayout("あと 128 m", new ParleyTextOptions2D
    {
        FontFamily = family, FontSize = 24,
        TextRuns = [new ParleyTextRun2D
        {
            Start = 3, End = 6, FontSize = accentSize,
            Decorations = decoration, Paint = PaintGraph2D.Solid(accent),
        }],
    }, PaintGraph2D.Solid(SRgba<float>.White));

    canvas.DrawText(layout, new Vector2(40, 50));
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(Vector2.Zero, SRgba<float>.White, revision),
    click: () => { accent = accent == SRgba<float>.SkyBlue ? SRgba<float>.Orange : SRgba<float>.SkyBlue; revision++; },
    dispose: engine.Dispose);
```

<!-- lumyte:verify -->
```csharp
var first = example.Record();
example.Click();
if (first.Count == 0 || example.Record().Count == 0 || example.Snapshot.Revision != 1)
    throw new InvalidOperationException("Expected text-style to draw before and after activation.");
```

## Start と End：どの範囲に適用するか

「あと 128 m」 の先頭の「あ」を 0 と数えます。`[3, 6)` は 3 から始まり 6 を含まないので、数字だけが対象です。範囲は C# の文字列と同じ UTF-16 単位です。サロゲートペアの途中では区切らないでください。

範囲に指定しなかった設定は段落の設定を使います。全体に同じ下線を引くなら `ParleyTextOptions2D.Decorations` を指定し、`TextRuns` は不要です。

## 太字や斜体にしたいとき

`FontWeight` や `Italic` を範囲に指定できます。使える書体や可変軸は[登録したフォント](text-fonts.md)次第です。大きさを変えると行の高さや折り返しも変わるので、文字を別の位置に重ね描きするより、一つの段落として組みます。

[文字システムの目次に戻る](../text-browser.md)
