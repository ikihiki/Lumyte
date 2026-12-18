# スティックの急な変化を滑らかにする

方向が一度で切り替わるとカメラが急に動きます。入力の目標値を保ちながら表示へ渡す値だけを遅れて追従させます。

## Playground

「右へ倒す」→「100 ms 進める」を数回押し、値の差を見ます。設定を変えると中心からやり直します。実時間ではなく手動で進む見本です。

<!-- lumyte:example id=smoothing kind=signals -->
```csharp
using System.Numerics;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Processing;

var pad = preview.Input;
int responseMs = 100;
var filter = new ExponentialStickSmoothing(responseMs / 1000f);
float target = 0, current = 0;
void Apply(IReadOnlyList<InputData> samples)
{
    foreach (var stick in filter.Process(samples, pad.Now).OfType<ControllerStickData>())
        current = stick.Value.X;
}
void Aim(float x)
{
    target = x;
    Apply([new ControllerStickData(ControllerStick.Left, new Vector2(x, 0))]);
}
Aim(0);
pad.Listen("Manual", (_, _) => Apply([]));
pad.Slider(nameof(responseMs), "時定数 (ms)", responseMs, 50, 500, 50, n =>
{
    responseMs = n;
    filter = new ExponentialStickSmoothing(n / 1000f);
    Aim(0);
});
preview.Button("右へ倒す", () => Aim(1));
preview.Button("中心に戻す", () => Aim(0));
preview.Button("100 ms 進める", () => pad.Step(100));
preview.Text("目標 X", () => target);
preview.Text("出力 X", () => current.ToString("F3"));
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("右へ倒す");
pad.Step(100);
if (Math.Abs(current - 0.63212f) > 0.001f) throw new InvalidOperationException("Time constant");
preview.Invoke("中心に戻す");
pad.Step(100);
if (current <= 0 || current >= 0.3f) throw new InvalidOperationException("Return");
```

## 入力がない更新も渡す

`ExponentialStickSmoothing` は初回値をそのまま採用するので、最初に中央を渡します。時間差 Δt に対して差のうち `1 − exp(−Δt / 時定数)` だけ目標へ近づきます。目標が変わらなくても空の入力を `Process` へ渡すことで追従が続きます。見本は更新時刻をそろえるため、変更直後の 0 ms から試してください。

## チャレンジ：追従を遅くする

<!-- docs:hint -->

時定数を 200 ms にして最初の 100 ms を比べます。

<!-- docs:answer -->

出力は約 0.393 です。時定数 100 ms の約 0.632 より小さくなります。

<!-- docs:end -->

次へ：[仮想スティック](virtual-stick.md) ／ [入力の目次](README.md)
