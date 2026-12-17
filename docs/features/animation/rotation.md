# 向きを滑らかに変える（Quaternion）

方位計の針を 350° から 10° へ動かします。角度を数値として読めば差は −340° ですが、向きの差はわずか 20° です。

## 動きを比べる

スライダーを 1 秒に合わせ、針が右を向くのを確認してから「角度をそのまま補間」をオンにしてください。針が反対を向きます。「先頭」から再生すると通る方向の違いが分かります。

<!-- lumyte:example id=rotation kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Animation;
using Lumyte.Core.Time;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

var duration = Duration.FromSeconds(2);
Quaternion Turn(float degrees) =>
    Quaternion.CreateFromAxisAngle(Vector3.UnitZ, degrees * (MathF.PI / 180));
var facing = new Tween<Quaternion>(Turn(350), Turn(10), duration,
    AnimationInterpolators.Quaternion, AnimationEasing.Linear);
var angle = new Tween<float>(350, 10, duration, AnimationInterpolators.Float, AnimationEasing.Linear);

Vector2 Sample(Duration time, bool numeric)
{
    var q = numeric ? Turn(angle.Sample(time)) : facing.Sample(time);
    return Vector2.Transform(Vector2.UnitX, q);
}

void Draw(Canvas2D canvas, Vector2 value)
{
    var center = new Vector2(160, 90);
    for (int i = 0; i < 12; i++)
    {
        float a = i * MathF.PI / 6;
        canvas.FillCircle(center + new Vector2(MathF.Cos(a), MathF.Sin(a)) * 74, 3, SRgba<float>.SkyBlue);
    }
    for (int i = 0; i < 16; i++)
        canvas.FillCircle(center + value * (4 * i), 5, SRgba<float>.Orange);
    canvas.FillCircle(center, 9, SRgba<float>.White);
    canvas.FillCircle(center + value * 60, 9, SRgba<float>.Orange);
}

return MotionPreview.Create(duration, 0, "角度をそのまま補間", Sample, Draw,
    value => $"向き ({value.X:F2}, {value.Y:F2})");
```

<!-- lumyte:verify -->
```csharp
var controls = example.Timeline ?? throw new InvalidOperationException("Missing transport.");
controls.Seek(1);
var before = example.Snapshot.Position;
controls.SetOption!(true);
var after = example.Snapshot.Position;
if (before.X < 0.999f || after.X > -0.999f)
    throw new InvalidOperationException("Unexpected rotation comparison.");
controls.SetOption(false);
controls.Seek(0);
example.Click();
example.Advance(Vector2.Zero, 0.05f);
if (!example.IsPlaying || controls.Position() <= 0 || example.Record().Count == 0)
    throw new InvalidOperationException("Expected animation frames.");
controls.Seek(2);
if (example.IsPlaying || example.Record().Count == 0)
    throw new InvalidOperationException("Expected a paused final frame.");
```

## 何を補間するかを先に決める

`AnimationInterpolators.Quaternion` は単位クォータニオンを球面線形補間します。ここでは Z 軸のまわりの回転を作り、単位ベクトル (1, 0) を回しています。向きの中間はほぼ (1, 0) です。

一方、角度の中間は (350 + 10) / 2 = 180° なので、左の (−1, 0) を向きます。回転数を指定して何周も回すリールなら、角度を 0° から 720° のように補間し、最後に向きへ変換する方が適切です。

## 入力と座標系

回転は正規化済みの値を渡します。成分がすべて 0 の `default(Quaternion)` は無回転ではありません。無回転には `Quaternion.Identity` を使います。`CreateFromAxisAngle` の角度はラジアンです。画面は下向きに Y が増えるので、正の回転が時計回りに見えます。

次へ：[座標を回転する](../graphics/drawing2d/transform.md) ／ [二つの動きを混ぜる](blend.md)
