# 座標変換：中心を決めて回す

プレイヤーの向きを変えても、回転の中心は同じ場所に残します。白い点は画面の中心です。

## Playground

`degrees` で角度、`zoom` で拡大率、`mirror` で左右の反転を変更します。反転をオフにしてプレビューをクリックすると、その方向を向きます。右向きが 0 度です。

## コードと操作例

<!-- lumyte:example id=transform kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

int degrees = -25;
float zoom = 1;
bool mirror = false;

void Draw(Canvas2D canvas)
{
    canvas.FillRect(new Rect2D(0, 0, 320, 180), new SRgba<float>(0.05f, 0.12f, 0.2f, 1));
    canvas.Save();
    canvas.Translate(new Vector2(160, 90));
    canvas.Rotate(degrees * MathF.PI / 180);
    canvas.Scale(new Vector2(mirror ? -zoom : zoom, zoom));
    canvas.FillRoundedRect(new Rect2D(-42, -12, 65, 24), 6, SRgba<float>.SkyBlue);
    var head = new PathBuilder2D();
    head.MoveTo(new Vector2(14, -30));
    head.LineTo(new Vector2(54, 0));
    head.LineTo(new Vector2(14, 30));
    head.Close();
    canvas.FillPath(head.Build(), SRgba<float>.Orange);
    canvas.Restore();
    canvas.FillCircle(new Vector2(160, 90), 4, SRgba<float>.White);
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(new Vector2(degrees, zoom), SRgba<float>.Orange, revision),
    pointerMove: p =>
    {
        degrees = (int)MathF.Round(MathF.Atan2(p.Y - 90, p.X - 160) * 180 / MathF.PI);
        revision++;
    },
    caption: () => $"角度 {degrees}° ・ {zoom} 倍");
```

<!-- lumyte:verify -->
```csharp
example.MovePointer(new Vector2(160, 162));
if (example.Snapshot.Position.X != 90 || example.Record().Count != 4) throw new InvalidOperationException("Down direction");
```

## 命令の順と点が動く順

矢印の先端をローカル座標 (54, 0) とします。`Translate` → `Rotate` → `Scale` の順に呼ぶと、点には **拡縮 → 回転 → 移動** の順で作用します。`Rotate` はラジアンを受け取り、Y が下向きの画面では正の角度が時計回りです。

`Save` の後で座標系を変え、白い点を描く前に `Restore` します。これを忘れると、画面座標で置いたはずの点にまで変換が掛かります。

## チャレンジ：先端の位置

`mirror` をオフ、倍率を 1、角度を 90 度にすると先端はどこに来るでしょうか。

<!-- docs:hint -->

まず (54, 0) を原点のまわりで時計回りに回し、最後に中心の座標を足します。

<!-- docs:answer -->

(0, 54) に (160, 90) を足して (160, 144) です。反転をオンにすると逆側の (160, 36) に来ます。

<!-- docs:end -->

次へ：[動く図形を固定した窓で切り抜く](clip.md) ／ [入力から移動まで](../../game/movement.md)
