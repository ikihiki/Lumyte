# 左右の読み方向を混ぜる（BaseDirection）

ヘブライ語と英語が混在するステータス行で、段落の方向と個々の文字の順序を区別します。

## Playground

`direction` を LeftToRight と RightToLeft に切り替えます。クリックでも段落方向を切り替えられます。数字の 12 が 21 にならないことを確認してください。

<!-- lumyte:example id=text-bidi kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Mathematics.Colors;

ParleyTextDirection2D direction = ParleyTextDirection2D.LeftToRight;
ParleyTextAlignment2D alignment = ParleyTextAlignment2D.Start;

var engine = new ParleyTextEngine2D();
using var familyStream = typeof(DrawingExample2D).Assembly.GetManifestResourceStream("Lumyte.Parley.Sample.DejaVuSans.ttf")!;
var family = engine.AddFont(familyStream);

void Draw(Canvas2D canvas)
{
    var layout = engine.CreateLayout("Stage 12: שלום", new ParleyTextOptions2D
    {
        FontFamily = family, FontSize = 26, WrappingLength = 280,
        BaseDirection = direction, Alignment = alignment,
    }, PaintGraph2D.Solid(SRgba<float>.White));
    canvas.FillRect(new Rect2D(20, 52, 280, 76), new SRgba<float>(0.08f, 0.24f, 0.32f, 1));
    canvas.DrawText(layout, new Vector2(20, 71));
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(Vector2.Zero, SRgba<float>.White, revision),
    click: () => { direction = direction == ParleyTextDirection2D.RightToLeft ? ParleyTextDirection2D.LeftToRight : ParleyTextDirection2D.RightToLeft; revision++; },
    dispose: engine.Dispose);
```

<!-- lumyte:verify -->
```csharp
var first = example.Record();
example.Click();
if (first.Count == 0 || example.Record().Count == 0 || example.Snapshot.Revision != 1)
    throw new InvalidOperationException("Expected text-bidi to draw before and after activation.");
```

## 読み方向を決める

`BaseDirection` の既定は `Auto`。本文から方向を決めたいときはこのままで、アプリ側で段落の基準を決める場合は `LeftToRight` か `RightToLeft` を指定します。入力文字列を逆順に並べ直す必要はありません。

## 揃える位置を決める

同じ読み方向で `alignment` を `Start` と `Left` に切り替えます。右から左へ読む段落では前者は右、後者は左です。これは[行の配置](text-align.md)の設定で、段落の読み方向そのものは変えません。

論理的に隣の文字が画面でも隣にあるとは限りません。左右キーの移動には[キャレットの情報](text-selection.md)を使います。

[文字システムの目次に戻る](../text-browser.md)
