# 順番に動かす・同時に動かす（Sequence・Parallel）

荷物を右上に運びます。先に右へ運んでから持ち上げるのか、斜めに持ち上げるのか。横移動と上昇のデータは変えずに、並べ方を変えます。

## 動きを比べる

スライダーを 0.5 秒に合わせて切り替え、荷物の高さを比べてください。次は 1 秒まで進めましょう。順番に動かすと右下で曲がり、同時に動かすと右上ですでに待っています。

<!-- lumyte:example id=sequence kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Animation;
using Lumyte.Core.Time;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using static Lumyte.Animation.ComposeAnimation;

var duration = Duration.FromSeconds(2);
var x = AnimationChannel<float>.Create();
var y = AnimationChannel<float>.Create();
var second = Duration.FromSeconds(1);
var right = Track<float>(x, new Tween<float>(0, 240, second, AnimationInterpolators.Float, AnimationEasing.Linear));
var up = Track<float>(y, new Tween<float>(0, 112, second, AnimationInterpolators.Float, AnimationEasing.Linear));
var serial = Paused(Timeline()[Sequence()[right, up]].Build());
var together = Paused(Timeline()[Sequence()[Parallel()[right, up], Delay(second)]].Build());
var output = new AnimationOutput();

AnimationPlayback Paused(AnimationTimeline clip)
{
    var player = new AnimationPlayback(new ManualClock(), clip);
    player.Play();
    player.Pause();
    return player;
}

Vector2 Sample(Duration time, bool simultaneous)
{
    var player = simultaneous ? together : serial;
    player.Seek(time);
    output.Clear();
    player.Update(output, []);
    output.TryGet(x, out float dx);
    output.TryGet(y, out float dy);
    return new(dx, dy);
}

void Draw(Canvas2D canvas, Vector2 value)
{
    canvas.FillRect(new Rect2D(40, 144, 240, 2), SRgba<float>.SkyBlue);
    canvas.FillRect(new Rect2D(279, 32, 2, 114), SRgba<float>.SkyBlue);
    for (int i = 0; i <= 16; i++)
        canvas.FillCircle(new Vector2(40 + 15 * i, 144 - 7 * i), 2, SRgba<float>.White);
    float left = 24 + value.X;
    float top = 128 - value.Y;
    canvas.FillRoundedRect(new Rect2D(left, top, 32, 32), 5, SRgba<float>.Orange);
    canvas.FillRect(new Rect2D(left + 13, top, 6, 15), SRgba<float>.White);
}

return MotionPreview.Create(duration, 0, "同時に動かす", Sample, Draw,
    value => $"右 {value.X:F0} ・ 上 {value.Y:F0}");
```

<!-- lumyte:verify -->
```csharp
var controls = example.Timeline ?? throw new InvalidOperationException("Missing transport.");
controls.Seek(0.5);
var before = example.Snapshot.Position;
controls.SetOption!(true);
var after = example.Snapshot.Position;
if (before != new Vector2(120, 0) || after != new Vector2(120, 56))
    throw new InvalidOperationException("Unexpected sequence comparison.");
controls.Seek(2);
if (example.Snapshot.Position != new Vector2(240, 112))
    throw new InvalidOperationException("Expected delivery.");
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

## 長さを先に計算する

- `Sequence()[right, up]` は直列です。先の子が終わるところから次が始まるので、1 + 1 = 2 秒です。
- `Parallel()[right, up]` は並列です。同じ時刻に始まり、最長の子が終わるまでなので 1 秒です。比較のため、この後に `Delay(second)` を加えて 2 秒にそろえました。
- `Timeline()` 直下の子も並列です。待ってから動かしたいときは、待ち時間と動きを **同じ Sequence の中** に置きます。

## 未開始と終了後の値

直列の最初の 1 秒は `up` が未開始です。`TryGet` が失敗したときの既定値 0 を高さに使っています。逆に 1 秒以降の横移動は既定で終点を保持するので、上昇中も荷物は左に戻りません。

この見本では再生を一時停止し、選んだ時刻を `Seek` と `Update` で読みます。通過した時点で音を出すには [マーカー](markers.md) のように時計を進めます。

## チャレンジ：同時に始めて、一方だけ待たせる

横移動の 0.5 秒後に上昇を始めたい場合、どこに待ち時間を入れますか。

<!-- docs:hint -->

上昇だけを短い直列にします。

<!-- docs:answer -->

`Parallel()[right, Sequence()[Delay(Duration.FromSeconds(0.5)), up]]` とします。全体は 1.5 秒なので、2 秒で比較するにはさらに 0.5 秒待ちます。

<!-- docs:end -->

次へ：[開始時刻をずらす](stagger.md) ／ [終了後に値を手放す](fill.md)
