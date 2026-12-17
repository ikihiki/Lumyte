# 描画 Playground：色と大きさ

左の白い円を基準に、右の円だけを変えます。横に動かすと半径が 8〜52 に変わり、クリックすると水色とオレンジが切り替わります。画面の下には、現在の値を使った呼び出しが表示されます。

<!-- lumyte:example id=paint kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

Vector2 center = new(236, 90);
int radius = 30;
int revision = 0;
bool warm = false;
SRgba<float> Color() => warm ? SRgba<float>.Orange : SRgba<float>.SkyBlue;
return new DrawingExample2D(
    record: canvas =>
    {
        canvas.FillRect(new Rect2D(0, 0, 320, 180), new SRgba<float>(0.05f, 0.12f, 0.2f, 1));
        canvas.FillCircle(new Vector2(84, 90), 30, SRgba<float>.White);
        canvas.FillCircle(center, radius, Color());
    },
    snapshot: () => new DrawingExampleState(center, Color(), revision),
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

## 何が変わったか

`FillCircle` の第 1 引数は中心、第 2 引数は半径、第 3 引数は塗り色です。半径を 2 倍にすると、直径は 2 倍、面積は 4 倍になります。色だけを比べるときはポインターを中央に置き、Space で切り替えます。

背景を先に記録するのは、後の塗りで円を隠さないためです。`SRgba<float>` に 8 ビットの 255 を直接渡さず、[0〜1 に正規化](../../mathematics/README.md)します。

次へ：[文字・画像・SVG を重ねる](../rendering.md) ／ [時間で動かす](../../animation/easing.md)
