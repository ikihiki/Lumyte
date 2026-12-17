# 値を受け取って使う（Channel・Output）

「コインを 100 まで移動する」と「移動中のラベルを変える」を同期します。数値と文字列を同じ再生から取り出せます。受け取った値を何に使うかはアプリが決めます。

## 1 ステップずつ試す

「0.5 秒進める」を 2 回押してください。位置が 50 でも表示は「移動中」のままです。次に「別のキーで読む」を押し、位置 0 と、値そのものがない状態を比べます。

<!-- lumyte:example id=channels kind=signals -->
```csharp
using Lumyte.Animation;
using Lumyte.Core.Time;
using static Lumyte.Animation.ComposeAnimation;

var clock = new ManualClock();
var duration = Duration.FromSeconds(1);
var x = AnimationChannel<float>.Create();
var other = AnimationChannel<float>.Create();
var label = AnimationChannel<string>.Create();
var travel = new Tween<float>(0, 100, duration, AnimationInterpolators.Float, AnimationEasing.Linear);
var status = Curve<string>(duration, AnimationInterpolators.Step<string>())[
    new AnimationKey<string>(Duration.Zero, "移動中"),
    new AnimationKey<string>(duration, "到着")];
var clip = Timeline()[Track<float>(x, travel), SourceTrack<string>(label, status)].Build();
var player = new AnimationPlayback(clock, clip);
var output = new AnimationOutput();
bool different = false;
player.Play();
player.Update(output, []);

preview.Text("位置", () => output.TryGet(different ? other : x, out float v) ? v.ToString("F0") : "なし");
preview.Text("表示", () => output.TryGet(label, out string? text) ? text : "なし");
preview.Button("0.5 秒進める", () =>
{
    clock.Advance(Duration.FromSeconds(0.5));
    output.Clear();
    player.Update(output, []);
});
preview.Button("別のキーで読む", () => different = !different);
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("0.5 秒進める");
if (!output.TryGet(x, out float p) || p != 50 || !output.TryGet(label, out string? text) || text != "移動中")
    throw new InvalidOperationException("Expected two distinct channels.");
preview.Invoke("0.5 秒進める");
preview.Invoke("別のキーで読む");
if (!different || output.TryGet(other, out _) || !output.TryGet(label, out text) || text != "到着")
    throw new InvalidOperationException("Expected arrival and an absent channel.");
```

## 出力の受け皿は同じものを渡す

`AnimationChannel<float>.Create()` は型の付いた取り出し用のキーを作ります。同じ型でも `x` と `other` は別物です。トラックを組むときと読むときで同じインスタンスを共有します。毎フレームキーを作り直すと値が見つかりません。

`AnimationOutput` はその更新で書かれた結果の入れ物です。再利用するときは `Clear()` してから `Update` し、`TryGet` の戻り値で取得できたか判定します。取得に失敗したときに以前の表示を保つか、通常の位置に戻すかもアプリの仕事です。

## Track と SourceTrack

- `Track<T>` は `Tween<T>` のように、すでに `IAnimationSource<T>` として読めるものを受け取ります。
- `SourceTrack<T>` は `Curve` などの定義を受け取り、`Timeline().Build()` の段階で中身を組み立てます。値のソースを定義の中で再利用するときは `Sampled<T>` で包みます。
- 文字列の間を数値のように補間できないため、ここでは [Step](hold.md) を指定しています。

## 独自のデータを扱うには

変えたいものに合わせて、差し替える場所を選びます。

- **値の型**：たとえば位置と倍率を持つポーズ型を 2 点間で混ぜるなら、[`IAnimationInterpolator<T>`](../../../src/Animation/Lumyte.Animation/IAnimationInterpolator.cs) の `Interpolate(from, to, amount)` にその計算を書きます。入力の制約は `Validate` で検査します。時間ベジェでは `amount` が 0〜1 を外れることがあるため、倍率などの許容範囲も考えます。
- **時間の進み方**：座標と倍率で同じ加速を使いたければ、値を混ぜる側ではなく [`IAnimationTiming`](../../../src/Animation/Lumyte.Animation/IAnimationTiming.cs) の `Transform` を実装し、[開始キーの Timing](timing.md) に指定します。
- **時刻から値を求める方法**：記録済みの走行データを読むなら、[`IAnimationSource<T>`](../../../src/Animation/Lumyte.Animation/IAnimationSource.cs) で `Duration` と `Sample(time)` を提供し、`Track` につなげます。シークや逆再生でも同じ時刻から同じ結果を得られるようにします。

関連：[同時に動かす](sequence.md) ／ [いつまで値を受け取るか](fill.md) ／ [2 本の値を混ぜる](blend.md)
