# 仮想スティック：タッチを方向に変換する

画面のどこからドラッグしても、触り始めた点を原点にする移動用スティックです。

## Playground

格子の上を右へドラッグし、離すと左スティックの値が戻るのを見ます。「40 px 動かす」なら基準点と移動量を固定できます。試したら「指を離す」を押します。

<!-- lumyte:example id=virtual-stick kind=signals -->
```csharp
using System.Numerics;
using Lumyte.Input;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Processing;

var pad = preview.Input;
var origin = new InputDeviceId(3);
var generator = new TouchControllerGenerator(radius: 80, swipeDistance: 80);
generator.Generate(origin, [new FocusData(true)], pad.Now);
Vector2 axis = Vector2.Zero;
int swipes = 0;
void Clear() => axis = Vector2.Zero;
void Read(InputData data)
{
    if (data is ControllerStickData { Stick: ControllerStick.Left } stick) axis = stick.Value;
    if (data is ControllerButtonData { Button: ControllerButton.South, IsDown: true }) swipes++;
}
pad.Listen("Touch", (batch, now) =>
{
    foreach (var record in batch.Span)
    {
        if (record.DeviceId != origin) continue;
        foreach (var data in generator.Generate(origin, [record.Data], now)) Read(data);
        if (record.Data is FocusData { IsFocused: false })
        {
            generator.Generate(origin, [new FocusData(true)], now);
            Clear();
        }
    }
});
void Move(int x)
{
    pad.Send("Touch.Began", 60, 80, contact: 101);
    pad.Send("Touch.Moved", 60 + x, 80, contact: 101);
}
preview.Button("40 px 動かす", () => Move(40));
preview.Button("指を離す", () => pad.Send("Touch.Ended", 100, 80, contact: 101));
preview.Button("100 px スワイプ", () =>
{
    Move(100);
    pad.Send("Touch.Ended", 160, 80, contact: 101);
});
preview.Text("左スティック", () => $"{axis.X:F2}, {axis.Y:F2}");
preview.Text("スワイプ", () => swipes);
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("40 px 動かす");
if (axis.X != 0.5f) throw new InvalidOperationException("Radius");
preview.Invoke("指を離す");
if (axis != Vector2.Zero || swipes != 0) throw new InvalidOperationException("Short swipe");
preview.Invoke("100 px スワイプ");
if (swipes != 1) throw new InvalidOperationException("Swipe");
```

## 長さと確定のタイミング

`TouchControllerGenerator` はフォーカス取得後、接触が 1 本なら移動量を `radius` で割り、長さを 1 までに制限します。`Ended` で始点からの距離が `swipeDistance` 以上なら、`South` の押下と解放が同時に出ます。`Canceled` では出ません。

ここでは生成器の出力を直接観察します。アプリで物理入力と仮想機器を一緒に登録するには `VirtualizingInputSource` で入力元を包みます。

## チャレンジ：スワイプでボタンの現在値だけを見ると？

<!-- docs:hint -->

押下と解放が同じ更新に含まれることを考えます。

<!-- docs:answer -->

最後は解放されているので見逃します。記録順に押下を見るか、`Press` の認識結果を使います。

<!-- docs:end -->

次へ：[ピンチと回転](gestures.md) ／ [入力の目次](README.md)
