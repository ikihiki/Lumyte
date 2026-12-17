# マスクに色を付ける（DrawCoverageMask）

`DrawCoverageMask` は「どこをどれだけ塗るか」を画像から読み、「何色で塗るか」を別に指定します。同じアイコンを通常時と選択時で色分けするときに、色違いの画像を持つ必要がありません。

## Playground

左から 0、64、128、192、255 の濃度を拡大した図です。`maskLevel` で中央の値を変えます。`warm` を切り替えるかクリックすると、形を変えずに塗りだけを交換します。

<!-- lumyte:example id=mask kind=drawing2d -->
```csharp
using System.Linq;
using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

int maskLevel = 128;
bool warm = true;

var texture = new PreviewTexture2D(256, 1, TextureFormat.R8Unorm,
    Enumerable.Range(0, 256).Select(i => (byte)i).ToArray(), FilterMode.Nearest);

void Draw(Canvas2D canvas)
{
    var mask = new CoverageImage2D(texture.View, texture.Sampler);
    var paint = PaintGraph2D.Solid(warm ? SRgba<float>.Orange : SRgba<float>.SkyBlue);
    canvas.FillRect(new Rect2D(8, 76, 304, 28), new SRgba<float>(0.42f, 0.52f, 0.62f, 1));

    int[] levels = [0, 64, maskLevel, 192, 255];
    for (int i = 0; i < levels.Length; i++)
    {
        var source = new Rect2D(levels[i], 0, 1, 1);
        var destination = new Rect2D(20 + 56 * i, 30, 56, 120);
        canvas.DrawCoverageMask(mask, source, destination, paint);
    }
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(new Vector2(maskLevel, 90), warm ? SRgba<float>.Orange : SRgba<float>.SkyBlue, revision),
    click: () => { warm = !warm; revision++; },
    texture: texture);
```

<!-- lumyte:verify -->
```csharp
if (example.Texture?.Pixels.Span[128] != 128 || example.Snapshot.Color != SRgba<float>.Orange)
    throw new InvalidOperationException("Orange mask");
example.Click();
if (example.Snapshot.Color != SRgba<float>.SkyBlue) throw new InvalidOperationException("Blue mask");
```

## マスクと塗りを分ける

[PreviewTexture2D](../../../../samples/Lumyte.Documentation.Runner/Host/Shared/PreviewTexture2D.cs) が濃度 0 から 255 の画像を `R8Unorm` で一度だけ転送します。見本ではその中の 5 か所を `Nearest` で拡大するため、スライダーを動かしても画像を作り直しません。

- `mask`：被覆率を 1 画素 1 バイトで持つ画像です。色空間の変換は行わず、RGBA 画像のアルファを自動で取り出すこともありません。
- `source`：マスクのどこを読むかをテクセル単位で指定します。ここでは毎回 1 画素を選びます。
- `destination`：塗る範囲を論理座標で指定します。ここでは各画素を幅 56 に拡大します。
- `paint`：マスクを通して見せる塗りです。単色のほか、論理座標に合わせた[グラデーション](gradients.md)も使えます。

## 背景の透け方を読む

値が 0 の左端では背景だけが見えます。255 の右端は塗りをそのまま通します。中央を 128 にすると塗りの約半分を通すため、背景の帯が透けます。塗り自体の不透明度も 0.5 なら、中央のアルファは `128 / 255 × 0.5` で約 0.25 です。

## 色を変えるときと形を変えるとき

色だけを変える場合は同じ `mask` に新しい `paint` を渡します。形を変える場合はマスク自体を差し替えます。CPU の配列だけを書き換えても転送済みのマスクは変わりません。GPU が使用中のテクスチャ、ビュー、サンプラーは解放しないでください。

[色を含む画像を描く](image.md) ／ [距離から輪郭を復元する](distance-field.md) ／ [マスクの転送と描画例](../../../../tests/Graphics/Lumyte.Graphics.Tests/Shared/Drawing2DTests.cs)
