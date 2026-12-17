# 行を揃える（Alignment）

得点と残り時間のように、長さの違う行を同じ幅に配置します。

## Playground

`alignment` を Start → Center → End と切り替え、上下の行がどう揃うかを比べます。クリックで中央と末尾を切り替えます。

<!-- lumyte:example id=text-align kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Mathematics.Colors;

ParleyTextAlignment2D alignment = ParleyTextAlignment2D.Center;
float boxWidth = 264;

var engine = new ParleyTextEngine2D();
using var familyStream = typeof(DrawingExample2D).Assembly.GetManifestResourceStream("Lumyte.Docs.Labels.otf")!;
var family = engine.AddFont(familyStream);

void Draw(Canvas2D canvas)
{
    var layout = engine.CreateLayout("SCORE  1280\nTIME  45", new ParleyTextOptions2D
    {
        FontFamily = family, FontSize = 26,
        WrappingLength = boxWidth, Alignment = alignment,
    }, PaintGraph2D.Solid(SRgba<float>.White));

    var panel = new Rect2D(20, 34, boxWidth, 110);
    canvas.FillRoundedRect(panel, 12, new SRgba<float>(0.06f, 0.29f, 0.33f, 1));
    canvas.DrawText(layout, new Vector2(20, 55));
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(Vector2.Zero, SRgba<float>.White, revision),
    click: () => { alignment = alignment == ParleyTextAlignment2D.Center ? ParleyTextAlignment2D.End : ParleyTextAlignment2D.Center; revision++; },
    dispose: engine.Dispose);
```

<!-- lumyte:verify -->
```csharp
var first = example.Record();
example.Click();
if (first.Count == 0 || example.Record().Count == 0 || example.Snapshot.Revision != 1)
    throw new InvalidOperationException("Expected text-align to draw before and after activation.");
```

## 基準は画面ではなく段落

`WrappingLength` が作る行の内側に揃えます。`DrawText` の X に指定するのは段落の原点です。中央揃えを指定した上で原点をさらに半分ずらすと、二重に移動します。

- `Start` / `End`：段落の読み始めと読み終わり。右から左へ読む段落では左右が逆になります。
- `Left` / `Right`：読み方向によらず物理的な左端と右端。スコアの右端を揃えるなら `Right` です。
- `Center`：行ごとに中央へ配置します。
- `Justify`：両端揃えの対象になる行の空白を配分します。この例のような明示改行だけの短い行では効果が見えないことがあります。

高さの中央に置くときは [AdvanceBounds](text-bounds.md) を使います。読み方向の違いは[双方向の文字](text-bidi.md)で試せます。

[文字システムの目次に戻る](../text-browser.md)
