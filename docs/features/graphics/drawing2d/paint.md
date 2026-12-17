# 円を塗る（FillCircle）

`FillCircle` は中心と半径で円を描きます。コインや地図上のマーカーなど、位置を動かさずに大きさだけを変えたいときに使います。

## Playground

左の白い円は半径 30 の見本です。`radius` で右の円の半径を 8〜52 に変え、`warm` で水色とオレンジを切り替えます。プレビューをクリックすると、横位置で半径が決まり、色も交互に変わります。

<!-- lumyte:example id=paint kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

int radius = 30;
bool warm = false;

void Draw(Canvas2D canvas)
{
    canvas.FillRect(new Rect2D(0, 0, 320, 180), new SRgba<float>(0.05f, 0.12f, 0.2f, 1));
    var center = new Vector2(236, 90);
    canvas.FillCircle(new Vector2(84, 90), 30, SRgba<float>.White);
    canvas.FillCircle(center, radius, warm ? SRgba<float>.Orange : SRgba<float>.SkyBlue);
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(new Vector2(236, 90), warm ? SRgba<float>.Orange : SRgba<float>.SkyBlue, revision),
    pointerMove: p =>
    {
        radius = (int)Math.Clamp(MathF.Round(8 + 44 * p.X / 320), 8, 52);
        revision++;
    },
    click: () => { warm = !warm; revision++; },
    caption: () => $"canvas.FillCircle(center, {radius}, SRgba<float>.{(warm ? "Orange" : "SkyBlue")});");
```

<!-- lumyte:verify -->
```csharp
example.MovePointer(Vector2.Zero);
if (example.Caption?.Contains("8,", StringComparison.Ordinal) != true) throw new InvalidOperationException("Minimum radius");
example.Click();
example.MovePointer(new Vector2(320, 90));
if (example.Caption != "canvas.FillCircle(center, 52, SRgba<float>.Orange);" || example.Record().Count != 3) throw new InvalidOperationException("Color or size");
```

## 引数

`FillCircle(center, radius, color)` の `center` は中心の座標を表す `Vector2` です。`radius` は直径ではなく、中心から円周までの距離です。0 以上の有限値を指定します。

`color` は `SRgba<float>` です。`FillCircle(center, radius, paint)` を使えば、単色の代わりに `PaintGraph2D` で中心から外へ色を変えることもできます。

## 半径と見た目の大きさ

`radius` を 15 にすると、右の円の直径は左の半分、面積は 4 分の 1 になります。数値の大きさを円の面積で表すなら、値を 2 倍にするときは半径を √2 倍にします。

円を幅 60 の正方形に収める場合、半径は 30 です。左上が (54, 60) なら、X と Y に 30 ずつ足した (84, 90) が中心です。[矩形](rect.md)と同じ左上の座標を渡すと、左と上に半径分ずれます。

## 色と透明度

同じ場所をもう一度クリックすると、半径を保ったまま色だけを比べられます。`SRgba<float>` には赤・緑・青・アルファをそれぞれ 0〜1 で渡します。8 ビットの色なら 255 で割って[正規化](../../mathematics/README.md)します。

アルファを 0.5 にすると先に描いた背景が透けます。RGB は半分にせず、元の値のまま渡します。

次へ：[線分を引く](line.md) ／ [放射状のグラデーション](gradients.md) ／ [時間で動かす](../../animation/easing.md)
