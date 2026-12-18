# 出発と到着の速度を決める（Hermite）

同じ高さから飛び出して同じ高さに戻るボールを作ります。頂点のキーを打つ代わりに、出発と到着の速度を指定します。

## 動きを比べる

スライダーを 1 秒に合わせて「初速を半分にする」をオンにしてください。始点と終点は同じですが、頂点の高さが 100 から 50 になります。

<!-- lumyte:example id=hermite kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Animation;
using Lumyte.Core.Time;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

var duration = Duration.FromSeconds(2);
AnimationHermiteCurve<float> Bounce(float speed) => new(duration,
    [new(Duration.Zero, 0, 0, speed), new(duration, 0, -speed, 0)],
    AnimationHermiteInterpolators.Float);

var full = Bounce(200);
var soft = Bounce(100);
Vector2 Sample(Duration time, bool slow) =>
    new(32 + 128 * (float)time.TotalSeconds, (slow ? soft : full).Sample(time));

void Draw(Canvas2D canvas, Vector2 value)
{
    canvas.FillRect(new Rect2D(16, 151, 288, 3), SRgba<float>.White);
    for (int i = 0; i <= 20; i++)
    {
        var time = Duration.FromSeconds(i / 10d);
        float x = 32 + i * 12.8f;
        canvas.FillCircle(new Vector2(x, 138 - full.Sample(time)), 2, SRgba<float>.SkyBlue);
        canvas.FillCircle(new Vector2(x, 138 - soft.Sample(time)), 2, SRgba<float>.White);
    }
    canvas.FillCircle(new Vector2(value.X, 138 - value.Y), 13, SRgba<float>.Orange);
}

return MotionPreview.Create(duration, 0, "初速を半分にする", Sample, Draw,
    value => $"X = {value.X:F0} ・ 高さ {value.Y:F1}");
```

<!-- lumyte:verify -->
```csharp
var controls = example.Timeline ?? throw new InvalidOperationException("Missing transport.");
controls.Seek(1);
var before = example.Snapshot.Position;
controls.SetOption!(true);
var after = example.Snapshot.Position;
if (before.Y != 100 || after.Y != 50)
    throw new InvalidOperationException("Unexpected hermite comparison.");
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

## 接線は 1 秒あたりの変化量

`AnimationHermiteKey<T>` の引数は時刻、値、入ってくる接線、出ていく接線の順です。一区間には左キーの `OutgoingTangent` と右キーの `IncomingTangent` が使われます。この例は高さが増える向きに +200 で出発し、−200 で着地します。切り替えると両方の大きさを半分にします。

区間の秒数は補間器が掛けるため、接線を先に区間長で掛けたり、フレーム数で割ったりしません。2 秒の中間なら高さは 200 × 2 / 4 = 100 です。

## 二つの区間をつなぐ

中間キーの出入りの接線を同じにすると、そこで速度がつながります。頂点で一度止まるなら両方を 0 にし、床で弾むなら入る接線を負、出る接線を正にします。`Vector2` の場合は X と Y の速度を一緒に渡せます。

次へ：[キーフレームで高さを指定する](keyframes.md) ／ [回転を補間する](rotation.md)
