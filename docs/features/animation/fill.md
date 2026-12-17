# 終点に残す・手放す（Hold・Release）

1 秒の演出のあと、アニメーションから位置を受け取り続けるか、通常の操作に戻すかを決めます。全体の再生時間を 2 秒にして、短い動きが終わった後を観察します。

## 1 ステップずつ試す

「0.5 秒進める」を 2 回押します。両方とも 100 になったら、「同じ時刻で更新」を押してください。1 秒のまま Release だけが「なし」に変わります。

<!-- lumyte:example id=fill kind=signals -->
```csharp
using Lumyte.Animation;
using Lumyte.Core.Time;
using static Lumyte.Animation.ComposeAnimation;

var clock = new ManualClock();
var keep = AnimationChannel<float>.Create();
var release = AnimationChannel<float>.Create();
var move = new Tween<float>(0, 100, Duration.FromSeconds(1), AnimationInterpolators.Float, AnimationEasing.Linear);
var clip = Timeline()[
    Track<float>(keep, move, fill: AnimationFillMode.Hold),
    Track<float>(release, move, fill: AnimationFillMode.Release),
    Delay(Duration.FromSeconds(2))].Build();
var player = new AnimationPlayback(clock, clip);
var output = new AnimationOutput();
void Read()
{
    output.Clear();
    player.Update(output, []);
}
string Value(AnimationChannel<float> key) => output.TryGet(key, out float v) ? v.ToString("F0") : "なし";

player.Play();
Read();
preview.Text("時刻", () => player.Position.TotalSeconds);
preview.Text("Hold", () => Value(keep));
preview.Text("Release", () => Value(release));
preview.Button("0.5 秒進める", () => { clock.Advance(Duration.FromSeconds(0.5)); Read(); });
preview.Button("同じ時刻で更新", Read);
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("0.5 秒進める");
preview.Invoke("0.5 秒進める");
if (Value(release) != "100" || Value(keep) != "100")
    throw new InvalidOperationException("Missing endpoint.");
preview.Invoke("同じ時刻で更新");
if (Value(release) != "なし" || Value(keep) != "100")
    throw new InvalidOperationException("Expected a released channel.");
```

## 終点を通過した更新だけに注目する

既定の `AnimationFillMode.Hold` は短いトラックの終了後も終点の値を出します。`Release` は前向きに終点をまたいだ更新で最後の値を 1 回出し、その後は出力しません。`Seek` で終点へ飛んだ場合は通過ではありません。

「なし」は 0 が返ったという意味ではなく、`TryGet` が `false` になった状態です。描画側で `if (output.TryGet(release, out float x))` と判定し、値がないフレームはゲーム側の位置を使うと操作へ自然に戻せます。

## もう一つの Hold

[AnimationKey.Hold](hold.md) は **次のキーまで** 値を変えない指定です。ここでの `fill` は **トラックが終わった後** の話です。前半の移動速度は両方で同じになります。

関連：[出力を読む](channels.md) ／ [繰り返す範囲](loop.md)
