# キャレットと選択範囲（CreateDetailedLayout）

入力欄を描くときに、文字数から位置を推測せず、組んだ結果の矩形を使います。

## Playground

`caretIndex` で縦線を移動します。クリックすると次の位置へ進みます。`highlight` は先頭から縦線までの選択です。幅の違う W と i に注目してください。

<!-- lumyte:example id=text-selection kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Mathematics.Colors;

int caretIndex = 4;
bool highlight = true;

var engine = new ParleyTextEngine2D();
using var familyStream = typeof(DrawingExample2D).Assembly.GetManifestResourceStream("Lumyte.Parley.Sample.DejaVuSans.ttf")!;
var family = engine.AddFont(familyStream);

void Draw(Canvas2D canvas)
{
    var detail = engine.CreateDetailedLayout("WiFi 12", new ParleyTextOptions2D
    {
        FontFamily = family, FontSize = 42, IncludeEditingGeometry = true,
    }, PaintGraph2D.Solid(SRgba<float>.White));

    canvas.Save();
    canvas.Translate(new Vector2(56, 60));
    foreach (var selection in detail.SelectionRects)
    {
        if (highlight && selection.Start + selection.Length <= caretIndex)
            canvas.FillRect(selection.Bounds, new SRgba<float>(0.04f, 0.45f, 0.55f, 1));
    }

    canvas.DrawText(detail.Layout);
    foreach (var caret in detail.Carets)
    {
        if (caret.Position != caretIndex) continue;
        var box = caret.Bounds;
        canvas.FillRect(new Rect2D(box.X, box.Y, 2, box.Height), SRgba<float>.Orange);
        break;
    }
    canvas.Restore();
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(Vector2.Zero, SRgba<float>.White, revision),
    click: () => { caretIndex = (caretIndex + 1) % 8; revision++; },
    dispose: engine.Dispose);
```

<!-- lumyte:verify -->
```csharp
var first = example.Record();
example.Click();
if (first.Count == 0 || example.Record().Count == 0 || example.Snapshot.Revision != 1)
    throw new InvalidOperationException("Expected text-selection to draw before and after activation.");
```

## 詳細な配置を受け取る

`CreateDetailedLayout` は描画用の `Layout` に加え、字形と元の文字の対応を返します。`IncludeEditingGeometry = true` にすると `Carets` と `SelectionRects` も取得できます。表示するだけなら、より簡単な [CreateLayout](text.md) を使います。

## 選択を背景として描く

選択の矩形を先に塗り、本文、キャレットの順で重ねます。三つともレイアウト基準の座標なので、同じ変換を適用します。複数行や双方向の文章では選択が複数の矩形になることがあります。始点と終点を囲む 1 枚の矩形では、選択していない文字まで塗ってしまいます。

## 一文字ずつ移動できない場合

この見本は英数字と空白だけの 1 行に限定しています。実際の編集では、結合文字や[双方向の文字](text-bidi.md)があります。`Position` と `Trailing` を組にし、表示上の移動には `PreviousPosition` / `NextPosition` とそれぞれの `Trailing` 情報を使います。入力・IME も必要なら [UI の TextBox](../../ui/components/text-box.md) が出発点です。

[文字システムの目次に戻る](../text-browser.md)
