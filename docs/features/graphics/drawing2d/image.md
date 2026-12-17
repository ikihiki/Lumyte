# 画像の一部を切り出して描く（DrawImage）

`DrawImage` は、1 枚の画像の指定範囲を、画面上の別の矩形に合わせて描きます。複数のアイコンを横に並べた画像から 1 個だけを取り出すときは、読み込み直さずに切り出す座標を変えます。

## Playground

左が 12 × 6 の画像、右が白線で選んだ 6 × 6 の拡大図です。`secondFrame` を切り替えるかクリックして「＋」と「×」を選び、`spriteSize` で右の表示サイズを変えます。

<!-- lumyte:example id=image kind=drawing2d -->
```csharp
using System.Collections.Generic;
using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

int spriteSize = 120;
bool secondFrame = false;

var texture = new PreviewTexture2D(12, 6, TextureFormat.Rgba8Srgb, SpritePixels(), FilterMode.Nearest);

static byte[] SpritePixels()
{
    string[] rows = ["..##..#....#", "..##...#..#.", "######..##..",
                     "######..##..", "..##...#..#.", "..##..#....#"];
    var pixels = new List<byte>();
    foreach (string row in rows)
    {
        for (int x = 0; x < row.Length; x++)
        {
            byte[] color = x < 6 ? [255, 165, 0, 255] : [135, 206, 235, 255];
            pixels.AddRange(row[x] == '#' ? color : new byte[] { 33, 61, 92, 255 });
        }
    }
    return pixels.ToArray();
}

void Draw(Canvas2D canvas)
{
    var image = new Image2D(texture.View, texture.Sampler, AlphaRepresentation2D.Straight);
    var source = new Rect2D(secondFrame ? 6 : 0, 0, 6, 6);
    var destination = new Rect2D(234 - spriteSize / 2f, 90 - spriteSize / 2f, spriteSize, spriteSize);
    canvas.DrawImage(image, new Rect2D(0, 0, 12, 6), new Rect2D(16, 60, 120, 60));
    canvas.FillRect(new Rect2D(16 + 10 * source.X, 126, 60, 3), SRgba<float>.White);
    canvas.DrawImage(image, source, destination);
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(new Vector2(secondFrame ? 6 : 0, 0), secondFrame ? SRgba<float>.SkyBlue : SRgba<float>.Orange, revision),
    click: () => { secondFrame = !secondFrame; revision++; },
    texture: texture);
```

<!-- lumyte:verify -->
```csharp
if (example.Texture?.Pixels.Length != 12 * 6 * 4 || example.Snapshot.Position.X != 0)
    throw new InvalidOperationException("First sprite");
example.Click();
if (example.Snapshot.Position.X != 6) throw new InvalidOperationException("Second sprite");
```

## テクスチャから描く

見本の `texture` は 2 コマのドット絵です。教材用の [PreviewTexture2D](../../../../samples/Lumyte.Documentation.Runner/Host/Shared/PreviewTexture2D.cs) が初回の描画前に一度だけ画素を転送します。アプリでは[読み込んだ画像](../../resources/images.md)のビューとサンプラーを使います。

- `image`：画像ファイル名ではなく、色を読み取るための `Image2D` です。`TextureUsage.Sampled` のテクスチャから、解像度の段階（ミップ）とレイヤーをそれぞれ 1 つだけ選んだ 2D ビューを使います。
- `source`：選んだミップ上の左上の座標、幅、高さです。単位はテクスチャの 1 画素（テクセル）で、範囲全体が画像内に収まる必要があります。
- `destination`：キャンバスの論理座標での左上の位置、幅、高さです。画像の縦横比を保つには、`source` と同じ縦横比を指定します。

## 切り出す場所と表示サイズ

「×」の左端は元画像の X = 6 です。`spriteSize` を 120 から 60 に下げても、`source.X` は 6 のままです。変わるのは 1 テクセルの表示幅で、20 から 10 になります。`destination` の幅だけを半分にすると絵が横につぶれます。

## 隣の絵の色が混ざるとき

ドット絵には、拡大時に近くの 1 画素を選ぶ `FilterMode.Nearest` が向きます。`FilterMode.Linear` は周囲の色を補間します。`source` は座標の対応を決めますが、補間で読み取る範囲をその内側だけには制限しません。隣の絵がにじむ場合は、絵の間に余白を設けるか、`ImagePattern2D` で範囲ごとに端の扱いを指定します。

## 透明度と画像の寿命

通常の色とアルファを別々に持つ画像には既定の `Straight` を使います。形式のデコード後に RGB がすでにアルファ倍されている場合は `Premultiplied` を指定します。`Image2D` は画素をコピーしません。ビュー、元のテクスチャ、サンプラーは GPU が使い終わるまで保持します。

[マスクで色を変える](mask.md) ／ [UI の画像部品](../../ui/components/image.md) ／ [画像の転送例（UploadAsync）](../../../../tests/Graphics/Lumyte.Graphics.Tests/Shared/Drawing2DTests.cs)
