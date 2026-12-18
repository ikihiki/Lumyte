# フォントを登録して使い分ける（AddFont・FallbackFontFamilies）

英数字は DejaVu Sans、日本語は別の書体、という順に候補を登録します。1 行の中で複数のフォントを使えます。

## Playground

`latinFirst` をオンにすると英字に DejaVu Sans を優先します。クリックで優先順を入れ替え、同じ「東京」の前後で英数字の幅を比べます。

<!-- lumyte:example id=text-fonts kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Mathematics.Colors;

bool latinFirst = true;
float mixedSize = 30;

var engine = new ParleyTextEngine2D();
using var familyStream = typeof(DrawingExample2D).Assembly.GetManifestResourceStream("Lumyte.Parley.Sample.DejaVuSans.ttf")!;
var family = engine.AddFont(familyStream);
using var japaneseStream = typeof(DrawingExample2D).Assembly.GetManifestResourceStream("Lumyte.Docs.Labels.otf")!;
var japanese = engine.AddFont(japaneseStream);

void Draw(Canvas2D canvas)
{
    var options = new ParleyTextOptions2D
    {
        FontFamily = latinFirst ? family : japanese,
        FallbackFontFamilies = [latinFirst ? japanese : family],
        FontSize = mixedSize, Locale = "ja",
    };
    var layout = engine.CreateLayout("Tokyo 東京 01", options,
        PaintGraph2D.Solid(SRgba<float>.White));
    canvas.DrawText(layout, new Vector2(22, 60));
    canvas.FillRect(new Rect2D(22, 118, layout.AdvanceBounds.Width, 3), SRgba<float>.Orange);
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(Vector2.Zero, SRgba<float>.White, revision),
    click: () => { latinFirst = !latinFirst; revision++; },
    dispose: engine.Dispose);
```

<!-- lumyte:verify -->
```csharp
var first = example.Record();
example.Click();
if (first.Count == 0 || example.Record().Count == 0 || example.Snapshot.Revision != 1)
    throw new InvalidOperationException("Expected text-fonts to draw before and after activation.");
```

## AddFont：ファイル名ではなく登録名を使う

「プレビュー全体」の `family` と `japanese` が、同梱した 2 書体の `AddFont` の戻り値です。自分のアプリでは、手元のフォントを `Stream` で開くか、取得済みのバイト列を渡します。登録呼び出しの中で必要なデータがコピーされ、開いたストリームを閉じるのは呼び出し側です。

## FallbackFontFamilies：足りない字形を補う

`FontFamily` は最初の候補、`FallbackFontFamilies` はその後の候補です。未登録のフォントを名前だけ指定しても、そのファイルは読み込まれません。特にブラウザーでは OS のフォントに頼らず、配布可能なフォントを用意します。

## 表示が四角になったら

1. その文字の輪郭が配布したフォントに入っているかを確認します。見本の日本語フォントは Noto Sans CJK JP の一部です。
2. `CreateDetailedLayout` の `Glyphs` から `FontFamily` と `GlyphId` を確認します。どこで書体が切り替わったかが分かります。
3. `Locale` は言語に応じた字形を選ぶヒントです。文字の追加や[読み方向の指定](text-bidi.md)ではありません。

[文字システムの目次に戻る](../text-browser.md)
