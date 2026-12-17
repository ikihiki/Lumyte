# 動きを止めて巻き戻す（TimeRemap）

2 秒の移動を 3 秒の演出に使います。前半に一気に進んで、決めポーズで止まり、最後に元へ戻ります。元の移動データは書き換えません。

## 動きを比べる

下の青は 3 秒かけて等速で進む目印です。スライダーを 1.5 秒に合わせてスイッチを入れると、上のオレンジだけが右端に移ります。1〜2 秒の間でスライダーを動かして、どちらが止まっているか確かめてください。

<!-- lumyte:example id=remap kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Animation;
using Lumyte.Core.Time;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

var duration = Duration.FromSeconds(3);
var length = Duration.FromSeconds(2);
var travel = new Tween<float>(40, 280, length, AnimationInterpolators.Float, AnimationEasing.Linear);
var map = new AnimationCurve<Duration>(duration,
    [new(Duration.Zero, Duration.Zero), new(Duration.FromSeconds(1), length),
     new(Duration.FromSeconds(2), length), new(duration, Duration.Zero)],
    AnimationInterpolators.Duration);
var replay = new AnimationTimeRemap<float>(travel, map);

Vector2 Sample(Duration time, bool remap)
{
    float reference = travel.Sample(Duration.FromSeconds(time.TotalSeconds * 2 / 3));
    return new(remap ? replay.Sample(time) : reference, reference);
}

void Draw(Canvas2D canvas, Vector2 value)
{
    foreach (int y in new[] { 54, 126 })
    {
        canvas.FillRoundedRect(new Rect2D(38, y - 2, 244, 4), 2, SRgba<float>.SkyBlue);
        for (int x = 40; x <= 280; x += 80)
            canvas.FillRect(new Rect2D(x - 1, y - 9, 2, 18), SRgba<float>.White);
    }
    canvas.FillCircle(new Vector2(value.X, 54), 16, SRgba<float>.Orange);
    canvas.FillCircle(new Vector2(value.Y, 126), 12, SRgba<float>.SkyBlue);
}

return MotionPreview.Create(duration, 0, "早送り・停止・巻き戻し", Sample, Draw,
    value => $"上 X = {value.X:F0} ・ 下 X = {value.Y:F0}");
```

<!-- lumyte:verify -->
```csharp
var controls = example.Timeline ?? throw new InvalidOperationException("Missing transport.");
controls.Seek(1.5);
var before = example.Snapshot.Position;
controls.SetOption!(true);
var after = example.Snapshot.Position;
if (before != new Vector2(160, 160) || after != new Vector2(280, 160))
    throw new InvalidOperationException("Unexpected remap comparison.");
controls.Seek(3);
if (example.Snapshot.Position != new Vector2(40, 280))
    throw new InvalidOperationException("Expected reversed source.");
controls.SetOption(false);
controls.Seek(0);
example.Click();
example.Advance(Vector2.Zero, 0.05f);
if (!example.IsPlaying || controls.Position() <= 0 || example.Record().Count == 0)
    throw new InvalidOperationException("Expected animation frames.");
controls.Seek(3);
if (example.IsPlaying || example.Record().Count == 0)
    throw new InvalidOperationException("Expected a paused final frame.");
```

## 2 本の時計を区別する

`AnimationTimeRemap<T>` の 1 番目が読みたい値、2 番目が「どの時刻を読むか」を返すソースです。全体の長さは 2 番目の `map.Duration` で決まります。

- 再生 0〜1 秒 → 元の 0〜2 秒。元の動きを 2 倍速で読みます。
- 再生 1〜2 秒 → 元の 2 秒。時刻が同じなので右端で静止します。
- 再生 2〜3 秒 → 元の 2〜0 秒。時刻が小さくなり、左へ進みます。

## 速度ボタンとの違い

プレイヤーで 2 倍速にすると、静止区間を含む 3 秒の演出全体が半分の時間で終わります。`map` を変えると、演出の中の特定の区間だけを伸縮できます。

入力の時刻は元のソースの範囲内に収めます。たとえば 3 秒間見せたいからといって `map` の値に 3 秒を入れると、2 秒しかない `travel` を範囲外で評価してしまいます。

## チャレンジ：スローにしてから止める

最初の 1 秒で移動の半分まで進み、1 秒停止してから左端へ戻すには？

<!-- docs:hint -->

中央の 2 個のキーは同じ時刻を返します。

<!-- docs:answer -->

2 個の値を `length` から `Duration.FromSeconds(1)` に変えます。中央で停止し、最後のキーはそのままなので左端まで戻ります。

<!-- docs:end -->

関連：[逆再生と反復](reverse.md) ／ [2 本の動きを混ぜる](blend.md)
