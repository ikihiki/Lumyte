# 入力診断：押したのに動かないとき

機器の記録、操作の割り当て、認識結果の順に追うと、どこで入力が止まったかを切り分けられます。

## Playground

「短く押す」→「長く押す」を比べます。次に「操作を無効にする」を押してから長く押し、どこまで数字が増えるかを見ます。

<!-- lumyte:example id=diagnostics kind=signals -->
```csharp
using System.Numerics;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;

var pad = preview.Input;
var profile = new ActionProfile([new("fire", ActionValueKind.Button)],
    [new("j", "fire", "game", InputControl.ForKey(Key.J), Vector2.One)],
    [new("game")], [
        new("charged", "game", RecognitionKind.Hold, ["fire"], TimeSpan.FromMilliseconds(500))
    ]);
int presses = 0, starts = 0, charges = 0;
var actions = new ActionSystem(profile);
preview.Own(actions);
actions.QueueContextActivation("game");
actions.Changed += e => { if (e.Phase == ActionPhase.Started) starts++; };
actions.Recognized += _ => charges++;
pad.Listen("J Clock", (batch, now) =>
{
    foreach (var record in batch.Span)
        if (record.Data is KeyData { IsDown: true }) presses++;
    actions.Advance(batch, now);
});
preview.Button("短く押す", () => pad.Tap("J", 50));
preview.Button("長く押す", () => pad.Tap("J", 600));
preview.Button("操作を無効にする", () => { actions.QueueContextDeactivation("game"); pad.Step(0); });
preview.Button("有効にする", () => { actions.QueueContextActivation("game"); pad.Step(0); });
preview.Text("1 · 押下記録", () => presses);
preview.Text("2 · 操作の開始", () => starts);
preview.Text("3 · 長押し成立", () => charges);
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("短く押す");
preview.Invoke("長く押す");
preview.Invoke("操作を無効にする");
preview.Invoke("長く押す");
if (presses != 3 || starts != 2 || charges != 1) throw new InvalidOperationException("Input trace");
```

## どこで止まったか

- **1 が増えない**：フォーカス、機器の接続、押したキーを確認します。
- **1 だけが増える**：Binding、Context の有効化、対象デバイスを調べます。
- **2 まで増える**：認識の条件と経過時間、空の `Advance` があるか確認します。

## 手元のアプリで詳しく見る

この見本は公開イベントの集計です。実アプリでは `AddInputInspection` で登録した同じスコープの `InputInspectionSession` を `InputSystem` と `ActionSystem` で共有します。診断の `input/get-snapshot` で現在値と割り当てを確認し、診断サーバーの Devices、Actions、Tape で調べます。[接続手順](../../../src/Input/Lumyte.Input.Diagnostics/README.md)と[診断の入口](../diagnostics/README.md)を参照してください。

## チャレンジ：3 回押したのに 1 回しか成立しない理由は？

<!-- docs:hint -->

上の手順で 1、2、3 の差を見ます。

<!-- docs:answer -->

最初は時間不足、2 回目は成立、3 回目は Context が無効です。結果は 3 → 2 → 1 です。

<!-- docs:end -->

次へ：[入力モニターに戻る](monitor.md) ／ [入力の目次](README.md)
