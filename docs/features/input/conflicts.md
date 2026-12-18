# キーの競合：拒否・共有・置き換え

攻撃に使っている J をジャンプにも割り当てる場合、元の攻撃を残すかどうかはゲーム側で決めます。

## Playground

「J を候補にする」を押します。3 種類の方針で候補の設定を比べます。ここでは比較のため、実行中の設定は変えません。

<!-- lumyte:example id=conflicts kind=signals -->
```csharp
using System.Numerics;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;

var pad = preview.Input;
var profile = new ActionProfile([
    new("jump", ActionValueKind.Button), new("attack", ActionValueKind.Button)
], [
    new("jump-key", "jump", "game", InputControl.ForKey(Key.Space), Vector2.One),
    new("attack-key", "attack", "game", InputControl.ForKey(Key.J), Vector2.One)
], [new("game")], []);
var actions = pad.Connect("Manual", profile);
RebindSession? capture = null;
string result = "未選択";
preview.Button("J を候補にする", () =>
{
    if (capture is { IsComplete: false }) capture.Cancel();
    capture = actions.BeginRebind("jump-key", new RebindOptions(TimeSpan.FromSeconds(5)));
    pad.Tap("J");
    result = "方針を選んでください";
});
void Compare(RebindConflictPolicy policy)
{
    if (capture?.Candidate is null) return;
    if (policy == RebindConflictPolicy.Reject && !capture.Conflicts.IsEmpty)
    {
        result = "競合のため拒否";
        return;
    }
    var draft = capture.PrepareProfile(policy);
    result = string.Join(" / ", draft.Bindings.Where(b => b.Control == InputControl.ForKey(Key.J)).Select(b => b.ActionId));
}
preview.Button("拒否", () => Compare(RebindConflictPolicy.Reject));
preview.Button("共有", () => Compare(RebindConflictPolicy.Allow));
preview.Button("置き換え", () => Compare(RebindConflictPolicy.ReplaceConflicts));
preview.Text("競合 ID", () => capture is null ? "―" : string.Join(", ", capture.Conflicts));
preview.Text("変更案の J", () => result);
preview.Text("実行中の jump", () => (Key)actions.ExportProfile().Bindings[0].Control.Index);
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("J を候補にする");
preview.Invoke("拒否");
if (result != "競合のため拒否") throw new InvalidOperationException("Reject");
preview.Invoke("共有");
if (result != "jump / attack") throw new InvalidOperationException("Allow");
preview.Invoke("置き換え");
if (result != "jump" || actions.ExportProfile().Bindings.Length != 2) throw new InvalidOperationException("Preview");
```

## どの Binding を残すか

- `Reject`：競合がある状態で `PrepareProfile` を呼ぶと例外になるため、先に `Conflicts` を見て案内します。
- `Allow`：同じキーに 2 つの操作を残します。
- `ReplaceConflicts`：競合した Binding を取り除きます。元のキー同士の交換ではありません。

`PrepareProfile` は変更案を返すだけです。比較してから確定できます。

## チャレンジ：置き換えた後、攻撃はどのキーになる？

<!-- docs:hint -->

元の Space はどこへ移動するでしょうか。

<!-- docs:answer -->

自動では交換しないので、この例では攻撃の割り当てがなくなります。必要なら攻撃にも新しいキーを指定します。

<!-- docs:end -->

次へ：[保存と復元](settings.md) ／ [入力の目次](README.md)
