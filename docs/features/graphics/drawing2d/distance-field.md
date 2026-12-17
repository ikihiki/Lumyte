# 距離から輪郭を描く（DrawDistanceField）

同じ記号を小さなアイコンにも大きな看板にも使うとき、輪郭までの距離を画像に保存しておく方法があります。`DrawDistanceField` は描画時の大きさに合わせて距離から被覆率を求め、指定した色で内側を塗ります。

## Playground

元の大きさの円を左に、同じ距離場を拡大した円を右に描きます。`fieldSize` で右側の大きさを変え、クリックで両方の色を切り替えます。

<!-- lumyte:example id=distance-field kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

int fieldSize = 128;
bool warm = false;

var texture = new PreviewTexture2D(32, 32, TextureFormat.R8Unorm, CirclePixels(), FilterMode.Linear);

static byte[] CirclePixels()
{
    var texels = new byte[32 * 32];
    for (int y = 0; y < 32; y++)
    {
        for (int x = 0; x < 32; x++)
        {
            var p = new Vector2(x + 0.5f, y + 0.5f);
            float distance = 10 - Vector2.Distance(p, new Vector2(16, 16));
            float value = Math.Clamp(0.5f + distance / 8, 0, 1);
            texels[y * 32 + x] = (byte)MathF.Round(255 * value);
        }
    }
    return texels;
}

void Draw(Canvas2D canvas)
{
    var field = new DistanceField2D(texture.View, texture.Sampler, DistanceFieldEncoding2D.Sdf, 8);
    var source = new Rect2D(0, 0, 32, 32);
    var paint = PaintGraph2D.Solid(warm ? SRgba<float>.Orange : SRgba<float>.SkyBlue);
    canvas.DrawDistanceField(field, source, new Rect2D(40, 74, 32, 32), paint);
    canvas.DrawDistanceField(field, source,
        new Rect2D(208 - fieldSize / 2f, 90 - fieldSize / 2f, fieldSize, fieldSize), paint);
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(new Vector2(fieldSize, 90), warm ? SRgba<float>.Orange : SRgba<float>.SkyBlue, revision),
    click: () => { warm = !warm; revision++; },
    texture: texture);
```

<!-- lumyte:verify -->
```csharp
var pixels = example.Texture!.Pixels;
if (pixels.Length != 1024 || pixels.Span[0] != 0 || pixels.Span[16 * 32 + 16] != 255)
    throw new InvalidOperationException("Expected positive distances inside the circle.");
example.Click();
if (example.Snapshot.Color != SRgba<float>.Orange) throw new InvalidOperationException("Ink");
```

## マスクとの違い

[被覆率マスク](mask.md)の 0.75 は「塗りを 75% 通す」という意味です。距離場の 0.75 は「輪郭より内側にある」という意味です。どれだけ内側かは、画像を作ったときの `distanceRange` で決まります。

```text
                  外側       輪郭       内側
画像から読む値     0.25       0.50       0.75
距離（range = 8）   −2 ──────── 0 ──────── +2  テクセル
```

距離は `(値 − 0.5) × distanceRange` です。正なら内側、負なら外側で、0 が境界です。`distanceRange` は片側ではなく、表現できる距離の**全幅**です。8 なら −4〜+4 テクセルを表します。

## 円の距離場を作る

輪郭までの距離を 1 チャンネルで持つ形式を SDF と呼びます。次の例では 32 × 32 の画像の中心に半径 10 の円を置きます。各テクセルの中心で、半径から円の中心までの距離を引きます。

「プレビュー全体」の `CirclePixels` で、距離を 0 から 255 に変換します。輪郭で切ってしまうと外側の距離を読み取れないので余白を取ります。[PreviewTexture2D](../../../../samples/Lumyte.Documentation.Runner/Host/Shared/PreviewTexture2D.cs) がこの画像を転送し、線形補間するサンプラーを用意します。

## 同じデータを二つの大きさで描く

- `field`：距離場の画像とチャンネルの読み方です。`distanceRange` は生成時と同じ正の値を指定します。拡大率を掛け直す必要はありません。
- `source`：読み取るテクセルの範囲です。例では余白を含む画像全体です。
- `destination`：論理座標で指定する描画先です。幅と高さを 4 倍にすると、円の半径も 10 から 40 に変わります。縦横で別々の倍率にすると楕円になります。
- `paint`：復元した形に使う塗りです。色を変えるだけなら距離場は作り直しません。

## 角のある記号と文字

`Sdf` は `R8Unorm` の 1 チャンネルを読みます。鋭い角を残したい場合は、辺ごとの距離を RGB に分けて記録する `Msdf` や、さらにアルファに実距離を持つ `Mtsdf` を使えます。どちらも `Rgba8Unorm` を使い、この命令の標準描画では RGB の中央値から輪郭を復元します。アルファは絵の不透明度ではありません。

`DrawDistanceField` は文字列を受け取ったり、フォントから距離場を生成したりはしません。文字を並べ、字形を画像にまとめて配置する処理は[文字システムと文字描画](../text-browser.md)を参照してください。

[被覆率を直接指定する](mask.md) ／ [距離場の入力形式](../../../../src/Graphics/Lumyte.Graphics.Drawing2D/Model/DistanceField2D.cs)
