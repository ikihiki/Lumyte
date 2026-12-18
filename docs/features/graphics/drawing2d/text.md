# 文字を描く（DrawText）

ゲームの見出しを描きます。`DrawText` に渡すのは文字列ではなく、すでにフォントと各文字の位置が決まった `TextLayout2D` です。

## Playground

`message` を「東京」「スタート」などに変更し、`fontSize` と `textColor` を試します。クリックするとゲーム開始前と完了後の表示が切り替わります。同梱フォントには一部の漢字しか入っていません。

<!-- lumyte:example id=text kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Mathematics.Colors;

string message = "スタート";
float fontSize = 38;
SRgba<float> textColor = new SRgba<float>(0.12f, 0.9f, 0.78f, 1);

var engine = new ParleyTextEngine2D();
using var familyStream = typeof(DrawingExample2D).Assembly.GetManifestResourceStream("Lumyte.Docs.Labels.otf")!;
var family = engine.AddFont(familyStream);

void Draw(Canvas2D canvas)
{
    var layout = engine.CreateLayout(message, new ParleyTextOptions2D
    {
        FontFamily = family,
        FontSize = fontSize,
        Locale = "ja",
    }, PaintGraph2D.Solid(textColor));

    canvas.DrawText(layout, new Vector2(22, 54));
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(Vector2.Zero, SRgba<float>.White, revision),
    click: () => { message = message == "スタート" ? "クリア！" : "スタート"; revision++; },
    dispose: engine.Dispose);
```

<!-- lumyte:verify -->
```csharp
var first = example.Record();
example.Click();
if (first.Count == 0 || example.Record().Count == 0 || example.Snapshot.Revision != 1)
    throw new InvalidOperationException("Expected text to draw before and after activation.");
```

## 文字列から描画まで

1. `ParleyTextEngine2D.AddFont` にフォントを渡します。戻り値がこの例の `family` です。登録部分は「プレビュー全体」で確認できます。
2. `CreateLayout` が、たとえば「スタート」を描くための字形とその配置を決めます。`FontSize` は論理座標での em サイズで、見える輪郭の高さそのものではありません。
3. `canvas.Begin()` から `canvas.End()` の間に `DrawText(layout, origin)` を記録します。見本ではこの前後をランナーが担当します。`origin` は段落全体の移動量で、最初の文字のベースラインではありません。

## 毎フレーム必要なのはどこまで？

この見本は値を変えるごとに組み直します。アプリで文字を移動するだけなら `layout` を取っておき、描画時の `origin` だけを変えます。残り時間の数字や[折り返し幅](text-wrap.md)が変わったら組み直します。

長い文が見切れる場合、`DrawText` は画面の右端を見て自動改行しません。段落の幅を指定するか、[見える範囲を制限](clip.md)します。

[文字システムの目次に戻る](../text-browser.md)
