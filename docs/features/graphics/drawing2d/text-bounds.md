# 文字の寸法を測る（Bounds・AdvanceBounds）

背景の大きさを決めるときに、見える文字の範囲と、空白を含む配置の範囲のどちらを使うか比べます。

## Playground

`useInk` をオンにすると文字の輪郭を囲む背景、オフにすると行の領域を囲む背景です。`spaces` で先頭の空白を増やします。クリックでも表示を切り替えられます。

<!-- lumyte:example id=text-bounds kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Mathematics.Colors;

bool useInk = false;
int spaces = 3;

var engine = new ParleyTextEngine2D();
using var familyStream = typeof(DrawingExample2D).Assembly.GetManifestResourceStream("Lumyte.Docs.Labels.otf")!;
var family = engine.AddFont(familyStream);

void Draw(Canvas2D canvas)
{
    var label = new string(' ', spaces) + "Play";
    var layout = engine.CreateLayout(label, new ParleyTextOptions2D
    {
        FontFamily = family, FontSize = 42,
    }, PaintGraph2D.Solid(SRgba<float>.White));

    var area = useInk ? layout.Bounds : layout.AdvanceBounds;
    var origin = new Vector2(32, 54);
    canvas.FillRect(new Rect2D(origin.X + area.X, origin.Y + area.Y, area.Width, area.Height),
        new SRgba<float>(0.05f, 0.45f, 0.45f, 1));
    canvas.DrawText(layout, origin);
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(Vector2.Zero, SRgba<float>.White, revision),
    click: () => { useInk = !useInk; revision++; },
    dispose: engine.Dispose);
```

<!-- lumyte:verify -->
```csharp
var first = example.Record();
example.Click();
if (first.Count == 0 || example.Record().Count == 0 || example.Snapshot.Revision != 1)
    throw new InvalidOperationException("Expected text-bounds to draw before and after activation.");
```

## 何を囲むかで選ぶ

- `Bounds` は輪郭の制御点や装飾も含む保守的な描画範囲です。着色されたピクセルをぴったり囲むとは限りません。先頭の空白は塗られません。
- `AdvanceBounds` は空白を含む組版上の範囲です。ボタンの必要幅や次の段落を置く位置にはこちらを使います。

どちらも原点を足す前の値です。`X` と `Y` を無視すると、はみ出した字形や空白に対して背景がずれます。

## 中央へ置くとき

矩形の中心 `(area.X + area.Width / 2, area.Y + area.Height / 2)` を、置きたい中心から引いたものが `DrawText` の `origin` です。たとえば複数行を一つのまとまりとして移す場合に使います。[行ごとの中央揃え](text-align.md)とは異なります。

[文字システムの目次に戻る](../text-browser.md)
