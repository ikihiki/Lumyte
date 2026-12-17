# キーフレームでジャンプを作る（AnimationCurve）

右へ進むボールを、1 秒で跳び上がって、もう 1 秒で着地させます。横の移動は等速のままにして、高さだけを 3 点で指定します。

## 動きを比べる

「実行」してスライダーを 1 秒に合わせると、ボールが頂点に来ます。「高く跳ぶ」をオンにすると、X は 160 のまま高さが 56 から 112 に変わります。「先頭」→「再生」で全体を見て、0.5 秒と 1.5 秒の高さを比べましょう。

<!-- lumyte:example id=keyframes kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Animation;
using Lumyte.Core.Time;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

var duration = Duration.FromSeconds(2);
AnimationCurve<float> Jump(float peak) => new(duration,
    [new(Duration.Zero, 0), new(Duration.FromSeconds(1), peak), new(duration, 0)],
    AnimationInterpolators.Float);

var low = Jump(56);
var high = Jump(112);
var move = new Tween<float>(32, 288, duration, AnimationInterpolators.Float, AnimationEasing.Linear);

Vector2 Sample(Duration time, bool higher) =>
    new(move.Sample(time), (higher ? high : low).Sample(time));

void Draw(Canvas2D canvas, Vector2 value)
{
    canvas.FillRect(new Rect2D(16, 155, 288, 3), SRgba<float>.SkyBlue);
    for (int y = 26; y <= 138; y += 28)
        canvas.FillRect(new Rect2D(157, y, 6, 2), SRgba<float>.White);
    canvas.FillRoundedRect(new Rect2D(value.X - 18, 151, 36, 4), 2, SRgba<float>.SkyBlue);
    canvas.FillCircle(new Vector2(value.X, 138 - value.Y), 16, SRgba<float>.Orange);
    canvas.FillCircle(new Vector2(value.X - 5, 133 - value.Y), 4, SRgba<float>.White);
}

return MotionPreview.Create(duration, 0, "高く跳ぶ", Sample, Draw,
    value => $"X = {value.X:F0} ・ 高さ {value.Y:F0}");
```

<!-- lumyte:verify -->
```csharp
var controls = example.Timeline ?? throw new InvalidOperationException("Missing transport.");
controls.Seek(1);
var before = example.Snapshot.Position;
controls.SetOption!(true);
var after = example.Snapshot.Position;
if (before != new Vector2(160, 56) || after != new Vector2(160, 112))
    throw new InvalidOperationException("Unexpected keyframes comparison.");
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

## 端点だけでは足りないとき

`Tween<float>` は出発と到着の 2 値をつなぎます。高さの始点と終点を両方 0 にすると、地面から離れません。`AnimationKey<float>` で途中の「1 秒で高さ 56」を加えると、前半は上昇、後半は下降になります。

- `duration` は曲線全体の長さです。キーは 1 個以上、時刻は 0 以上、全体の長さ以下で、重複しない昇順に並べます。
- `Sample(time)` は開始からの経過時間を受け取ります。最初のキーより前と最後のキーより後は、曲線の時間範囲内なら一番近い端の値を保ちます。
- `AnimationInterpolators.Float` は隣り合う値の間を直線で結びます。低い方の 0.5 秒と 1.5 秒はどちらも 28 です。

## 表示の向きは描画で決める

高さは上向きを正にしました。画面の Y は下向きに増えるので、描くときだけ `138 - value.Y` とします。これで「高くする」ために小さい値を指定する必要がありません。

この例の頂点では速度が急に反転します。空中でゆっくり向きを変えたいときは [Hermite](hermite.md) で頂点の傾きを 0 にできます。

## チャレンジ：頂点を早める

高さ 56 の頂点を 0.5 秒に移すと、1 秒の高さはいくつですか。

<!-- docs:hint -->

下降に使える時間は 1.5 秒です。

<!-- docs:answer -->

下降の 3 分の 1 が済むので、56 × 2 / 3 ≒ 37.3 です。`Jump` の中央のキーだけを `Duration.FromSeconds(0.5)` に変えます。

<!-- docs:end -->

次へ：[値を途中で変えない](hold.md) ／ [時間の進みを変える](timing.md) ／ [曲線に沿って動かす](path.md)
