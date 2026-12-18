# キーコンフィグ：次に押したキーを割り当てる

「操作を変えたい」と「今ジャンプしたい」を区別します。入力を捕まえてもまだ確定せず、候補を表示してから変更します。

## Playground

「変更開始」→ J →「確定」を順に押し、もう一度 J を押してジャンプします。キーボードで試すときは「変更開始」や「確定」を押したあと操作欄を選んでから入力します。候補を選び直すには「変更開始」、取り消すには「キャンセル」を使います。

<!-- lumyte:example id=rebind kind=signals -->
```csharp
using System.Numerics;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;

var profile = new ActionProfile([new("jump", ActionValueKind.Button)],
    [new("jump-key", "jump", "game", InputControl.ForKey(Key.Space), Vector2.One)],
    [new("game")], []);
var pad = preview.Input;
var actions = pad.Connect("Space J K Escape", profile);
RebindSession? capture = null;
int jumps = 0;
actions.Changed += e => { if (e.Phase == ActionPhase.Started) jumps++; };
void Cancel()
{
    if (capture is { IsComplete: false }) capture.Cancel();
    pad.Step(0);
}
preview.Button("変更開始", () =>
{
    Cancel();
    capture = actions.BeginRebind("jump-key", new RebindOptions(TimeSpan.FromSeconds(10)));
    pad.Step(0);
});
preview.Button("確定", () =>
{
    if (capture is not { IsComplete: false, Candidate: not null }) return;
    capture.Confirm(RebindConflictPolicy.Reject);
    pad.Step(0);
});
preview.Button("キャンセル", Cancel);
preview.Text("割り当て", () => (Key)actions.ExportProfile().Bindings[0].Control.Index);
preview.Text("候補", () => capture is not { IsComplete: false } ? "―" :
    capture.Candidate is { } c ? ((Key)c.Index).ToString() : "入力待ち");
preview.Text("ジャンプ", () => jumps);
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("変更開始");
pad.Tap("J");
if (jumps != 0 || capture?.Candidate != InputControl.ForKey(Key.J)) throw new InvalidOperationException("Capture only");
preview.Invoke("確定");
pad.Tap("J");
if (jumps != 1) throw new InvalidOperationException("Applied");
preview.Invoke("変更開始");
pad.Tap("Escape");
if (capture?.IsComplete != true) throw new InvalidOperationException("Cancel");
```

## 候補と現在の値は別

`BeginRebind` で捕捉を始めると、すでに押している入力は離してから押し直す必要があります。候補がない間は既定で Escape がキャンセルです。10 秒の制限は `Advance` で時刻を進めたときに評価されます。見本は入力時に時計を更新します。

`Confirm` はメモリー上のプロファイルを変更する予約です。反映は次の更新で、ファイルへの書き込みはしません。候補を保存してから反映する流れは[保存と復元](settings.md)で扱います。

## チャレンジ：変更操作で勝手に跳ぶのを防ぐ

<!-- docs:hint -->

捕捉と通常操作の間に解放を挟みます。

<!-- docs:answer -->

J を押し続けたまま確定しても、その入力をゲームの新しい押下として扱いません。離してもう一度押します。

<!-- docs:end -->

次へ：[割り当ての競合](conflicts.md) ／ [入力の目次](README.md)
