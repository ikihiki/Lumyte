# クリップ：窓の中だけを描く

ミニマップの枠を動かさず、奥の景色だけをスクロールさせます。明るい部分が窓の内側です。

## Playground

`clipWidth` で窓の幅を、`offsetX` で奥の図形の位置を変えます。`diamond` で矩形からひし形へ切り替えます。クリックでも奥の図形を移動できます。

## コードと操作例

<!-- lumyte:example id=clip kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

int clipWidth = 160;
int offsetX = 0;
bool diamond = false;

void Draw(Canvas2D canvas)
{
    canvas.FillRect(new Rect2D(0, 0, 320, 180), new SRgba<float>(0.05f, 0.12f, 0.2f, 1));
    canvas.Save();
    float half = clipWidth / 2f;
    if (diamond)
    {
        var window = new PathBuilder2D();
        window.MoveTo(new Vector2(160, 20));
        window.LineTo(new Vector2(160 + half, 90));
        window.LineTo(new Vector2(160, 160));
        window.LineTo(new Vector2(160 - half, 90));
        window.Close();
        canvas.ClipPath(window.Build());
    }
    else
    {
        canvas.ClipRect(new Rect2D(160 - half, 20, clipWidth, 140));
    }

    canvas.FillRect(new Rect2D(0, 0, 320, 180), SRgba<float>.SkyBlue);
    canvas.Translate(new Vector2(offsetX, 0));
    canvas.FillCircle(new Vector2(160, 90), 48, SRgba<float>.Orange);
    canvas.Restore();
    canvas.FillRect(new Rect2D(36, 168, 248, 2), SRgba<float>.White);
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(new Vector2(160 + offsetX, 90), SRgba<float>.Orange, revision),
    pointerMove: p => { offsetX = Math.Clamp((int)p.X - 160, -100, 100); revision++; },
    caption: () => $"窓の幅 {clipWidth} ・ 移動 {offsetX}");
```

<!-- lumyte:verify -->
```csharp
example.MovePointer(new Vector2(280, 100));
if (example.Snapshot.Position.X != 260 || example.Record().Count != 4) throw new InvalidOperationException("Clip and translate");
```

## 先に固定するものを選ぶ

`ClipRect` と `ClipPath` は呼んだ時点の変換で範囲を決めます。この例では後から `Translate` するので、窓は中央に残ります。窓も一緒に動かすなら先に移動します。

複数回クリップすると共通部分だけが残ります。範囲を元に戻すには、切り抜く前に `Save` し、後で `Restore` します。一番下の白い線はこの外側で描いています。

次へ：[前景と背景を合成する](layers.md) ／ [地図をパンする](../../maps/browser.md)
